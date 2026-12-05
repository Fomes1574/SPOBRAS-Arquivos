using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spobras.App.Servicos;
using Spobras.Documentos.Pdf;

namespace Spobras.App.ViewModels;

public enum AjusteVisual
{
    Largura,
    Pagina,
    Livre,
}

/// <summary>Uma pagina na previa: de que arquivo vem, tamanho como aparece (com giro), miniatura e marcas.</summary>
public sealed partial class PaginaVisualVm : ObservableObject
{
    public PaginaVisualVm(string arquivo, int paginaNoArquivo, double largura, double altura, int giro)
    {
        Arquivo = arquivo;
        PaginaNoArquivo = paginaNoArquivo;
        Giro = EditorPdfGiro.Normalizar(giro);
        (Largura, Altura) = Giro % 180 == 0 ? (largura, altura) : (altura, largura);
    }

    public string Arquivo { get; }
    public int PaginaNoArquivo { get; }
    public int Giro { get; }

    /// <summary>Tamanho em pontos, como aparece (ja girada).</summary>
    public double Largura { get; }
    public double Altura { get; }

    [ObservableProperty]
    private int _indice;

    public int Numero => Indice + 1;

    partial void OnIndiceChanged(int value) => OnPropertyChanged(nameof(Numero));

    /// <summary>
    /// Miniatura proporcional ao formato e ao tamanho de verdade: A4 em pe tem 96 de largura; A1 e pagina deitada
    /// ficam maiores e mais largas (ate 150), para a prancha parecer prancha.
    /// </summary>
    public double LarguraMiniatura => Math.Clamp(Largura * 96 / 595, 48, 150);
    public double AlturaMiniatura => LarguraMiniatura * Altura / Largura;

    [ObservableProperty]
    private PaginaDesenhada? _miniatura;

    /// <summary>Desenho grande (na escala da previa). So as paginas perto da atual ficam na memoria.</summary>
    [ObservableProperty]
    private PaginaDesenhada? _grande;

    [ObservableProperty]
    private double _larguraNaTela;

    [ObservableProperty]
    private double _alturaNaTela;

    /// <summary>Marcada para separar (ferramenta Separar).</summary>
    [ObservableProperty]
    private bool _marcada;

    /// <summary>Quase em branco: marcada para revisar (nunca apagada sozinha).</summary>
    [ObservableProperty]
    private bool _emBranco;

    [ObservableProperty]
    private bool _selecionada;
}

internal static class EditorPdfGiro
{
    public static int Normalizar(int giro) => ((giro % 360) + 360) % 360 / 90 * 90;
}

/// <summary>
/// Previa de PDF: miniaturas, pagina grande com zoom (ate 800%), ajustar a largura ou a pagina, pagina unica ou
/// rolagem continua, ir para a pagina e busca de texto. Desenha em segundo plano so o que esta perto da pagina atual.
/// Serve para um ou varios arquivos em sequencia (Juntar mostra o resultado na ordem da lista).
/// </summary>
public sealed partial class VisualizadorVm : ObservableObject, IDisposable
{
    public const double ZoomMinimo = 0.1, ZoomMaximo = 8;

    private readonly IInterface _ui;
    private readonly Dictionary<string, DocumentoVisualizado> _docs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _travaDocs = new();
    private CancellationTokenSource _miniaturas = new();
    private CancellationTokenSource? _grandes;
    private IReadOnlyList<ResultadoBusca> _resultados = [];
    private int _resultadoAtual = -1;
    private double _areaLargura = 800, _areaAltura = 600;

    public VisualizadorVm(IInterface ui)
    {
        _ui = ui;
    }

    public ObservableCollection<PaginaVisualVm> Paginas { get; } = [];

    /// <summary>Retangulos da busca na pagina atual, ja na escala da tela.</summary>
    public ObservableCollection<RetanguloPdf> Destaques { get; } = [];

    [ObservableProperty]
    private int _paginaAtual;

    [ObservableProperty]
    private double _zoom = 1;

    [ObservableProperty]
    private AjusteVisual _ajuste = AjusteVisual.Largura;

    [ObservableProperty]
    private bool _continua;

    [ObservableProperty]
    private string _busca = "";

    [ObservableProperty]
    private string _textoBusca = "";

    [ObservableProperty]
    private string _irPara = "";

    [ObservableProperty]
    private string _erro = "";

    /// <summary>Clique na miniatura marca ou desmarca (ferramenta Separar).</summary>
    [ObservableProperty]
    private bool _modoMarcar;

    [ObservableProperty]
    private bool _carregando;

    /// <summary>Arrastar na pagina grande marca uma area (PDF para Excel: so a tabela de dentro).</summary>
    [ObservableProperty]
    private bool _modoArea;

    /// <summary>Area marcada: indice da pagina na previa e retangulo em pontos (origem no alto a esquerda).</summary>
    public (int Pagina, RetanguloPdf Area)? AreaMarcada { get; private set; }

    /// <summary>A area marcada na escala da tela, se for na pagina atual.</summary>
    public RetanguloPdf? AreaNaTela => AreaMarcada is { } a && a.Pagina == PaginaAtual
        ? new RetanguloPdf(a.Area.X * Zoom * Densidade, a.Area.Y * Zoom * Densidade, a.Area.Largura * Zoom * Densidade, a.Area.Altura * Zoom * Densidade)
        : null;

    public bool TemAreaNaTela => AreaNaTela is not null;

    public event Action? AreaMudou;

    /// <summary>Marca a area arrastada na pagina atual (pontos da tela, ja com o zoom).</summary>
    public void MarcarArea(double x0, double y0, double x1, double y1)
    {
        double k = Zoom * Densidade;
        if (Atual is null || Math.Abs(x1 - x0) < 8 || Math.Abs(y1 - y0) < 8)
        {
            return;
        }

        double x = Math.Clamp(Math.Min(x0, x1) / k, 0, Atual.Largura), y = Math.Clamp(Math.Min(y0, y1) / k, 0, Atual.Altura);
        double w = Math.Min(Math.Abs(x1 - x0) / k, Atual.Largura - x), h = Math.Min(Math.Abs(y1 - y0) / k, Atual.Altura - y);
        AreaMarcada = (PaginaAtual, new RetanguloPdf(x, y, w, h));
        AvisarArea();
    }

    public void LimparArea()
    {
        AreaMarcada = null;
        AvisarArea();
    }

    private void AvisarArea()
    {
        OnPropertyChanged(nameof(AreaNaTela));
        OnPropertyChanged(nameof(TemAreaNaTela));
        AreaMudou?.Invoke();
    }

    /// <summary>Pixels por ponto da tela (DPI do Windows / 72). A view informa.</summary>
    public double Densidade { get; set; } = 96.0 / 72;

    public bool TemPaginas => Paginas.Count > 0;
    public string TextoPagina => Paginas.Count == 0 ? "" : $"{PaginaAtual + 1} de {Paginas.Count}";
    public string TextoZoom => $"{Math.Round(Zoom * 100)}%";
    public PaginaVisualVm? Atual => PaginaAtual >= 0 && PaginaAtual < Paginas.Count ? Paginas[PaginaAtual] : null;

    /// <summary>Avisada quando a pessoa clica numa miniatura com <see cref="ModoMarcar"/> (marcadas mudaram).</summary>
    public event Action? MarcadasMudaram;

    /// <summary>Abre os arquivos em sequencia, todas as paginas, sem giro extra.</summary>
    public Task AbrirAsync(IReadOnlyList<string> arquivos) => AbrirAsync(arquivos.SelectMany(Todas).ToList());

    private IEnumerable<(string, int, int)> Todas(string arquivo)
    {
        var doc = Documento(arquivo);
        return doc is null ? [] : Enumerable.Range(0, doc.Paginas).Select(i => (arquivo, i, 0));
    }

    /// <summary>Abre paginas escolhidas (arquivo, pagina, giro), na ordem dada. Usado pelo editor.</summary>
    public Task AbrirAsync(IReadOnlyList<(string Arquivo, int Pagina, int Giro)> paginas)
    {
        _miniaturas.Cancel();
        _miniaturas = new CancellationTokenSource();
        Erro = "";
        Paginas.Clear();
        Destaques.Clear();
        _resultados = [];
        _resultadoAtual = -1;
        TextoBusca = "";
        if (AreaMarcada is not null)
        {
            LimparArea();
        }

        foreach (var (arquivo, pagina, giro) in paginas)
        {
            var doc = Documento(arquivo);
            if (doc is null || pagina < 0 || pagina >= doc.Paginas)
            {
                continue;
            }

            var (w, h) = doc.Tamanho(pagina);
            Paginas.Add(new PaginaVisualVm(arquivo, pagina, w, h, giro) { Indice = Paginas.Count });
        }

        // Fecha o que nao esta mais na previa.
        lock (_travaDocs)
        {
            foreach (string sobra in _docs.Keys.Where(k => Paginas.All(p => !string.Equals(p.Arquivo, k, StringComparison.OrdinalIgnoreCase))).ToList())
            {
                _docs[sobra].Dispose();
                _docs.Remove(sobra);
            }
        }

        PaginaAtual = Math.Clamp(PaginaAtual, 0, Math.Max(0, Paginas.Count - 1));
        OnPropertyChanged(nameof(TemPaginas));
        OnPropertyChanged(nameof(TextoPagina));
        OnPropertyChanged(nameof(Atual));
        Recalcular();
        return CarregarMiniaturasAsync(_miniaturas.Token);
    }

    public void Fechar() => _ = AbrirAsync(Array.Empty<(string, int, int)>());

    private DocumentoVisualizado? Documento(string arquivo)
    {
        lock (_travaDocs)
        {
            if (_docs.TryGetValue(arquivo, out var aberto))
            {
                return aberto;
            }

            try
            {
                var doc = DocumentoVisualizado.Abrir(arquivo);
                _docs[arquivo] = doc;
                return doc;
            }
            catch (PdfInvalidoException ex)
            {
                Erro = ex.Message;
                return null;
            }
        }
    }

    private async Task CarregarMiniaturasAsync(CancellationToken cancelamento)
    {
        var lista = Paginas.ToList();
        Carregando = lista.Count > 0;
        try
        {
            await Task.Run(() =>
            {
                foreach (var p in lista)
                {
                    cancelamento.ThrowIfCancellationRequested();
                    var img = Desenhar(p, p.LarguraMiniatura / p.Largura * Densidade);
                    _ui.Executar(() => p.Miniatura = img);
                }
            }, cancelamento);
        }
        catch (OperationCanceledException)
        {
            // Outro arquivo foi aberto.
        }
        finally
        {
            if (!cancelamento.IsCancellationRequested)
            {
                Carregando = false;
            }
        }
    }

    private PaginaDesenhada? Desenhar(PaginaVisualVm p, double escala)
    {
        var doc = Documento(p.Arquivo);
        if (doc is null)
        {
            return null;
        }

        try
        {
            return doc.Desenhar(p.PaginaNoArquivo, escala, p.Giro);
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>A view informa o tamanho da area da pagina grande (para ajustar a largura ou a pagina).</summary>
    public void DefinirArea(double largura, double altura)
    {
        if (largura < 50 || altura < 50 || (Math.Abs(largura - _areaLargura) < 1 && Math.Abs(altura - _areaAltura) < 1))
        {
            return;
        }

        (_areaLargura, _areaAltura) = (largura, altura);
        Recalcular();
    }

    private bool _recalculando;

    private void Recalcular()
    {
        if (_recalculando)
        {
            return;
        }

        _recalculando = true;
        try
        {
            if (Atual is { } p && Ajuste != AjusteVisual.Livre)
            {
                double margem = 24;
                double porLargura = (_areaLargura - margem) / (p.Largura * Densidade);
                double porPagina = Math.Min(porLargura, (_areaAltura - margem) / (p.Altura * Densidade));
                Zoom = Math.Clamp(Ajuste == AjusteVisual.Largura ? porLargura : porPagina, ZoomMinimo, ZoomMaximo);
            }

            foreach (var pg in Paginas)
            {
                pg.LarguraNaTela = pg.Largura * Zoom * Densidade;
                pg.AlturaNaTela = pg.Altura * Zoom * Densidade;
            }

            AtualizarDestaques();
            _ = DesenharPertoAsync();
        }
        finally
        {
            _recalculando = false;
        }
    }

    /// <summary>Desenha a pagina atual e as vizinhas na escala do zoom; solta as distantes (memoria limitada).</summary>
    public async Task DesenharPertoAsync()
    {
        _grandes?.Cancel();
        var cancelar = _grandes = new CancellationTokenSource();
        int atual = PaginaAtual;
        double zoom = Zoom;
        var perto = Paginas.Where(p => Math.Abs(p.Indice - atual) <= (Continua ? 2 : 0)).OrderBy(p => Math.Abs(p.Indice - atual)).ToList();
        foreach (var longe in Paginas.Where(p => p.Grande is not null && !perto.Contains(p)))
        {
            longe.Grande = null;
        }

        try
        {
            await Task.Run(() =>
            {
                foreach (var p in perto)
                {
                    cancelar.Token.ThrowIfCancellationRequested();
                    double escala = zoom * Densidade;
                    if (p.Grande is { } ja && Math.Abs(ja.Largura - p.Largura * escala) < 2)
                    {
                        continue;
                    }

                    var img = Desenhar(p, escala);
                    if (!cancelar.Token.IsCancellationRequested)
                    {
                        _ui.Executar(() => p.Grande = img);
                    }
                }
            }, cancelar.Token);
        }
        catch (OperationCanceledException)
        {
            // Zoom ou pagina mudou de novo.
        }
    }

    partial void OnPaginaAtualChanged(int value)
    {
        OnPropertyChanged(nameof(TextoPagina));
        OnPropertyChanged(nameof(AreaNaTela));
        OnPropertyChanged(nameof(TemAreaNaTela));
        OnPropertyChanged(nameof(Atual));
        if (Ajuste == AjusteVisual.Pagina)
        {
            Recalcular(); // paginas de tamanhos diferentes (A4 e A1)
        }
        else
        {
            AtualizarDestaques();
            _ = DesenharPertoAsync();
        }
    }

    partial void OnZoomChanged(double value)
    {
        OnPropertyChanged(nameof(TextoZoom));
        OnPropertyChanged(nameof(AreaNaTela));
        OnPropertyChanged(nameof(TemAreaNaTela));
        if (!_recalculando)
        {
            Recalcular();
        }
    }

    partial void OnAjusteChanged(AjusteVisual value) => Recalcular();

    partial void OnContinuaChanged(bool value) => _ = DesenharPertoAsync();

    [RelayCommand]
    private void Proxima() => PaginaAtual = Math.Min(Paginas.Count - 1, PaginaAtual + 1);

    [RelayCommand]
    private void Anterior() => PaginaAtual = Math.Max(0, PaginaAtual - 1);

    [RelayCommand]
    private void Primeira() => PaginaAtual = 0;

    [RelayCommand]
    private void Ultima() => PaginaAtual = Math.Max(0, Paginas.Count - 1);

    [RelayCommand]
    private void IrParaPagina()
    {
        if (int.TryParse(IrPara.Trim(), out int n) && n >= 1 && n <= Paginas.Count)
        {
            PaginaAtual = n - 1;
        }

        IrPara = "";
    }

    [RelayCommand]
    private void Aumentar()
    {
        Ajuste = AjusteVisual.Livre;
        Zoom = Math.Min(ZoomMaximo, Zoom * 1.25);
    }

    [RelayCommand]
    private void Diminuir()
    {
        Ajuste = AjusteVisual.Livre;
        Zoom = Math.Max(ZoomMinimo, Zoom / 1.25);
    }

    [RelayCommand]
    private void AjustarLargura() => Ajuste = AjusteVisual.Largura;

    [RelayCommand]
    private void AjustarPagina() => Ajuste = AjusteVisual.Pagina;

    /// <summary>Clique na miniatura: vai para a pagina; em modo marcar, marca ou desmarca.</summary>
    [RelayCommand]
    private void ClicarMiniatura(PaginaVisualVm pagina)
    {
        PaginaAtual = pagina.Indice;
        if (ModoMarcar)
        {
            pagina.Marcada = !pagina.Marcada;
            MarcadasMudaram?.Invoke();
        }
    }

    partial void OnBuscaChanged(string value)
    {
        _resultados = [];
        _resultadoAtual = -1;
        TextoBusca = "";
        Destaques.Clear();
    }

    /// <summary>Busca (em segundo plano) e vai para o proximo resultado. PDF escaneado avisa que nao ha texto.</summary>
    [RelayCommand]
    private async Task BuscarProximoAsync() => await IrResultadoAsync(+1);

    [RelayCommand]
    private async Task BuscarAnteriorAsync() => await IrResultadoAsync(-1);

    private async Task IrResultadoAsync(int passo)
    {
        if (string.IsNullOrWhiteSpace(Busca) || Paginas.Count == 0)
        {
            return;
        }

        if (_resultados.Count == 0)
        {
            string termo = Busca.Trim();
            var paginas = Paginas.ToList();
            var (achados, temTexto) = await Task.Run(() =>
            {
                var lista = new List<ResultadoBusca>();
                bool texto = false;
                foreach (var grupo in paginas.GroupBy(p => p.Arquivo, StringComparer.OrdinalIgnoreCase))
                {
                    var doc = Documento(grupo.Key);
                    if (doc is null)
                    {
                        continue;
                    }

                    texto |= grupo.Any(p => doc.Letras(p.PaginaNoArquivo) > 0);
                    foreach (var r in doc.Buscar(termo))
                    {
                        // Para a posicao na previa (pode ter giro e outra ordem).
                        foreach (var p in grupo.Where(p => p.PaginaNoArquivo == r.Pagina))
                        {
                            lista.Add(new ResultadoBusca(p.Indice, r.Retangulos.Select(x => Girar(x, doc.Tamanho(r.Pagina), p.Giro)).ToList()));
                        }
                    }
                }

                return (lista.OrderBy(r => r.Pagina).ToList(), texto);
            });
            _resultados = achados;
            if (achados.Count == 0)
            {
                TextoBusca = temTexto ? "Não encontrado." : "Sem texto (PDF escaneado): busca indisponível.";
                return;
            }
        }

        _resultadoAtual = (_resultadoAtual + passo + _resultados.Count) % _resultados.Count;
        TextoBusca = $"{_resultadoAtual + 1} de {_resultados.Count}";
        if (PaginaAtual != _resultados[_resultadoAtual].Pagina)
        {
            PaginaAtual = _resultados[_resultadoAtual].Pagina;
        }
        else
        {
            AtualizarDestaques();
        }
    }

    /// <summary>Retangulo da pagina sem o giro da edicao para a pagina girada.</summary>
    internal static RetanguloPdf Girar(RetanguloPdf r, (double Largura, double Altura) pagina, int giro) => EditorPdfGiro.Normalizar(giro) switch
    {
        90 => new RetanguloPdf(pagina.Altura - r.Y - r.Altura, r.X, r.Altura, r.Largura),
        180 => new RetanguloPdf(pagina.Largura - r.X - r.Largura, pagina.Altura - r.Y - r.Altura, r.Largura, r.Altura),
        270 => new RetanguloPdf(r.Y, pagina.Largura - r.X - r.Largura, r.Altura, r.Largura),
        _ => r,
    };

    private void AtualizarDestaques()
    {
        Destaques.Clear();
        if (_resultadoAtual < 0 || _resultadoAtual >= _resultados.Count)
        {
            return;
        }

        double k = Zoom * Densidade;
        foreach (var r in _resultados.Where(r => r.Pagina == PaginaAtual).SelectMany(r => r.Retangulos))
        {
            Destaques.Add(new RetanguloPdf(r.X * k, r.Y * k, r.Largura * k, r.Altura * k));
        }
    }

    /// <summary>Paginas quase em branco (so marca; quem apaga e a pessoa).</summary>
    public async Task<int> MarcarEmBrancoAsync(CancellationToken cancelamento = default)
    {
        var lista = Paginas.ToList();
        var brancas = await Task.Run(() => lista.Where(p =>
        {
            cancelamento.ThrowIfCancellationRequested();
            var doc = Documento(p.Arquivo);
            return doc is not null && doc.Tinta(p.PaginaNoArquivo) < PaginasEmBranco.LimiteDeTinta;
        }).ToList(), cancelamento);
        foreach (var p in lista)
        {
            p.EmBranco = brancas.Contains(p);
        }

        return brancas.Count;
    }

    /// <summary>Paginas marcadas como texto de intervalos ("1-3, 5").</summary>
    public string MarcadasComoIntervalos()
    {
        var numeros = Paginas.Where(p => p.Marcada).Select(p => p.Numero).Order().ToList();
        var partes = new List<string>();
        for (int i = 0; i < numeros.Count;)
        {
            int j = i;
            while (j + 1 < numeros.Count && numeros[j + 1] == numeros[j] + 1)
            {
                j++;
            }

            partes.Add(i == j ? $"{numeros[i]}" : $"{numeros[i]}-{numeros[j]}");
            i = j + 1;
        }

        return string.Join(", ", partes);
    }

    public void Dispose()
    {
        _miniaturas.Cancel();
        _grandes?.Cancel();
        lock (_travaDocs)
        {
            foreach (var d in _docs.Values)
            {
                d.Dispose();
            }

            _docs.Clear();
        }
    }
}
