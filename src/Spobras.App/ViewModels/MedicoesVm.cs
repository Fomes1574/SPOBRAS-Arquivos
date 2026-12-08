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
public sealed record LinhaMedicaoVm(string Portaria, string Contrato, string Lote, string Escola, string Numero, string Inicio, string Fim,
    string Protocolo, bool SemProtocolo, string Valor, string Pago, string Status, bool Paga, string Pagamento, bool Total = false);

public sealed record SituacaoObraVm(string Escola, string Portaria, string Contrato, string Original, string Aditivo, string PercentualAditado,
    string Contratado, string Medido, string Saldo, string DataOs, string Termino, string Status, string Prazo, bool Vencido, bool Total = false);

public sealed record ResumoContratoMedicoesVm(string Contrato, string Portaria, string Lote, string Escolas, string Contratado, string Medido,
    string Saldo, string PercentualMedido, string Pago, string Tramite, bool Total = false);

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
    public ObservableCollection<ResumoContratoMedicoesVm> ResumoPorContrato { get; } = [];

    [ObservableProperty]
    private string? _contratada;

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
    public bool VariosContratos => TemResumoPorContrato;
    public bool TemResumoPorContrato => Relatorio is { Contratos.Count: > 1 };
    public bool TemHistorico => Relatorio is { Historico.Count: > 0 };
    public string Titulo => Relatorio is { Vazio: false } r ? $"Relatório de medições — {r.Contratada}" : "Relatório de medições";
    public string Subtitulo => Relatorio is { Vazio: false } r ? r.Subtitulo : "";
    public string TituloSituacao => Relatorio is { UmaEscola: true } ? "Situação contratual" : "Situação por escola";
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
        ResumoPorContrato.Clear();
        if (Relatorio is { Vazio: false } r)
        {
            var t = r.Total;
            Indicadores.Add(new("Contratado c/ aditamento", GeradorMedicoesPdf.Reais(t.Contratado)));
            Indicadores.Add(new("Medido acumulado", GeradorMedicoesPdf.Reais(t.Medido)));
            Indicadores.Add(new("Saldo a medir", GeradorMedicoesPdf.Reais(t.Saldo)));
            Indicadores.Add(new("% medido", GeradorMedicoesPdf.Percentual(t.PercentualMedido)));
            Indicadores.Add(new("Total pago", GeradorMedicoesPdf.Reais(r.TotalPago)));
            Indicadores.Add(new("Em trâmite", GeradorMedicoesPdf.Reais(t.Tramite)));
            foreach (var l in r.Historico)
            {
                Historico.Add(new(l.Portaria, l.Contrato, Lote(l.Lote), l.Escola, l.Numero, GeradorMedicoesPdf.Data(l.Inicio), GeradorMedicoesPdf.Data(l.Fim),
                    l.Protocolo is { } p ? GeradorMedicoesPdf.Data(p) : "Sem protocolo", l.Protocolo is null, GeradorMedicoesPdf.Reais(l.Valor),
                    l.Pago is { } pago ? GeradorMedicoesPdf.Reais(pago) : "", l.Status, l.Paga, l.Pagamento is { } d ? GeradorMedicoesPdf.Data(d) : ""));
            }

            foreach (var s in r.Situacao)
            {
                Situacao.Add(new(s.Escola, s.Portaria, s.Contrato, GeradorMedicoesPdf.Reais(s.Original), GeradorMedicoesPdf.Reais(s.Aditivo),
                    GeradorMedicoesPdf.Percentual(s.PercentualAditado), GeradorMedicoesPdf.Reais(s.Contratado), GeradorMedicoesPdf.Reais(s.Medido),
                    GeradorMedicoesPdf.Reais(s.Saldo), GeradorMedicoesPdf.Data(s.DataOs), GeradorMedicoesPdf.Data(s.Termino), s.StatusContrato ?? "",
                    s.Prazo, s.Vencido));
            }

            foreach (var c in r.Contratos)
            {
                ResumoPorContrato.Add(new(c.Contrato, c.Portaria, Lote(c.Lote), c.Escolas.ToString(Formato.PtBr), GeradorMedicoesPdf.Reais(c.Contratado),
                    GeradorMedicoesPdf.Reais(c.Medido), GeradorMedicoesPdf.Reais(c.Saldo), GeradorMedicoesPdf.Percentual(c.PercentualMedido),
                    GeradorMedicoesPdf.Reais(c.Pago), GeradorMedicoesPdf.Reais(c.Tramite)));
            }

            if (r.Contratos.Count > 1)
            {
                ResumoPorContrato.Add(new("Total", "", "", t.Escolas.ToString(Formato.PtBr), GeradorMedicoesPdf.Reais(t.Contratado),
                    GeradorMedicoesPdf.Reais(t.Medido), GeradorMedicoesPdf.Reais(t.Saldo), GeradorMedicoesPdf.Percentual(t.PercentualMedido),
                    GeradorMedicoesPdf.Reais(t.Pago), GeradorMedicoesPdf.Reais(t.Tramite), Total: true));
            }

            if (r.Situacao.Count > 1) Situacao.Add(Total(r));
            if (r.Historico.Count > 0)
            {
                Historico.Add(new("", "", "", "Total", "", "", "", "", false, GeradorMedicoesPdf.Reais(r.TotalValor), GeradorMedicoesPdf.Reais(r.TotalPago),
                    "", false, "", Total: true));
            }
        }

        foreach (string nome in new[]
                 {
                     nameof(TemRelatorio), nameof(TemResumoPorContrato), nameof(VariosContratos), nameof(TemHistorico), nameof(Titulo), nameof(Subtitulo), nameof(TituloSituacao),
                     nameof(TotalValor), nameof(TotalPago), nameof(Aviso), nameof(Leitura),
                 })
        {
            OnPropertyChanged(nome);
        }
    }

    private static string Lote(string? lote) => string.IsNullOrWhiteSpace(lote) ? "" : OpcaoContratoResumo.NomeLote(lote);

    private static SituacaoObraVm Total(RelatorioMedicoes r)
    {
        var t = r.Total;
        return new("Total", "", "", GeradorMedicoesPdf.Reais(t.Original), GeradorMedicoesPdf.Reais(t.Aditivo), GeradorMedicoesPdf.Percentual(t.PercentualAditado),
            GeradorMedicoesPdf.Reais(t.Contratado), GeradorMedicoesPdf.Reais(t.Medido), GeradorMedicoesPdf.Reais(t.Saldo), "", "", "", "", false, Total: true);
    }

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
                LerContratada();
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
