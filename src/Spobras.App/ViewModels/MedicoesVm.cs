using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spobras.Core;
using Spobras.Core.Base;
using Spobras.Dados.Base;
using Spobras.Documentos.Planilhas;
using Spobras.Documentos.Relatorio;

namespace Spobras.App.ViewModels;

/// <summary>Uma linha das tabelas da tela, ja com os valores escritos como saem no PDF.</summary>
/// <remarks>AnaliseFiscal: medicao nao paga e sem protocolo (laranja). Protocolo "—": paga sem protocolo (cinza).</remarks>
public sealed record LinhaMedicaoVm(string Portaria, string Contrato, string Lote, string Escola, string Numero, string Inicio, string Fim,
    string Protocolo, bool AnaliseFiscal, string Valor, string Pago, string Status, bool Paga, string Pagamento, bool Total = false)
{
    public bool PagaSemProtocolo => Paga && Protocolo == "—";
}

/// <summary>
/// Uma escola do quadro "Contratos". Como no PDF, o contrato (com portaria e lote) so aparece na primeira escola dele, e
/// termino, prazo e status do contrato ficam so na primeira quando valem para o contrato todo.
/// </summary>
public sealed record SituacaoObraVm(string Contrato, string Detalhe, string Escola, string Original, string Aditivo, string PercentualAditado,
    string Contratado, string Pago, string Saldo, string Tramite, string Termino, string Prazo, string Status, bool Vencido,
    bool InicioDoContrato = false, bool Total = false);

public sealed record IndicadorVm(string Rotulo, string Valor);

/// <summary>
/// Aba Medicoes da Base: relatorio de medicoes de uma contratada, com filtros, previa (mesmas tabelas do PDF) e
/// exportacao em PDF (A4 paisagem) e Excel. Le a base so de consulta; nada e gravado na planilha.
/// </summary>
public sealed partial class MedicoesVm : ObservableObject
{
    private readonly BaseRepositorio _base;
    private readonly Func<FonteInfo?> _mestra;
    private readonly ApoioConsultas? _apoio;
    private IReadOnlyList<ObraLida> _obras = [];
    private IReadOnlyList<MedicaoLida> _medicoes = [];
    private bool _atualizando;
    private string? _ultimaExportacao;

    public MedicoesVm(BaseRepositorio @base, Func<FonteInfo?> mestra, ApoioConsultas? apoio = null)
    {
        _base = @base;
        _mestra = mestra;
        _apoio = apoio;
    }

    /// <summary>Logo do PDF (cadastrado no app).</summary>
    public Func<string?>? Logo { get; set; }

    public ObservableCollection<string> Contratadas { get; } = [];
    public ObservableCollection<string> Escolas { get; } = [];
    public ObservableCollection<string> Portarias { get; } = [];
    public ObservableCollection<string> Contratos { get; } = [];
    public ObservableCollection<string> StatusDisponiveis { get; } = [];
    // Previa: cada lista e trocada inteira (uma notificacao so), nunca item a item.
    [ObservableProperty]
    private IReadOnlyList<IndicadorVm> _indicadores = [];

    [ObservableProperty]
    private IReadOnlyList<LinhaMedicaoVm> _historico = [];

    [ObservableProperty]
    private IReadOnlyList<SituacaoObraVm> _situacao = [];

    /// <summary>
    /// Na tela, leitura da base e montagem rodam em segundo plano e so o ultimo pedido entra (a janela nao para). Nos
    /// testes de VM fica desligado: tudo acontece na hora.
    /// </summary>
    public bool EmSegundoPlano { get; init; }

    /// <summary>Espera depois do ultimo clique ou tecla antes de remontar (marcar 5 escolas seguidas remonta uma vez so).</summary>
    public TimeSpan Espera { get; init; }

    /// <summary>Termina quando o ultimo pedido (leitura ou filtro) entrou na tela.</summary>
    public Task Pronto => _pendente;

    /// <summary>Calculando em segundo plano: a previa mostra "Atualizando…".</summary>
    [ObservableProperty]
    private bool _calculando;

    private Task _pendente = Task.CompletedTask;
    private int _pedido;
    private bool _precisaLer;

    /// <summary>Contratadas que batem com o texto digitado no campo (por trecho, sem acento).</summary>
    public ObservableCollection<string> SugestoesContratada { get; } = [];

    [ObservableProperty]
    private string? _contratada;

    /// <summary>Texto do campo Contratada: digitar parte do nome mostra as contratadas que tem o trecho.</summary>
    [ObservableProperty]
    private string _buscaContratada = "";

    [ObservableProperty]
    private bool _listaContratadaAberta;

    [ObservableProperty]
    private IReadOnlyList<string> _escola = [];

    [ObservableProperty]
    private IReadOnlyList<string> _portaria = [];

    [ObservableProperty]
    private IReadOnlyList<string> _contrato = [];

    [ObservableProperty]
    private IReadOnlyList<string> _status = [];

    [ObservableProperty]
    private string _de = "";

    [ObservableProperty]
    private string _ate = "";

    [ObservableProperty]
    private RecorteMedicoes _recorte = RecorteMedicoes.Todas;

    [ObservableProperty]
    private RelatorioMedicoes? _relatorio;

    [ObservableProperty]
    private string _resultado = "";

    [ObservableProperty]
    private bool _resultadoComFalha;

    [ObservableProperty]
    private bool _podeAbrirExportacao;

    [ObservableProperty]
    private bool _ocupado;

    public bool TemRelatorio => Relatorio is { Vazio: false };
    public bool VariosContratos => Relatorio is { Contratos.Count: > 1 };
    public bool TemHistorico => Relatorio is { Historico.Count: > 0 };
    public string Titulo => Relatorio is { Vazio: false } r ? $"Relatório de medições — {r.Contratada}" : "Relatório de medições";
    public string Subtitulo => Relatorio is { Vazio: false } r ? r.Subtitulo : "";
    public string TituloSituacao => VariosContratos ? "Contratos" : "Contrato";
    public string TotalValor => Relatorio is { } r ? GeradorMedicoesPdf.Reais(r.TotalValor) : "";
    public string TotalPago => Relatorio is { } r ? GeradorMedicoesPdf.Reais(r.TotalPago) : "";

    public string Leitura => _mestra()?.UltimaLeitura is { } l ? "Base lida em " + HoraDeBrasilia.Texto(l) : "A planilha mestra ainda não foi lida.";

    public string Aviso => Contratadas.Count == 0
        ? "Nenhuma obra em andamento na base. Leia a planilha mestra em Fontes."
        : string.IsNullOrWhiteSpace(Contratada) ? "Escolha a contratada para ver o relatório." : Relatorio is { Vazio: true } ? "Nenhuma obra com esses filtros." : "";

    private DateOnly Hoje => DateOnly.FromDateTime(HoraDeBrasilia.De(_apoio?.Relogio.Agora ?? DateTimeOffset.Now).DateTime);

    /// <summary>Le a lista de contratadas (depois de uma releitura da mestra) e remonta o relatorio aberto.</summary>
    public void Carregar()
    {
        _atualizando = true;
        string? atual = Contratada;
        Contratadas.Clear();
        foreach (string c in _base.Contratadas()) Contratadas.Add(c);
        Contratada = Contratadas.FirstOrDefault(c => string.Equals(c, atual, StringComparison.OrdinalIgnoreCase));
        BuscaContratada = Contratada ?? "";
        Repor(SugestoesContratada, Contratadas);
        _atualizando = false;
        LerContratada();
    }

    private void LerContratada()
    {
        _precisaLer = true;
        Pedir();
    }

    /// <summary>Opcoes dos filtros tiradas do relatorio sem filtro da contratada.</summary>
    private sealed record Opcoes(string[] Escolas, string[] Portarias, string[] Contratos, string[] Status);

    /// <summary>Tudo o que um pedido produz; montado fora da tela, aplicado nela de uma vez.</summary>
    private sealed record Calculo(string? Contratada, IReadOnlyList<ObraLida> Obras, IReadOnlyList<MedicaoLida> Medicoes, Opcoes? Opcoes,
        FiltroMedicoes Filtro, RelatorioMedicoes? Relatorio, Previa Previa);

    private sealed record Previa(IReadOnlyList<IndicadorVm> Indicadores, IReadOnlyList<LinhaMedicaoVm> Historico, IReadOnlyList<SituacaoObraVm> Situacao)
    {
        public static readonly Previa Vazia = new([], [], []);
    }

    /// <summary>Remonta o relatorio (e rele a base, se a contratada mudou). Na tela, em segundo plano; senao, na hora.</summary>
    private void Pedir()
    {
        int pedido = ++_pedido;
        var entrada = (Contratada, Filtro(), _precisaLer, _obras, _medicoes, Hoje);
        if (!EmSegundoPlano)
        {
            Aplicar(Calcular(entrada));
            return;
        }

        _pendente = PedirAsync(pedido, entrada);
    }

    private async Task PedirAsync(int pedido, (string?, FiltroMedicoes, bool, IReadOnlyList<ObraLida>, IReadOnlyList<MedicaoLida>, DateOnly) entrada)
    {
        Calculando = true;
        try
        {
            if (Espera > TimeSpan.Zero) await Task.Delay(Espera);
            if (pedido != _pedido) return;
            // Os filtros podem ter mudado durante a espera: vale o estado de agora.
            entrada = (Contratada, Filtro(), _precisaLer, _obras, _medicoes, Hoje);
            var resultado = await Task.Run(() => Calcular(entrada));
            if (pedido != _pedido) return; // chegou um pedido mais novo: este e descartado
            Aplicar(resultado);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            if (pedido != _pedido) return;
            Resultado = "Não foi possível montar o relatório: " + ex.Message;
            ResultadoComFalha = true;
        }
        finally
        {
            if (pedido == _pedido) Calculando = false;
        }
    }

    /// <summary>Le a base (quando preciso), monta o relatorio e as linhas da previa. Nao toca na tela.</summary>
    private Calculo Calcular((string? Contratada, FiltroMedicoes Filtro, bool Ler, IReadOnlyList<ObraLida> Obras, IReadOnlyList<MedicaoLida> Medicoes,
        DateOnly Hoje) e)
    {
        if (string.IsNullOrWhiteSpace(e.Contratada)) return new(e.Contratada, [], [], e.Ler ? new([], [], [], []) : null, e.Filtro, null, Previa.Vazia);
        var (obras, medicoes) = e.Ler ? _base.DadosDeMedicoes(e.Contratada) : (e.Obras, e.Medicoes);
        var filtro = e.Filtro;
        Opcoes? opcoes = null;
        if (e.Ler)
        {
            var todas = RelatorioMedicoes.Montar(obras, medicoes, new FiltroMedicoes { Contratada = e.Contratada }, e.Hoje);
            var ordem = StringComparer.Create(Formato.PtBr, true);
            opcoes = new(
                [.. todas.Situacao.Select(s => s.Escola).Distinct(StringComparer.OrdinalIgnoreCase).Order(ordem)],
                [.. todas.Situacao.Select(s => s.Portaria).Where(p => p.Length > 0).Distinct().Order(Core.Nomes.OrdemNatural.Instancia)],
                [.. todas.Contratos.Select(c => c.Contrato)],
                [.. todas.Historico.Select(l => l.Status).Distinct(StringComparer.OrdinalIgnoreCase).Order(ordem)]);
            // Escolha que nao existe na contratada nova sai do filtro.
            filtro = filtro with
            {
                Escola = [.. filtro.Escola.Where(opcoes.Escolas.Contains)], Portaria = [.. filtro.Portaria.Where(opcoes.Portarias.Contains)],
                Contrato = [.. filtro.Contrato.Where(opcoes.Contratos.Contains)], Status = [.. filtro.Status.Where(opcoes.Status.Contains)],
            };
        }

        var relatorio = RelatorioMedicoes.Montar(obras, medicoes, filtro, e.Hoje);
        return new(e.Contratada, obras, medicoes, opcoes, filtro, relatorio, MontarPrevia(relatorio));
    }

    private void Aplicar(Calculo r)
    {
        _obras = r.Obras;
        _medicoes = r.Medicoes;
        if (r.Opcoes is { } o)
        {
            _precisaLer = false;
            Repor(Escolas, o.Escolas);
            Repor(Portarias, o.Portarias);
            Repor(Contratos, o.Contratos);
            Repor(StatusDisponiveis, o.Status);
            _atualizando = true;
            Escola = r.Filtro.Escola;
            Portaria = r.Filtro.Portaria;
            Contrato = r.Filtro.Contrato;
            Status = r.Filtro.Status;
            _atualizando = false;
        }

        Relatorio = r.Relatorio;
        Indicadores = r.Previa.Indicadores;
        Historico = r.Previa.Historico;
        Situacao = r.Previa.Situacao;
        foreach (string nome in new[]
                 {
                     nameof(TemRelatorio), nameof(VariosContratos), nameof(TemHistorico), nameof(Titulo), nameof(Subtitulo), nameof(TituloSituacao),
                     nameof(TotalValor), nameof(TotalPago), nameof(Aviso), nameof(Leitura),
                 })
        {
            OnPropertyChanged(nome);
        }
    }

    private static void Repor(ObservableCollection<string> lista, IEnumerable<string> valores)
    {
        lista.Clear();
        foreach (string v in valores) lista.Add(v);
    }

    private static DateOnly? Data(string texto) =>
        DateOnly.TryParseExact(texto.Trim(), ["d/M/yyyy", "dd/MM/yyyy", "d/M/yy"], Formato.PtBr, DateTimeStyles.None, out var data) ? data : null;

    public FiltroMedicoes Filtro() => new()
    {
        Contratada = Contratada ?? "", Escola = Escola, Portaria = Portaria, Contrato = Contrato, Status = Status, De = Data(De), Ate = Data(Ate),
        Recorte = Recorte,
    };

    private void Montar() => Pedir();

    /// <summary>Linhas da previa, ja com os valores escritos como saem no PDF.</summary>
    private static Previa MontarPrevia(RelatorioMedicoes? relatorio)
    {
        if (relatorio is not { Vazio: false } r) return Previa.Vazia;
        var indicadores = new List<IndicadorVm>();
        var historico = new List<LinhaMedicaoVm>();
        var situacao = new List<SituacaoObraVm>();
        var t = r.Total;
        indicadores.Add(new("Valor Total", GeradorMedicoesPdf.Reais(t.Contratado)));
        indicadores.Add(new("Pago", GeradorMedicoesPdf.Reais(t.Pago)));
        indicadores.Add(new("Saldo a pagar", GeradorMedicoesPdf.Reais(t.Saldo)));
        indicadores.Add(new("% pago", GeradorMedicoesPdf.Percentual(t.PercentualPago)));
        indicadores.Add(new("Em trâmite", GeradorMedicoesPdf.Reais(t.Tramite)));
        foreach (var l in r.Historico)
        {
            historico.Add(new(l.Portaria, l.Contrato, Lote(l.Lote), l.Escola, l.Numero, GeradorMedicoesPdf.Data(l.Inicio), GeradorMedicoesPdf.Data(l.Fim),
                GeradorMedicoesPdf.TextoProtocolo(l), l.Protocolo is null && !l.Paga, GeradorMedicoesPdf.Reais(l.Valor),
                l.Pago is { } pago ? GeradorMedicoesPdf.Reais(pago) : "", l.Status, l.Paga, l.Pagamento is { } d ? GeradorMedicoesPdf.Data(d) : ""));
        }

        foreach (var grupo in r.Situacao.GroupBy(s => s.Contrato, StringComparer.OrdinalIgnoreCase))
        {
            var escolas = grupo.ToList();
            bool mesmoTermino = escolas.Select(s => s.Termino).Distinct().Count() == 1;
            bool mesmoPrazo = escolas.Select(s => s.Prazo).Distinct().Count() == 1;
            bool mesmoStatus = escolas.Select(s => s.StatusContrato).Distinct().Count() == 1;
            for (int i = 0; i < escolas.Count; i++)
            {
                var s = escolas[i];
                bool primeira = i == 0;
                string detalhe = string.Join("\n", new[] { s.Portaria.Length > 0 ? "Portaria " + s.Portaria : "", Lote(s.Lote) }.Where(p => p.Length > 0));
                situacao.Add(new(primeira ? s.Contrato : "", primeira ? detalhe : "", s.Escola, GeradorMedicoesPdf.Reais(s.Original),
                    GeradorMedicoesPdf.Reais(s.Aditivo), GeradorMedicoesPdf.Percentual(s.PercentualAditado), GeradorMedicoesPdf.Reais(s.Contratado),
                    GeradorMedicoesPdf.Reais(s.Pago), GeradorMedicoesPdf.Reais(s.Saldo), GeradorMedicoesPdf.Reais(s.Tramite),
                    primeira || !mesmoTermino ? GeradorMedicoesPdf.Data(s.Termino) : "", primeira || !mesmoPrazo ? s.Prazo : "",
                    primeira || !mesmoStatus ? s.StatusContrato ?? "" : "", s.Vencido, InicioDoContrato: primeira));
            }
        }

        if (r.Situacao.Count > 1)
        {
            situacao.Add(new("Total", "", "", GeradorMedicoesPdf.Reais(t.Original), GeradorMedicoesPdf.Reais(t.Aditivo),
                GeradorMedicoesPdf.Percentual(t.PercentualAditado), GeradorMedicoesPdf.Reais(t.Contratado), GeradorMedicoesPdf.Reais(t.Pago),
                GeradorMedicoesPdf.Reais(t.Saldo), GeradorMedicoesPdf.Reais(t.Tramite), "", "", "", false, Total: true));
        }

        if (r.Historico.Count > 0)
        {
            historico.Add(new("", "", "", "Total", "", "", "", "", false, GeradorMedicoesPdf.Reais(r.TotalValor), GeradorMedicoesPdf.Reais(r.TotalPago),
                "", false, "", Total: true));
        }
        return new(indicadores, historico, situacao);
    }

    private static string Lote(string? lote) => string.IsNullOrWhiteSpace(lote) ? "" : OpcaoContratoResumo.NomeLote(lote);

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_atualizando)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(Contratada):
                _atualizando = true;
                if (Contratada is { } escolhida) BuscaContratada = escolhida;
                ListaContratadaAberta = false;
                _atualizando = false;
                LerContratada();
                break;
            case nameof(BuscaContratada):
                Buscar();
                break;
            case nameof(Escola) or nameof(Portaria) or nameof(Contrato) or nameof(Status) or nameof(Recorte):
                Montar();
                break;
            case nameof(De) or nameof(Ate):
                // So remonta com a data completa (ou vazia): enquanto digita, o filtro anterior continua.
                string texto = e.PropertyName == nameof(De) ? De : Ate;
                if (texto.Trim().Length == 0 || Data(texto) is not null) Montar();
                break;
        }
    }

    /// <summary>
    /// Digitou no campo Contratada: a lista mostra as que tem o trecho (as que comecam com ele primeiro). Nome igual a uma
    /// contratada a escolhe.
    /// </summary>
    private void Buscar()
    {
        string texto = BuscaContratada ?? "";
        string? igual = Contratadas.FirstOrDefault(c => string.Equals(c.Trim(), texto.Trim(), StringComparison.OrdinalIgnoreCase));
        if (igual is not null)
        {
            if (!string.Equals(igual, Contratada, StringComparison.Ordinal)) Contratada = igual;
            ListaContratadaAberta = false;
            return;
        }

        var achadas = BuscaPorTrecho.Filtrar(Contratadas, texto);
        _atualizando = true;
        Repor(SugestoesContratada, achadas);
        _atualizando = false;
        ListaContratadaAberta = texto.Trim().Length > 0 && achadas.Count > 0;
    }

    [RelayCommand]
    private void MostrarRecorte(string? qual) => Recorte = Enum.TryParse<RecorteMedicoes>(qual, out var r) ? r : RecorteMedicoes.Todas;

    [RelayCommand]
    private void LimparFiltros()
    {
        _atualizando = true;
        Escola = Portaria = Contrato = Status = [];
        De = Ate = "";
        Recorte = RecorteMedicoes.Todas;
        _atualizando = false;
        Montar();
    }

    [RelayCommand]
    private Task ExportarPdf() => Exportar(pdf: true);

    [RelayCommand]
    private Task ExportarExcel() => Exportar(pdf: false);

    private async Task Exportar(bool pdf)
    {
        await Pronto; // exporta o relatorio dos filtros que estao na tela, ja montado
        if (_apoio is null || Relatorio is not { Vazio: false } relatorio || Ocupado)
        {
            return;
        }

        var hora = _apoio.Relogio.Agora;
        var leitura = _mestra()?.UltimaLeitura;
        string nome = pdf ? GeradorMedicoesPdf.Nome(relatorio, hora) : ExportacaoMedicoes.Nome(relatorio, hora);
        string pasta = _apoio.Preferencias.DestinoDe(BaseVm.Modulo);
        string? logo = Logo?.Invoke();
        Ocupado = true;
        try
        {
            string caminho = await Task.Run(() =>
            {
                Directory.CreateDirectory(pasta);
                string saida = Path.Combine(pasta, Core.Nomes.NomeArquivo.Livre(nome, n => File.Exists(Path.Combine(pasta, n))));
                if (pdf) GeradorMedicoesPdf.Gerar(saida, relatorio, hora, leitura, logo);
                else ExportacaoMedicoes.Gravar(saida, relatorio, leitura);
                return saida;
            });
            _ultimaExportacao = caminho;
            PodeAbrirExportacao = true;
            _apoio.Operacoes.RegistrarCriados($"Exportou {Path.GetFileName(caminho)}", [caminho]);
            Resultado = $"“{Path.GetFileName(caminho)}” salvo em {pasta}.";
            ResultadoComFalha = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Resultado = (pdf ? "Não foi possível gerar o PDF: " : "Não foi possível gerar a planilha: ") + ex.Message;
            ResultadoComFalha = true;
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private void AbrirExportacao()
    {
        if (_ultimaExportacao is not null)
        {
            _apoio?.Dialogos.MostrarNaPasta(_ultimaExportacao);
        }
    }
}
