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
    public ObservableCollection<IndicadorVm> Indicadores { get; } = [];
    public ObservableCollection<LinhaMedicaoVm> Historico { get; } = [];
    public ObservableCollection<SituacaoObraVm> Situacao { get; } = [];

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
        (_obras, _medicoes) = string.IsNullOrWhiteSpace(Contratada) ? ([], []) : _base.DadosDeMedicoes(Contratada);
        var todas = RelatorioMedicoes.Montar(_obras, _medicoes, new FiltroMedicoes { Contratada = Contratada ?? "" }, Hoje);
        var ordem = StringComparer.Create(Formato.PtBr, true);
        Repor(Escolas, todas.Situacao.Select(s => s.Escola).Distinct(StringComparer.OrdinalIgnoreCase).Order(ordem));
        Repor(Portarias, todas.Situacao.Select(s => s.Portaria).Where(p => p.Length > 0).Distinct().Order(Core.Nomes.OrdemNatural.Instancia));
        Repor(Contratos, todas.Contratos.Select(c => c.Contrato));
        Repor(StatusDisponiveis, todas.Historico.Select(l => l.Status).Distinct(StringComparer.OrdinalIgnoreCase).Order(ordem));
        _atualizando = true;
        Escola = [.. Escola.Where(Escolas.Contains)];
        Portaria = [.. Portaria.Where(Portarias.Contains)];
        Contrato = [.. Contrato.Where(Contratos.Contains)];
        Status = [.. Status.Where(StatusDisponiveis.Contains)];
        _atualizando = false;
        Montar();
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

    private void Montar()
    {
        Relatorio = string.IsNullOrWhiteSpace(Contratada) ? null : RelatorioMedicoes.Montar(_obras, _medicoes, Filtro(), Hoje);
        Indicadores.Clear();
        Historico.Clear();
        Situacao.Clear();
        if (Relatorio is { Vazio: false } r)
        {
            var t = r.Total;
            Indicadores.Add(new("Valor Total", GeradorMedicoesPdf.Reais(t.Contratado)));
            Indicadores.Add(new("Pago", GeradorMedicoesPdf.Reais(t.Pago)));
            Indicadores.Add(new("Saldo a pagar", GeradorMedicoesPdf.Reais(t.Saldo)));
            Indicadores.Add(new("% pago", GeradorMedicoesPdf.Percentual(t.PercentualPago)));
            Indicadores.Add(new("Em trâmite", GeradorMedicoesPdf.Reais(t.Tramite)));
            foreach (var l in r.Historico)
            {
                Historico.Add(new(l.Portaria, l.Contrato, Lote(l.Lote), l.Escola, l.Numero, GeradorMedicoesPdf.Data(l.Inicio), GeradorMedicoesPdf.Data(l.Fim),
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
                    string detalhe = string.Join(" · ", new[] { s.Portaria.Length > 0 ? "Portaria " + s.Portaria : "", Lote(s.Lote) }.Where(p => p.Length > 0));
                    Situacao.Add(new(primeira ? s.Contrato : "", primeira ? detalhe : "", s.Escola, GeradorMedicoesPdf.Reais(s.Original),
                        GeradorMedicoesPdf.Reais(s.Aditivo), GeradorMedicoesPdf.Percentual(s.PercentualAditado), GeradorMedicoesPdf.Reais(s.Contratado),
                        GeradorMedicoesPdf.Reais(s.Pago), GeradorMedicoesPdf.Reais(s.Saldo), GeradorMedicoesPdf.Reais(s.Tramite),
                        primeira || !mesmoTermino ? GeradorMedicoesPdf.Data(s.Termino) : "", primeira || !mesmoPrazo ? s.Prazo : "",
                        primeira || !mesmoStatus ? s.StatusContrato ?? "" : "", s.Vencido, InicioDoContrato: primeira));
                }
            }

            if (r.Situacao.Count > 1)
            {
                Situacao.Add(new("Total", "", "", GeradorMedicoesPdf.Reais(t.Original), GeradorMedicoesPdf.Reais(t.Aditivo),
                    GeradorMedicoesPdf.Percentual(t.PercentualAditado), GeradorMedicoesPdf.Reais(t.Contratado), GeradorMedicoesPdf.Reais(t.Pago),
                    GeradorMedicoesPdf.Reais(t.Saldo), GeradorMedicoesPdf.Reais(t.Tramite), "", "", "", false, Total: true));
            }

            if (r.Historico.Count > 0)
            {
                Historico.Add(new("", "", "", "Total", "", "", "", "", false, GeradorMedicoesPdf.Reais(r.TotalValor), GeradorMedicoesPdf.Reais(r.TotalPago),
                    "", false, "", Total: true));
            }
        }

        foreach (string nome in new[]
                 {
                     nameof(TemRelatorio), nameof(VariosContratos), nameof(TemHistorico), nameof(Titulo), nameof(Subtitulo), nameof(TituloSituacao),
                     nameof(TotalValor), nameof(TotalPago), nameof(Aviso), nameof(Leitura),
                 })
        {
            OnPropertyChanged(nome);
        }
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
