using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spobras.App.Servicos;
using Spobras.Core;
using Spobras.Core.Nomes;
using Spobras.Core.Tarefas;
using Spobras.Documentos.Pdf;

namespace Spobras.App.ViewModels;

public enum FerramentaEditor
{
    Selecionar,
    Texto,
    Certo,
    Errado,
    Ponto,
    Data,
    Carimbo,
    Retangulo,
    Elipse,
    Linha,
    Seta,
    Realce,
    Livre,
    Imagem,
    Corretivo,
}

public enum OndeCarimbo
{
    SoNestaPagina,
    NaUltimaPagina,
    EmTodasAsPaginas,
}

/// <summary>Pagina na edicao, com identidade propria (os itens por cima seguem a pagina quando ela muda de lugar).</summary>
public sealed record PaginaEditor(Guid Id, PaginaEdicao Pagina);

/// <summary>Item por cima na edicao. <see cref="PaginaId"/> vazio = em todas as paginas.</summary>
public sealed record ItemEditor(Guid Id, Guid PaginaId, ItemSobre Item);

/// <summary>Campo de formulario na edicao: valor e lugar atuais (lugar na pagina como esta no arquivo, sem o giro da edicao).</summary>
public sealed record CampoEditor(string Arquivo, CampoFormulario Original, string Valor, bool Marcado, RetanguloPdf Lugar)
{
    public bool Mudou => Valor != Original.Valor || Marcado != Original.Marcado || Lugar != Original.Lugar;
}

public sealed record EstadoEditor(ImmutableList<PaginaEditor> Paginas, ImmutableList<ItemEditor> Itens, ImmutableList<CampoEditor> Campos)
{
    public static readonly EstadoEditor Vazio = new([], [], []);
}

/// <summary>Item da pagina atual, ja na escala da tela, para a view desenhar e arrastar.</summary>
public sealed record ItemNaTela(Guid Id, ItemSobre Item, double X, double Y, double Largura, double Altura, bool Selecionado, bool EmTodas)
{
    public string Tipo => Item.GetType().Name;
    public string Texto => Item switch
    {
        TextoSobre t => t.Texto,
        CorretivoSobre c => c.Texto,
        _ => "",
    };
}

/// <summary>Campo de formulario da pagina atual, na escala da tela.</summary>
public sealed record CampoNaTela(string Nome, TipoCampo Tipo, string Valor, bool Marcado, IReadOnlyList<string> Opcoes, double X, double Y, double Largura, double Altura);

/// <summary>
/// Editar PDF (so no PC): paginas (reordenar, girar, inverter, apagar, duplicar, extrair, inserir, achar em branco),
/// itens por cima (texto, marcas, data, formas, realce, desenho a mao, imagem, corrigir trecho e carimbo de identificacao)
/// e formularios. Tudo com Desfazer e Refazer. Salvar mostra a previa do arquivo novo; o original nunca muda.
/// </summary>
public sealed partial class EditorPdfVm : ObservableObject, IDisposable
{
    private const double Margem = 36; // pontos (cerca de 1,27 cm): linha de encaixe
    private const double Encaixe = 6;

    private readonly IDialogos _dialogos;
    private readonly ServicoOperacoes _operacoes;
    private readonly ServicoCarimbos _carimbos;
    private readonly string _pastaTemporaria;
    private readonly List<EstadoEditor> _desfazer = [];
    private readonly List<EstadoEditor> _refazer = [];
    private readonly List<string> _temporarios = [];
    private EstadoEditor? _antesDoGesto;
    private string? _previa;

    public EditorPdfVm(IDialogos dialogos, ServicoOperacoes operacoes, ServicoCarimbos carimbos, IInterface ui, string pastaTemporaria)
    {
        _dialogos = dialogos;
        _operacoes = operacoes;
        _carimbos = carimbos;
        _pastaTemporaria = pastaTemporaria;
        Visualizador = new VisualizadorVm(ui) { Ajuste = AjusteVisual.Pagina };
        Previa = new VisualizadorVm(ui) { Ajuste = AjusteVisual.Largura };
        Visualizador.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(VisualizadorVm.PaginaAtual) or nameof(VisualizadorVm.Zoom))
            {
                AtualizarTela();
            }
        };
        RecarregarCarimbos();
    }

    public VisualizadorVm Visualizador { get; }

    /// <summary>Previa do arquivo novo, antes de salvar.</summary>
    public VisualizadorVm Previa { get; }

    public EstadoEditor Estado { get; private set; } = EstadoEditor.Vazio;

    public ObservableCollection<ItemNaTela> ItensDaPagina { get; } = [];
    public ObservableCollection<CampoNaTela> CamposDaPagina { get; } = [];
    public ObservableCollection<CarimboIdentificacao> MeusCarimbos { get; } = [];
    public ObservableCollection<string> Avisos { get; } = [];

    [ObservableProperty]
    private string? _arquivo;

    [ObservableProperty]
    private FerramentaEditor _ferramenta = FerramentaEditor.Selecionar;

    [ObservableProperty]
    private Guid? _selecionado;

    [ObservableProperty]
    private bool _moverCampos;

    [ObservableProperty]
    private bool _mostrandoPrevia;

    [ObservableProperty]
    private bool _ocupado;

    [ObservableProperty]
    private string _mensagem = "";

    // Propriedades novas de texto (e do texto selecionado).
    [ObservableProperty]
    private double _tamanhoTexto = 11;

    [ObservableProperty]
    private string _corTexto = "000000";

    [ObservableProperty]
    private bool _negritoTexto;

    [ObservableProperty]
    private AlinhamentoTexto _alinhamentoTexto;

    [ObservableProperty]
    private string _textoSelecionado = "";

    [ObservableProperty]
    private string _corForma = "C62828";

    [ObservableProperty]
    private double _espessuraForma = 1.5;

    // Carimbo em edicao (o da barra lateral).
    [ObservableProperty]
    private CarimboIdentificacao _carimbo = new();

    [ObservableProperty]
    private OndeCarimbo _ondeCarimbo = OndeCarimbo.SoNestaPagina;

    // Campos do carimbo para a tela (o carimbo e imutavel; cada mudanca troca o registro inteiro).
    public string CarimboApelido { get => Carimbo.Apelido; set => Carimbo = Carimbo with { Apelido = value }; }
    public string CarimboNome { get => Carimbo.Nome; set => Carimbo = Carimbo with { Nome = value }; }
    public string CarimboCargo { get => Carimbo.Cargo; set => Carimbo = Carimbo with { Cargo = value }; }
    public string CarimboRotulo { get => Carimbo.RotuloDocumento; set => Carimbo = Carimbo with { RotuloDocumento = value }; }
    public string CarimboNumero { get => Carimbo.NumeroDocumento; set => Carimbo = Carimbo with { NumeroDocumento = value }; }
    public bool CarimboMoldura { get => Carimbo.Moldura; set => Carimbo = Carimbo with { Moldura = value }; }
    public bool CarimboLinha { get => Carimbo.LinhaAssinatura; set => Carimbo = Carimbo with { LinhaAssinatura = value }; }
    public bool CarimboCentralizado { get => Carimbo.Centralizado; set => Carimbo = Carimbo with { Centralizado = value }; }
    public TamanhoLetraCarimbo CarimboLetra { get => Carimbo.Letra; set => Carimbo = Carimbo with { Letra = value }; }

    /// <summary>Linhas do carimbo como vao aparecer (so as preenchidas).</summary>
    public IReadOnlyList<(string Texto, bool Negrito)> LinhasDoCarimbo => Carimbo.Linhas();

    partial void OnCarimboChanged(CarimboIdentificacao value)
    {
        foreach (string nome in new[] { nameof(CarimboApelido), nameof(CarimboNome), nameof(CarimboCargo), nameof(CarimboRotulo), nameof(CarimboNumero),
                     nameof(CarimboMoldura), nameof(CarimboLinha), nameof(CarimboCentralizado), nameof(CarimboLetra), nameof(LinhasDoCarimbo) })
        {
            OnPropertyChanged(nome);
        }

        // Carimbo selecionado na pagina acompanha o que se digita (mantem o centro).
        _ultimoDigitado = null;
        MudarSelecionado(i =>
        {
            if (i is not CarimboSobre c || c.Carimbo == value)
            {
                return i;
            }

            var (w, h) = value.Medir();
            double k = c.Largura / Math.Max(1, c.Carimbo.Medir().Largura);
            return c with { Carimbo = value, X = c.X + (c.Largura - w * k) / 2, Y = c.Y + (c.Altura - h * k) / 2, Largura = w * k, Altura = h * k };
        });
    }

    /// <summary>Imagem escolhida para a ferramenta Imagem.</summary>
    [ObservableProperty]
    private string? _imagemEscolhida;

    public bool TemArquivo => Arquivo is not null;
    public bool PodeDesfazer => _desfazer.Count > 0;
    public bool PodeRefazer => _refazer.Count > 0;
    public bool TemSelecionado => Selecionado is not null;
    public ItemEditor? ItemSelecionado => Selecionado is { } id ? Estado.Itens.FirstOrDefault(i => i.Id == id) : null;
    public bool SelecionadoEhTexto => ItemSelecionado?.Item is TextoSobre or CorretivoSobre;
    public bool SelecionadoEhCarimbo => ItemSelecionado?.Item is CarimboSobre;
    public bool SelecionadoEhForma => ItemSelecionado?.Item is FormaSobre or MarcaSobre;
    public bool TemCampos => Estado.Campos.Count > 0;

    /// <summary>Painel de texto: ao escrever texto, data ou corrigir trecho, ou com um texto selecionado.</summary>
    public bool MostrarTexto => SelecionadoEhTexto || Ferramenta is FerramentaEditor.Texto or FerramentaEditor.Data or FerramentaEditor.Corretivo;
    public bool MostrarForma => SelecionadoEhForma || Ferramenta is FerramentaEditor.Retangulo or FerramentaEditor.Elipse or FerramentaEditor.Linha
        or FerramentaEditor.Seta or FerramentaEditor.Livre or FerramentaEditor.Certo or FerramentaEditor.Errado or FerramentaEditor.Ponto;
    public bool FerramentaEhImagem => Ferramenta == FerramentaEditor.Imagem;
    public bool MostrarCarimbo => SelecionadoEhCarimbo || Ferramenta == FerramentaEditor.Carimbo;
    public int TotalDePaginas => Estado.Paginas.Count;
    public string Titulo => Arquivo is null ? "Editar PDF" : Path.GetFileName(Arquivo);

    public static IReadOnlyList<KeyValuePair<string, string>> Cores { get; } =
    [
        new("000000", "Preto"),
        new("1565C0", "Azul"),
        new("C62828", "Vermelho"),
        new("2E7D32", "Verde"),
        new("FFEB3B", "Amarelo (realce)"),
    ];

    // ---------------- Abrir ----------------

    /// <summary>Abre um PDF para editar. Mostra os avisos de documento oficial e deixa a pessoa decidir.</summary>
    public async Task<bool> AbrirAsync(string caminho)
    {
        IReadOnlyList<string> avisos;
        IReadOnlyList<CampoFormulario> campos;
        int paginas;
        try
        {
            (avisos, campos, paginas) = await Task.Run(() =>
            {
                using var doc = DocumentoVisualizado.Abrir(caminho);
                return (AvisosPdf.Verificar(caminho), LerCampos(caminho), doc.Paginas);
            });
        }
        catch (PdfInvalidoException ex)
        {
            _dialogos.Avisar("Não foi possível abrir", ex.Message);
            return false;
        }

        if (avisos.Count > 0 && !_dialogos.Confirmar("Documento oficial",
                string.Join("\n\n", avisos) + "\n\nO original não é alterado: a edição gera uma cópia. Editar mesmo assim?", "Editar uma cópia"))
        {
            return false;
        }

        Arquivo = caminho;
        _desfazer.Clear();
        _refazer.Clear();
        Selecionado = null;
        MostrandoPrevia = false;
        Avisos.Clear();
        foreach (string a in avisos)
        {
            Avisos.Add(a);
        }

        Estado = new EstadoEditor(
            [.. Enumerable.Range(0, paginas).Select(i => new PaginaEditor(Guid.NewGuid(), new PaginaEdicao { Arquivo = caminho, Pagina = i }))],
            [],
            [.. campos.Select(c => new CampoEditor(caminho, c, c.Valor, c.Marcado, c.Lugar))]);
        Visualizador.PaginaAtual = 0;
        await SincronizarAsync();
        Mensagem = campos.Count > 0 ? $"Este PDF tem {Formato.Plural(campos.Count, "campo", "campos")} de formulário: preencha direto na página." : "";
        return true;
    }

    private static IReadOnlyList<CampoFormulario> LerCampos(string caminho)
    {
        try
        {
            return FormulariosPdf.Ler(caminho);
        }
        catch (PdfInvalidoException)
        {
            return []; // o PDF abre para ver e editar por cima mesmo sem dar para ler o formulario
        }
    }

    /// <summary>Leva a lista de paginas para a previa (miniaturas e pagina grande).</summary>
    private Task SincronizarAsync()
    {
        OnPropertyChanged(nameof(TemArquivo));
        OnPropertyChanged(nameof(TemCampos));
        OnPropertyChanged(nameof(TotalDePaginas));
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(PodeDesfazer));
        OnPropertyChanged(nameof(PodeRefazer));
        var tarefa = Visualizador.AbrirAsync(Estado.Paginas
            .Select(p => (p.Pagina.Arquivo ?? Branca(p.Pagina), p.Pagina.Arquivo is null ? 0 : p.Pagina.Pagina, p.Pagina.Giro)).ToList());
        AtualizarTela();
        return tarefa;
    }

    /// <summary>Pagina em branco tambem precisa de um arquivo para a previa: um PDF de uma pagina, feito uma vez por tamanho.</summary>
    private string Branca(PaginaEdicao p)
    {
        string nome = Path.Combine(_pastaTemporaria, $"branca-{Math.Round(p.LarguraBranca)}x{Math.Round(p.AlturaBranca)}.pdf");
        if (!File.Exists(nome))
        {
            Directory.CreateDirectory(_pastaTemporaria);
            using var doc = new PdfSharp.Pdf.PdfDocument();
            var pagina = doc.AddPage();
            pagina.Width = PdfSharp.Drawing.XUnit.FromPoint(p.LarguraBranca);
            pagina.Height = PdfSharp.Drawing.XUnit.FromPoint(p.AlturaBranca);
            doc.Save(nome);
            _temporarios.Add(nome);
        }

        return nome;
    }

    // ---------------- Desfazer ----------------

    private void Registrar()
    {
        _desfazer.Add(Estado);
        if (_desfazer.Count > 200)
        {
            _desfazer.RemoveAt(0);
        }

        _refazer.Clear();
    }

    private Task Aplicar(EstadoEditor novo, bool registrar = true)
    {
        if (registrar)
        {
            Registrar();
        }

        Estado = novo;
        if (Selecionado is { } id && novo.Itens.All(i => i.Id != id))
        {
            Selecionado = null;
        }

        return SincronizarAsync();
    }

    /// <summary>Mudanca so nos itens ou campos: nao precisa redesenhar as paginas.</summary>
    private void AplicarItens(EstadoEditor novo, bool registrar = true)
    {
        if (registrar)
        {
            Registrar();
        }

        Estado = novo;
        if (Selecionado is { } id && novo.Itens.All(i => i.Id != id))
        {
            Selecionado = null;
        }

        OnPropertyChanged(nameof(PodeDesfazer));
        OnPropertyChanged(nameof(PodeRefazer));
        AtualizarTela();
    }

    [RelayCommand]
    private async Task DesfazerAsync()
    {
        if (_desfazer.Count == 0)
        {
            return;
        }

        _refazer.Add(Estado);
        var anterior = _desfazer[^1];
        _desfazer.RemoveAt(_desfazer.Count - 1);
        await TrocarEstado(anterior);
    }

    [RelayCommand]
    private async Task RefazerAsync()
    {
        if (_refazer.Count == 0)
        {
            return;
        }

        _desfazer.Add(Estado);
        var proximo = _refazer[^1];
        _refazer.RemoveAt(_refazer.Count - 1);
        await TrocarEstado(proximo);
    }

    private Task TrocarEstado(EstadoEditor novo)
    {
        bool paginasIguais = novo.Paginas.SequenceEqual(Estado.Paginas);
        if (paginasIguais)
        {
            AplicarItens(novo, registrar: false);
            return Task.CompletedTask;
        }

        return Aplicar(novo, registrar: false);
    }

    // ---------------- Paginas ----------------

    /// <summary>Indices (na ordem) das paginas selecionadas nas miniaturas; sem selecao, a pagina atual.</summary>
    public IReadOnlyList<int> Selecionadas()
    {
        var marcadas = Visualizador.Paginas.Where(p => p.Selecionada).Select(p => p.Indice).Order().ToList();
        return marcadas.Count > 0 ? marcadas : Estado.Paginas.Count > 0 ? [Math.Clamp(Visualizador.PaginaAtual, 0, Estado.Paginas.Count - 1)] : [];
    }

    private Task Girar(int graus)
    {
        var sel = Selecionadas().ToHashSet();
        if (sel.Count == 0)
        {
            return Task.CompletedTask;
        }

        var paginas = Estado.Paginas.Select((p, i) => sel.Contains(i) ? p with { Pagina = p.Pagina with { Giro = EditorPdfGiro.Normalizar(p.Pagina.Giro + graus) } } : p);
        // Itens por cima de pagina girada ficam onde estavam no papel? Nao: a pessoa ve a pagina girada; os itens
        // ficam presos a pagina e giram junto (o lugar e convertido).
        var itens = Estado.Itens.Select(i =>
        {
            int indice = Estado.Paginas.FindIndex(p => p.Id == i.PaginaId);
            if (indice < 0 || !sel.Contains(indice))
            {
                return i;
            }

            var tamanho = TamanhoNaTela(indice);
            return i with { Item = GirarItem(i.Item, tamanho, graus) };
        });
        return Aplicar(Estado with { Paginas = [.. paginas], Itens = [.. itens] });
    }

    [RelayCommand]
    private Task GirarDireita() => Girar(90);

    [RelayCommand]
    private Task GirarEsquerda() => Girar(-90);

    [RelayCommand]
    private Task Girar180() => Girar(180);

    /// <summary>Inverte a ordem da selecao (2 ou mais) ou de todas.</summary>
    [RelayCommand]
    private Task Inverter()
    {
        var sel = Visualizador.Paginas.Where(p => p.Selecionada).Select(p => p.Indice).Order().ToList();
        if (sel.Count < 2)
        {
            sel = [.. Enumerable.Range(0, Estado.Paginas.Count)];
        }

        var paginas = Estado.Paginas.ToList();
        var invertidas = sel.Select(i => Estado.Paginas[i]).Reverse().ToList();
        for (int k = 0; k < sel.Count; k++)
        {
            paginas[sel[k]] = invertidas[k];
        }

        return Aplicar(Estado with { Paginas = [.. paginas] });
    }

    [RelayCommand]
    private Task Apagar()
    {
        var sel = Selecionadas().ToHashSet();
        if (sel.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (sel.Count >= Estado.Paginas.Count)
        {
            Mensagem = "O PDF precisa de pelo menos uma página. Para descartar tudo, feche sem salvar.";
            return Task.CompletedTask;
        }

        var apagadas = Estado.Paginas.Where((_, i) => sel.Contains(i)).Select(p => p.Id).ToHashSet();
        Mensagem = $"{Formato.Plural(sel.Count, "página apagada", "páginas apagadas")} da cópia. Use Desfazer para voltar.";
        return Aplicar(Estado with
        {
            Paginas = [.. Estado.Paginas.Where(p => !apagadas.Contains(p.Id))],
            Itens = [.. Estado.Itens.Where(i => !apagadas.Contains(i.PaginaId))],
        });
    }

    [RelayCommand]
    private Task Duplicar()
    {
        var sel = Selecionadas().ToHashSet();
        var paginas = new List<PaginaEditor>();
        var itens = Estado.Itens.ToList();
        for (int i = 0; i < Estado.Paginas.Count; i++)
        {
            paginas.Add(Estado.Paginas[i]);
            if (sel.Contains(i))
            {
                var copia = Estado.Paginas[i] with { Id = Guid.NewGuid() };
                paginas.Add(copia);
                itens.AddRange(Estado.Itens.Where(x => x.PaginaId == Estado.Paginas[i].Id).Select(x => x with { Id = Guid.NewGuid(), PaginaId = copia.Id }));
            }
        }

        return Aplicar(Estado with { Paginas = [.. paginas], Itens = [.. itens] });
    }

    /// <summary>Move as paginas selecionadas para antes da posicao <paramref name="destino"/> (arrastar nas miniaturas).</summary>
    public Task MoverPara(int destino)
    {
        var sel = Selecionadas();
        if (sel.Count == 0)
        {
            return Task.CompletedTask;
        }

        var movidas = sel.Select(i => Estado.Paginas[i]).ToList();
        var resto = Estado.Paginas.Where((_, i) => !sel.Contains(i)).ToList();
        int antes = sel.Count(i => i < destino);
        int posicao = Math.Clamp(destino - antes, 0, resto.Count);
        resto.InsertRange(posicao, movidas);
        if (resto.SequenceEqual(Estado.Paginas))
        {
            return Task.CompletedTask;
        }

        var tarefa = Aplicar(Estado with { Paginas = [.. resto] });
        foreach (var p in Visualizador.Paginas)
        {
            p.Selecionada = p.Indice >= posicao && p.Indice < posicao + movidas.Count;
        }

        Visualizador.PaginaAtual = posicao;
        return tarefa;
    }

    [RelayCommand]
    private Task InserirEmBranco()
    {
        int depois = Selecionadas().DefaultIfEmpty(-1).Max();
        var referencia = depois >= 0 ? Visualizador.Paginas.ElementAtOrDefault(depois) : null;
        var nova = new PaginaEditor(Guid.NewGuid(), referencia is null ? PaginaEdicao.EmBranco()
            : PaginaEdicao.EmBranco(referencia.Giro % 180 == 0 ? referencia.Largura : referencia.Altura, referencia.Giro % 180 == 0 ? referencia.Altura : referencia.Largura));
        return Aplicar(Estado with { Paginas = Estado.Paginas.Insert(depois + 1, nova) });
    }

    [RelayCommand]
    private async Task InserirPdf()
    {
        var arquivos = _dialogos.EscolherArquivos("Escolha os PDFs para inserir", "Arquivos PDF|*.pdf");
        await InserirArquivosAsync(arquivos);
    }

    /// <summary>Insere todas as paginas dos PDFs depois da selecao (ou da pagina atual).</summary>
    public async Task InserirArquivosAsync(IReadOnlyList<string> arquivos)
    {
        if (arquivos.Count == 0 || !TemArquivo)
        {
            return;
        }

        var novas = new List<PaginaEditor>();
        var campos = new List<CampoEditor>();
        foreach (string arquivo in arquivos)
        {
            try
            {
                int n = await Task.Run(() =>
                {
                    using var d = DocumentoVisualizado.Abrir(arquivo);
                    return d.Paginas;
                });
                novas.AddRange(Enumerable.Range(0, n).Select(i => new PaginaEditor(Guid.NewGuid(), new PaginaEdicao { Arquivo = arquivo, Pagina = i })));
                if (Estado.Campos.All(c => !string.Equals(c.Arquivo, arquivo, StringComparison.OrdinalIgnoreCase)))
                {
                    campos.AddRange(LerCampos(arquivo).Select(c => new CampoEditor(arquivo, c, c.Valor, c.Marcado, c.Lugar)));
                }
            }
            catch (PdfInvalidoException ex)
            {
                _dialogos.Avisar("Não foi possível inserir", ex.Message);
            }
        }

        if (novas.Count == 0)
        {
            return;
        }

        int depois = Selecionadas().DefaultIfEmpty(-1).Max();
        await Aplicar(Estado with { Paginas = Estado.Paginas.InsertRange(depois + 1, novas), Campos = Estado.Campos.AddRange(campos) });
        Visualizador.PaginaAtual = depois + 1;
    }

    [RelayCommand]
    private async Task InserirFotos()
    {
        var fotos = _dialogos.EscolherArquivos("Escolha as fotos para inserir", "Fotos|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif");
        if (fotos.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(_pastaTemporaria);
        string pdf = Path.Combine(_pastaTemporaria, $"fotos-{Guid.NewGuid():N}.pdf");
        try
        {
            Ocupado = true;
            await Task.Run(() => FerramentasPdf.FotosEmPdf(fotos, pdf));
            _temporarios.Add(pdf);
        }
        catch (Exception ex) when (ex is PdfInvalidoException or Spobras.Documentos.Imagens.FotoInvalidaException or IOException)
        {
            _dialogos.Avisar("Não foi possível inserir as fotos", ex.Message);
            return;
        }
        finally
        {
            Ocupado = false;
        }

        await InserirArquivosAsync([pdf]);
    }

    /// <summary>Marca as paginas quase em branco para revisar; nunca apaga sozinho.</summary>
    [RelayCommand]
    private async Task ProcurarEmBranco()
    {
        Ocupado = true;
        try
        {
            int n = await Visualizador.MarcarEmBrancoAsync();
            foreach (var p in Visualizador.Paginas)
            {
                p.Selecionada = p.EmBranco;
            }

            Mensagem = n == 0
                ? "Nenhuma página quase em branco."
                : $"{Formato.Plural(n, "página quase em branco ficou selecionada", "páginas quase em branco ficaram selecionadas")} para você revisar. Confira e, se quiser, use Apagar.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Salva as paginas selecionadas como um PDF novo, ja com o que foi acrescentado nelas.</summary>
    [RelayCommand]
    private async Task Extrair()
    {
        var sel = Selecionadas();
        if (sel.Count == 0 || Arquivo is null || _dialogos.EscolherPasta("Salvar as páginas extraídas em", Path.GetDirectoryName(Arquivo)) is not { } pasta)
        {
            return;
        }

        var ids = sel.Select(i => Estado.Paginas[i].Id).ToHashSet();
        var parcial = Estado with { Paginas = [.. Estado.Paginas.Where(p => ids.Contains(p.Id))] };
        string nome = $"{Path.GetFileNameWithoutExtension(Arquivo)} (páginas {Visualizador.Paginas.Where(p => sel.Contains(p.Indice)).Select(p => p.Numero).ToIntervalos()}).pdf";
        string saida = Path.Combine(pasta, NomeArquivo.Livre(NomeArquivo.Corrigir(nome), n => File.Exists(Path.Combine(pasta, n))));
        await GravarAsync(parcial, saida, $"Extraiu {Formato.Plural(sel.Count, "página", "páginas")}");
    }

    // ---------------- Itens por cima ----------------

    private Guid PaginaAtualId => Estado.Paginas.ElementAtOrDefault(Visualizador.PaginaAtual)?.Id ?? Guid.Empty;

    private (double Largura, double Altura) TamanhoNaTela(int indice) =>
        Visualizador.Paginas.ElementAtOrDefault(indice) is { } p ? (p.Largura, p.Altura) : (595.28, 841.89);

    /// <summary>Clique na pagina (em pontos) com a ferramenta atual: cria o item e deixa selecionado.</summary>
    public void ClicarNaPagina(double x, double y)
    {
        if (!TemArquivo || Estado.Paginas.Count == 0)
        {
            return;
        }

        var (w, h) = TamanhoNaTela(Visualizador.PaginaAtual);
        ItemSobre? novo = Ferramenta switch
        {
            FerramentaEditor.Texto => NovoTexto(x, y, 220, TamanhoTexto * 1.6, "Texto"),
            FerramentaEditor.Data => NovoTexto(x, y, 90, TamanhoTexto * 1.6, DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
            FerramentaEditor.Certo => new MarcaSobre(0, x - 9, y - 9, 18, 18, TipoMarca.Certo) { Cor = CorTexto },
            FerramentaEditor.Errado => new MarcaSobre(0, x - 9, y - 9, 18, 18, TipoMarca.Errado) { Cor = CorTexto },
            FerramentaEditor.Ponto => new MarcaSobre(0, x - 6, y - 6, 12, 12, TipoMarca.Ponto) { Cor = CorTexto },
            FerramentaEditor.Corretivo => new CorretivoSobre(0, x, y, 160, TamanhoTexto * 1.6, "") { Tamanho = TamanhoTexto },
            FerramentaEditor.Imagem when ImagemEscolhida is { } img => NovaImagem(img, x, y),
            _ => null,
        };

        if (Ferramenta == FerramentaEditor.Carimbo)
        {
            PorCarimbo(x, y);
            return;
        }

        if (novo is null)
        {
            if (Ferramenta == FerramentaEditor.Selecionar)
            {
                Selecionado = null;
            }

            return;
        }

        Acrescentar(Encaixar(novo, w, h), PaginaAtualId);
        if (novo is CorretivoSobre)
        {
            AvisarCorretivo();
        }
    }

    private TextoSobre NovoTexto(double x, double y, double largura, double altura, string texto) =>
        new(0, x, y, largura, altura, texto) { Tamanho = TamanhoTexto, Cor = CorTexto, Negrito = NegritoTexto, Alinhamento = AlinhamentoTexto };

    private ImagemSobre? NovaImagem(string caminho, double x, double y)
    {
        try
        {
            var info = Spobras.Documentos.Imagens.Fotos.Ler(caminho);
            double largura = 150, altura = largura * info.Altura / Math.Max(1, info.Largura);
            return new ImagemSobre(0, x, y, largura, altura, caminho);
        }
        catch (Spobras.Documentos.Imagens.FotoInvalidaException ex)
        {
            Mensagem = ex.Message;
            return null;
        }
    }

    /// <summary>Arrastar na pagina vazia: desenha formas, realce, corretivo ou caixa de texto do tamanho arrastado.</summary>
    public void ArrastarNaPagina(double x0, double y0, double x1, double y1)
    {
        if (!TemArquivo)
        {
            return;
        }

        double x = Math.Min(x0, x1), y = Math.Min(y0, y1), w = Math.Abs(x1 - x0), h = Math.Abs(y1 - y0);
        if (w < 3 && h < 3)
        {
            ClicarNaPagina(x0, y0);
            return;
        }

        ItemSobre? novo = Ferramenta switch
        {
            FerramentaEditor.Retangulo => new FormaSobre(0, x, y, w, h, TipoForma.Retangulo) { Cor = CorForma, Espessura = EspessuraForma },
            FerramentaEditor.Elipse => new FormaSobre(0, x, y, w, h, TipoForma.Elipse) { Cor = CorForma, Espessura = EspessuraForma },
            FerramentaEditor.Realce => new FormaSobre(0, x, y, w, h, TipoForma.Realce) { Cor = "FFEB3B" },
            FerramentaEditor.Linha => new FormaSobre(0, x, y, w, h, TipoForma.Linha) { Cor = CorForma, Espessura = EspessuraForma, Pontos = [(x0, y0), (x1, y1)] },
            FerramentaEditor.Seta => new FormaSobre(0, x, y, w, h, TipoForma.Seta) { Cor = CorForma, Espessura = EspessuraForma, Pontos = [(x0, y0), (x1, y1)] },
            FerramentaEditor.Corretivo => new CorretivoSobre(0, x, y, w, Math.Max(h, TamanhoTexto * 1.4), "") { Tamanho = TamanhoTexto },
            FerramentaEditor.Texto => NovoTexto(x, y, Math.Max(w, 40), Math.Max(h, TamanhoTexto * 1.6), "Texto"),
            _ => null,
        };
        if (novo is null)
        {
            return;
        }

        Acrescentar(novo, PaginaAtualId);
        if (novo is CorretivoSobre)
        {
            AvisarCorretivo();
        }
    }

    /// <summary>Desenho a mao (pontos em pontos da pagina).</summary>
    public void DesenharLivre(IReadOnlyList<(double X, double Y)> pontos)
    {
        if (!TemArquivo || pontos.Count < 2)
        {
            return;
        }

        double x = pontos.Min(p => p.X), y = pontos.Min(p => p.Y);
        Acrescentar(new FormaSobre(0, x, y, Math.Max(1, pontos.Max(p => p.X) - x), Math.Max(1, pontos.Max(p => p.Y) - y), TipoForma.Livre)
        {
            Cor = CorForma,
            Espessura = EspessuraForma,
            Pontos = [.. pontos],
        }, PaginaAtualId);
    }

    private void PorCarimbo(double x, double y)
    {
        var (cw, ch) = Carimbo.Medir();
        var (w, h) = TamanhoNaTela(Visualizador.PaginaAtual);
        var item = (CarimboSobre)Encaixar(new CarimboSobre(0, x - cw / 2, y - ch / 2, cw, ch, Carimbo), w, h);
        Guid pagina = OndeCarimbo switch
        {
            OndeCarimbo.EmTodasAsPaginas => Guid.Empty,
            OndeCarimbo.NaUltimaPagina => Estado.Paginas[^1].Id,
            _ => PaginaAtualId,
        };
        Acrescentar(item, pagina);
        if (OndeCarimbo == OndeCarimbo.NaUltimaPagina)
        {
            Visualizador.PaginaAtual = Estado.Paginas.Count - 1;
        }

        Mensagem = "O carimbo só identifica: a assinatura é feita por cima, no papel ou na versão digital.";
    }

    private void AvisarCorretivo()
    {
        var p = Visualizador.Atual;
        if (p is null)
        {
            return;
        }

        Mensagem = "Corrigir trecho cobre com branco e escreve por cima. No papel fica certo; num PDF digital o texto antigo continua por baixo e pode ser copiado.";
    }

    private void Acrescentar(ItemSobre item, Guid pagina)
    {
        var novo = new ItemEditor(Guid.NewGuid(), pagina, item);
        AplicarItens(Estado with { Itens = Estado.Itens.Add(novo) });
        Selecionado = novo.Id;
        // Texto e corretivo ja ficam prontos para digitar; marcas, formas, carimbo e imagem seguem na ferramenta (varios seguidos).
        if (item is TextoSobre or CorretivoSobre)
        {
            Ferramenta = FerramentaEditor.Selecionar;
        }
    }

    partial void OnFerramentaChanged(FerramentaEditor value)
    {
        if (value == FerramentaEditor.Imagem && ImagemEscolhida is null)
        {
            EscolherImagem();
            if (ImagemEscolhida is null)
            {
                Ferramenta = FerramentaEditor.Selecionar; // desistiu de escolher
                return;
            }
        }

        OnPropertyChanged(nameof(MostrarTexto));
        OnPropertyChanged(nameof(MostrarForma));
        OnPropertyChanged(nameof(MostrarCarimbo));
        OnPropertyChanged(nameof(FerramentaEhImagem));
        Mensagem = value switch
        {
            FerramentaEditor.Texto => "Clique onde o texto vai ficar (ou arraste para escolher a largura).",
            FerramentaEditor.Data => "Clique onde a data de hoje vai ficar.",
            FerramentaEditor.Certo or FerramentaEditor.Errado or FerramentaEditor.Ponto => "Clique nos lugares da marca. Para parar, use Selecionar.",
            FerramentaEditor.Carimbo => "Preencha o carimbo ao lado e clique onde ele vai ficar.",
            FerramentaEditor.Retangulo or FerramentaEditor.Elipse or FerramentaEditor.Linha or FerramentaEditor.Seta or FerramentaEditor.Realce => "Arraste na página para desenhar.",
            FerramentaEditor.Livre => "Desenhe com o mouse segurando o botão.",
            FerramentaEditor.Corretivo => "Arraste sobre o trecho que vai ser coberto e digite o texto certo.",
            _ => Mensagem,
        };
    }

    partial void OnSelecionadoChanged(Guid? value)
    {
        OnPropertyChanged(nameof(TemSelecionado));
        OnPropertyChanged(nameof(ItemSelecionado));
        OnPropertyChanged(nameof(SelecionadoEhTexto));
        OnPropertyChanged(nameof(SelecionadoEhCarimbo));
        OnPropertyChanged(nameof(SelecionadoEhForma));
        OnPropertyChanged(nameof(MostrarTexto));
        OnPropertyChanged(nameof(MostrarForma));
        OnPropertyChanged(nameof(MostrarCarimbo));
        _mudandoSelecao = true;
        switch (ItemSelecionado?.Item)
        {
            case TextoSobre t:
                TextoSelecionado = t.Texto;
                TamanhoTexto = t.Tamanho;
                CorTexto = t.Cor;
                NegritoTexto = t.Negrito;
                AlinhamentoTexto = t.Alinhamento;
                break;
            case CorretivoSobre c:
                TextoSelecionado = c.Texto;
                TamanhoTexto = c.Tamanho;
                break;
            case CarimboSobre cs:
                Carimbo = cs.Carimbo;
                break;
            case FormaSobre f:
                CorForma = f.Tipo == TipoForma.Realce ? CorForma : f.Cor;
                EspessuraForma = f.Espessura;
                break;
        }

        _mudandoSelecao = false;
        AtualizarTela();
    }

    private bool _mudandoSelecao;

    /// <summary>Muda o item selecionado (texto, tamanho, cor, negrito, alinhamento) como um passo do Desfazer.</summary>
    private void MudarSelecionado(Func<ItemSobre, ItemSobre> mudar)
    {
        if (_mudandoSelecao || ItemSelecionado is not { } sel)
        {
            return;
        }

        var novo = mudar(sel.Item);
        if (novo == sel.Item)
        {
            return;
        }

        // Digitar no texto nao enche o Desfazer letra por letra: junta enquanto o mesmo item continua sendo digitado.
        bool juntar = _ultimoDigitado == sel.Id && _antesDoGesto is null;
        if (!juntar)
        {
            Registrar();
        }

        Estado = Estado with { Itens = Estado.Itens.Replace(sel, sel with { Item = novo }) };
        OnPropertyChanged(nameof(PodeDesfazer));
        AtualizarTela();
    }

    private Guid? _ultimoDigitado;

    partial void OnTextoSelecionadoChanged(string value)
    {
        MudarSelecionado(i => i switch
        {
            TextoSobre t => t with { Texto = value, Altura = Math.Max(t.Altura, AlturaDoTexto(value, t.Tamanho)) },
            CorretivoSobre c => c with { Texto = value, Altura = Math.Max(c.Altura, AlturaDoTexto(value, c.Tamanho)) },
            _ => i,
        });
        if (!_mudandoSelecao)
        {
            _ultimoDigitado = Selecionado;
        }
    }

    private static double AlturaDoTexto(string texto, double tamanho) => Math.Max(1, texto.Split('\n').Length) * tamanho * 1.3 + 2;

    partial void OnTamanhoTextoChanged(double value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i switch
        {
            TextoSobre t => t with { Tamanho = value, Altura = Math.Max(t.Altura, AlturaDoTexto(t.Texto, value)) },
            CorretivoSobre c => c with { Tamanho = value },
            _ => i,
        });
    }

    partial void OnCorTextoChanged(string value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i switch
        {
            TextoSobre t => t with { Cor = value },
            MarcaSobre m => m with { Cor = value },
            _ => i,
        });
    }

    partial void OnNegritoTextoChanged(bool value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i is TextoSobre t ? t with { Negrito = value } : i);
    }

    partial void OnAlinhamentoTextoChanged(AlinhamentoTexto value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i is TextoSobre t ? t with { Alinhamento = value } : i);
    }

    partial void OnCorFormaChanged(string value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i is FormaSobre f && f.Tipo != TipoForma.Realce ? f with { Cor = value } : i);
    }

    partial void OnEspessuraFormaChanged(double value)
    {
        _ultimoDigitado = null;
        MudarSelecionado(i => i is FormaSobre f ? f with { Espessura = value } : i);
    }

    [RelayCommand]
    private void ApagarItem()
    {
        if (ItemSelecionado is { } sel)
        {
            AplicarItens(Estado with { Itens = Estado.Itens.Remove(sel) });
            Selecionado = null;
        }
    }

    /// <summary>Clique num item: seleciona.</summary>
    public void Selecionar(Guid id)
    {
        _ultimoDigitado = null;
        Selecionado = id;
    }

    /// <summary>Comeco de arrastar ou redimensionar: o gesto inteiro vira um passo so do Desfazer.</summary>
    public void ComecarGesto()
    {
        _antesDoGesto = Estado;
        _ultimoDigitado = null;
    }

    public void TerminarGesto()
    {
        if (_antesDoGesto is { } antes && antes != Estado)
        {
            _desfazer.Add(antes);
            _refazer.Clear();
            OnPropertyChanged(nameof(PodeDesfazer));
            OnPropertyChanged(nameof(PodeRefazer));
        }

        _antesDoGesto = null;
    }

    /// <summary>Move o item para a posicao (pontos), encaixando nas margens e no centro da pagina.</summary>
    public void MoverItem(Guid id, double x, double y)
    {
        var atual = Estado.Itens.FirstOrDefault(i => i.Id == id);
        if (atual is null)
        {
            return;
        }

        var (w, h) = TamanhoNaTela(Visualizador.PaginaAtual);
        double dx = x - atual.Item.X, dy = y - atual.Item.Y;
        var movido = atual.Item switch
        {
            FormaSobre f when f.Pontos.Count > 0 => f with { X = x, Y = y, Pontos = [.. f.Pontos.Select(p => (p.X + dx, p.Y + dy))] },
            var i => i with { X = x, Y = y },
        };
        var encaixado = Encaixar(movido, w, h);
        if (encaixado is FormaSobre fe && fe.Pontos.Count > 0 && (fe.X != movido.X || fe.Y != movido.Y))
        {
            double ex = fe.X - movido.X, ey = fe.Y - movido.Y;
            encaixado = fe with { Pontos = [.. fe.Pontos.Select(p => (p.X + ex, p.Y + ey))] };
        }

        Estado = Estado with { Itens = Estado.Itens.Replace(atual, atual with { Item = encaixado }) };
        if (_antesDoGesto is null)
        {
            Registrar();
        }

        AtualizarTela();
    }

    /// <summary>Muda o tamanho pelo canto de baixo a direita. Carimbo, imagem e marcas mantem a proporcao.</summary>
    public void RedimensionarItem(Guid id, double largura, double altura)
    {
        var atual = Estado.Itens.FirstOrDefault(i => i.Id == id);
        if (atual is null)
        {
            return;
        }

        largura = Math.Max(8, largura);
        altura = Math.Max(8, altura);
        var i0 = atual.Item;
        if (i0 is CarimboSobre or ImagemSobre or MarcaSobre)
        {
            double k = Math.Max(largura / i0.Largura, altura / i0.Altura);
            (largura, altura) = (i0.Largura * k, i0.Altura * k);
        }

        ItemSobre novo = i0 switch
        {
            FormaSobre f when f.Pontos.Count > 0 => f with
            {
                Largura = largura,
                Altura = altura,
                Pontos = [.. f.Pontos.Select(p => (f.X + (p.X - f.X) * largura / Math.Max(1, f.Largura), f.Y + (p.Y - f.Y) * altura / Math.Max(1, f.Altura)))],
            },
            _ => i0 with { Largura = largura, Altura = altura },
        };
        Estado = Estado with { Itens = Estado.Itens.Replace(atual, atual with { Item = novo }) };
        if (_antesDoGesto is null)
        {
            Registrar();
        }

        AtualizarTela();
    }

    /// <summary>Encaixa as bordas e o centro do item nas margens (36 pontos), nas bordas e no centro da pagina.</summary>
    internal static ItemSobre Encaixar(ItemSobre item, double larguraPagina, double alturaPagina)
    {
        static double Perto(double valor, IEnumerable<double> alvos) => alvos.Where(a => Math.Abs(a - valor) <= Encaixe).OrderBy(a => Math.Abs(a - valor)).Cast<double?>().FirstOrDefault() ?? double.NaN;

        double[] xs = [0, Margem, larguraPagina / 2, larguraPagina - Margem, larguraPagina];
        double[] ys = [0, Margem, alturaPagina / 2, alturaPagina - Margem, alturaPagina];
        double x = item.X, y = item.Y;
        if (Perto(item.X, xs) is var a && !double.IsNaN(a))
        {
            x = a;
        }
        else if (Perto(item.X + item.Largura, xs) is var b && !double.IsNaN(b))
        {
            x = b - item.Largura;
        }
        else if (Perto(item.X + item.Largura / 2, xs) is var c && !double.IsNaN(c))
        {
            x = c - item.Largura / 2;
        }

        if (Perto(item.Y, ys) is var d && !double.IsNaN(d))
        {
            y = d;
        }
        else if (Perto(item.Y + item.Altura, ys) is var e && !double.IsNaN(e))
        {
            y = e - item.Altura;
        }

        // Nunca fora da pagina.
        x = Math.Clamp(x, -item.Largura + 10, larguraPagina - 10);
        y = Math.Clamp(y, -item.Altura + 10, alturaPagina - 10);
        return item with { X = x, Y = y };
    }

    /// <summary>Gira o lugar do item junto com a pagina (tamanho como aparecia antes do giro).</summary>
    internal static ItemSobre GirarItem(ItemSobre item, (double Largura, double Altura) antes, int graus)
    {
        int g = EditorPdfGiro.Normalizar(graus);
        (double X, double Y) P(double x, double y) => g switch
        {
            90 => (antes.Altura - y, x),
            180 => (antes.Largura - x, antes.Altura - y),
            270 => (y, antes.Largura - x),
            _ => (x, y),
        };
        var r = VisualizadorVm.Girar(new RetanguloPdf(item.X, item.Y, item.Largura, item.Altura), antes, g);
        // Texto, carimbo, marcas e imagem continuam em pe (so mudam de lugar); formas giram com a pagina.
        bool emPe = item is TextoSobre or CorretivoSobre or CarimboSobre or MarcaSobre or ImagemSobre;
        var novo = emPe
            ? item with { X = r.X + r.Largura / 2 - item.Largura / 2, Y = r.Y + r.Altura / 2 - item.Altura / 2 }
            : item with { X = r.X, Y = r.Y, Largura = r.Largura, Altura = r.Altura };
        return novo is FormaSobre f && f.Pontos.Count > 0 ? f with { Pontos = [.. f.Pontos.Select(p => P(p.X, p.Y))] } : novo;
    }

    // ---------------- Formularios ----------------

    /// <summary>Preenche um campo de formulario da pagina atual.</summary>
    public void PreencherCampo(string nome, string? valor = null, bool? marcado = null)
    {
        var p = Estado.Paginas.ElementAtOrDefault(Visualizador.PaginaAtual)?.Pagina;
        var campo = Estado.Campos.FirstOrDefault(c => c.Original.Nome == nome && p is not null && string.Equals(c.Arquivo, p.Arquivo, StringComparison.OrdinalIgnoreCase));
        if (campo is null)
        {
            return;
        }

        if (campo.Original.Tipo == TipoCampo.Opcao)
        {
            // Botao de opcao: escolher um lugar desmarca os outros do mesmo grupo.
            if (marcado != true || (valor ?? campo.Original.Opcoes.FirstOrDefault()) is not { Length: > 0 } escolha || campo.Valor == escolha)
            {
                return;
            }

            Registrar();
            _ultimoCampo = null;
            Estado = Estado with
            {
                Campos = [.. Estado.Campos.Select(c => c.Arquivo == campo.Arquivo && c.Original.Nome == nome
                    ? c with { Valor = escolha, Marcado = c.Original.Opcoes.FirstOrDefault() == escolha }
                    : c)],
            };
            OnPropertyChanged(nameof(PodeDesfazer));
            AtualizarTela();
            return;
        }

        var novo = campo with { Valor = valor ?? campo.Valor, Marcado = marcado ?? campo.Marcado };
        if (novo == campo)
        {
            return;
        }

        // Varias letras seguidas no mesmo campo: um passo so do Desfazer.
        if (_ultimoCampo != nome || valor is null)
        {
            Registrar();
        }

        _ultimoCampo = valor is null ? null : nome;
        Estado = Estado with { Campos = Estado.Campos.Replace(campo, novo) };
        OnPropertyChanged(nameof(PodeDesfazer));
        AtualizarTela();
    }

    private string? _ultimoCampo;

    /// <summary>Muda o lugar do campo (pontos na pagina como aparece na edicao).</summary>
    public void MoverCampo(string nome, double x, double y, double largura, double altura)
    {
        int indice = Visualizador.PaginaAtual;
        var p = Estado.Paginas.ElementAtOrDefault(indice)?.Pagina;
        var visual = Visualizador.Paginas.ElementAtOrDefault(indice);
        var campo = Estado.Campos.FirstOrDefault(c => c.Original.Nome == nome && p is not null && string.Equals(c.Arquivo, p.Arquivo, StringComparison.OrdinalIgnoreCase));
        if (campo is null || visual is null || p is null || campo.Original.Tipo == TipoCampo.Opcao)
        {
            return; // botao de opcao tem um lugar por opcao: fica onde esta
        }

        // Volta para a pagina sem o giro da edicao (o arquivo guarda o lugar assim).
        var giradaDeVolta = VisualizadorVm.Girar(new RetanguloPdf(x, y, largura, altura), (visual.Largura, visual.Altura), 360 - visual.Giro);
        Estado = Estado with { Campos = Estado.Campos.Replace(campo, campo with { Lugar = giradaDeVolta }) };
        if (_antesDoGesto is null)
        {
            Registrar();
        }

        AtualizarTela();
    }

    // ---------------- Carimbos ----------------

    public void RecarregarCarimbos()
    {
        MeusCarimbos.Clear();
        foreach (var c in _carimbos.Listar())
        {
            MeusCarimbos.Add(c);
        }
    }

    [RelayCommand]
    private void SalvarCarimbo()
    {
        Carimbo = _carimbos.Salvar(Carimbo);
        RecarregarCarimbos();
        Mensagem = $"Carimbo “{Carimbo.Apelido}” guardado neste computador.";
    }

    [RelayCommand]
    private void UsarCarimbo(CarimboIdentificacao modelo)
    {
        Carimbo = modelo;
        Ferramenta = FerramentaEditor.Carimbo;
    }

    [RelayCommand]
    private void ApagarCarimbo(CarimboIdentificacao modelo)
    {
        if (_dialogos.Confirmar("Apagar modelo de carimbo", $"Apagar o modelo “{modelo.Apelido}”? Os PDFs já salvos não mudam.", "Apagar"))
        {
            _carimbos.Apagar(modelo.Apelido);
            RecarregarCarimbos();
        }
    }

    [RelayCommand]
    private void EscolherImagem()
    {
        if (_dialogos.EscolherArquivos("Escolha a imagem", "Imagens|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif").FirstOrDefault() is { } img)
        {
            ImagemEscolhida = img;
            Ferramenta = FerramentaEditor.Imagem;
            Mensagem = "Clique na página onde a imagem vai ficar.";
        }
    }

    [RelayCommand]
    private void EscolherFerramenta(FerramentaEditor ferramenta)
    {
        if (ferramenta == FerramentaEditor.Imagem && ImagemEscolhida is null)
        {
            EscolherImagem();
            return;
        }

        Ferramenta = ferramenta;
    }

    // ---------------- Tela ----------------

    /// <summary>Refaz a lista do que aparece por cima da pagina atual (itens e campos), na escala da tela.</summary>
    public void AtualizarTela()
    {
        ItensDaPagina.Clear();
        CamposDaPagina.Clear();
        int indice = Visualizador.PaginaAtual;
        var pagina = Estado.Paginas.ElementAtOrDefault(indice);
        var visual = Visualizador.Paginas.ElementAtOrDefault(indice);
        if (pagina is null || visual is null)
        {
            return;
        }

        double k = Visualizador.Zoom * Visualizador.Densidade;
        foreach (var i in Estado.Itens.Where(i => i.PaginaId == pagina.Id || i.PaginaId == Guid.Empty))
        {
            ItensDaPagina.Add(new ItemNaTela(i.Id, i.Item, i.Item.X * k, i.Item.Y * k, i.Item.Largura * k, i.Item.Altura * k, i.Id == Selecionado, i.PaginaId == Guid.Empty));
        }

        if (pagina.Pagina.Arquivo is { } arquivo)
        {
            var semGiro = visual.Giro % 180 == 0 ? (visual.Largura, visual.Altura) : (visual.Altura, visual.Largura);
            foreach (var c in Estado.Campos.Where(c => string.Equals(c.Arquivo, arquivo, StringComparison.OrdinalIgnoreCase) && c.Original.Pagina == pagina.Pagina.Pagina))
            {
                var r = VisualizadorVm.Girar(c.Lugar, semGiro, visual.Giro);
                CamposDaPagina.Add(new CampoNaTela(c.Original.Nome, c.Original.Tipo, c.Valor, c.Marcado, c.Original.Opcoes, r.X * k, r.Y * k, r.Largura * k, r.Altura * k));
            }
        }
    }

    // ---------------- Salvar ----------------

    /// <summary>A edicao no formato da gravacao (indices de pagina e campos alterados).</summary>
    public EdicaoPdf ParaGravar(EstadoEditor? estado = null)
    {
        estado ??= Estado;
        var indices = estado.Paginas.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return new EdicaoPdf([.. estado.Paginas.Select(p => p.Pagina)])
        {
            Itens = [.. estado.Itens
                .Where(i => i.PaginaId == Guid.Empty || indices.ContainsKey(i.PaginaId))
                .Select(i => i.Item with { Pagina = i.PaginaId == Guid.Empty ? EditorPdf.TodasAsPaginas : indices[i.PaginaId] })],
            Campos = [.. estado.Campos.Where(c => c.Mudou).DistinctBy(c => (c.Arquivo, c.Original.Nome)).Select(c => new CampoAlterado(c.Arquivo, c.Original.Nome)
            {
                Valor = c.Valor != c.Original.Valor ? c.Valor : null,
                Marcado = c.Marcado != c.Original.Marcado ? c.Marcado : null,
                Lugar = c.Lugar != c.Original.Lugar ? c.Lugar : null,
            })],
        };
    }

    /// <summary>Grava a edicao num temporario e mostra a previa do arquivo novo (como vai ficar, ja fixo).</summary>
    [RelayCommand]
    private async Task VerPreviaAsync()
    {
        if (!TemArquivo)
        {
            return;
        }

        Directory.CreateDirectory(_pastaTemporaria);
        string temporario = Path.Combine(_pastaTemporaria, $"previa-{Guid.NewGuid():N}.pdf");
        var edicao = ParaGravar();
        Ocupado = true;
        try
        {
            await Task.Run(() => EditorPdf.Gravar(edicao, temporario));
            _temporarios.Add(temporario);
            _previa = temporario;
            await Previa.AbrirAsync([temporario]);
            MostrandoPrevia = true;
            Mensagem = "Assim fica o arquivo novo: tudo fixo na página, como impresso. Confira e salve.";
        }
        catch (Exception ex) when (ex is PdfInvalidoException or IOException or UnauthorizedAccessException or Spobras.Documentos.Imagens.FotoInvalidaException)
        {
            _dialogos.Avisar("Não foi possível montar a prévia", ex.Message);
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private void VoltarParaEdicao() => MostrandoPrevia = false;

    /// <summary>Salva a copia editada como "nome (editado).pdf" na pasta escolhida. Nunca sobrescreve.</summary>
    [RelayCommand]
    private async Task SalvarAsync()
    {
        if (Arquivo is null)
        {
            return;
        }

        if (_previa is null || !MostrandoPrevia)
        {
            await VerPreviaAsync(); // primeiro a pessoa confere como ficou; salvar de novo grava
            return;
        }

        string pasta = PastaDestino ?? Path.GetDirectoryName(Arquivo)!;
        string nome = NomeArquivo.Corrigir($"{Path.GetFileNameWithoutExtension(Arquivo)} (editado).pdf");
        string saida = Path.Combine(pasta, NomeArquivo.Livre(nome, n => File.Exists(Path.Combine(pasta, n))));
        try
        {
            Directory.CreateDirectory(pasta);
            File.Copy(_previa!, saida, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogos.Avisar("Não foi possível salvar", ex.Message);
            return;
        }

        _operacoes.RegistrarCriados($"Editou “{Path.GetFileName(Arquivo)}” e salvou “{Path.GetFileName(saida)}”", [saida]);
        Salvo = saida;
        Mensagem = $"Pronto! Salvo como “{Path.GetFileName(saida)}”. O original não foi alterado.";
        MostrandoPrevia = false;
    }

    [ObservableProperty]
    private string? _salvo;

    [RelayCommand]
    private async Task AbrirOutroAsync()
    {
        if (_dialogos.EscolherArquivos("Escolha o PDF para editar", "Arquivos PDF|*.pdf", PastaDestino).FirstOrDefault() is not { } arquivo)
        {
            return;
        }

        if (TemArquivo && !Fechar())
        {
            return;
        }

        await AbrirAsync(arquivo);
    }

    [RelayCommand]
    private void FecharArquivo() => Fechar();

    [RelayCommand]
    private void MostrarSalvo()
    {
        if (Salvo is not null)
        {
            _dialogos.MostrarNaPasta(Salvo);
        }
    }

    /// <summary>Empurra o item selecionado (setas do teclado).</summary>
    public void Empurrar(double dx, double dy)
    {
        if (ItemSelecionado is { } sel)
        {
            MoverItem(sel.Id, sel.Item.X + dx, sel.Item.Y + dy);
        }
    }

    /// <summary>Pasta onde salvar (a da tela PDF); nula = a do original.</summary>
    public string? PastaDestino { get; set; }

    private async Task GravarAsync(EstadoEditor estado, string saida, string descricao)
    {
        var edicao = ParaGravar(estado);
        Ocupado = true;
        try
        {
            await Task.Run(() => EditorPdf.Gravar(edicao, saida));
            _operacoes.RegistrarCriados($"{descricao} de “{Path.GetFileName(Arquivo)}”", [saida]);
            Salvo = saida;
            Mensagem = $"Pronto! Salvo como “{Path.GetFileName(saida)}”.";
        }
        catch (Exception ex) when (ex is PdfInvalidoException or IOException or UnauthorizedAccessException)
        {
            _dialogos.Avisar("Não foi possível salvar", ex.Message);
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Fecha o arquivo (pede confirmacao se houver mudanca nao salva) e limpa os temporarios do app.</summary>
    public bool Fechar(bool perguntar = true)
    {
        if (perguntar && _desfazer.Count > 0 && Salvo is null &&
            !_dialogos.Confirmar("Fechar sem salvar", "As mudanças desta edição ainda não foram salvas. Fechar mesmo assim? O original não muda.", "Fechar sem salvar"))
        {
            return false;
        }

        Arquivo = null;
        Estado = EstadoEditor.Vazio;
        _desfazer.Clear();
        _refazer.Clear();
        Selecionado = null;
        Salvo = null;
        MostrandoPrevia = false;
        _previa = null;
        Avisos.Clear();
        Mensagem = "";
        Visualizador.Fechar();
        Previa.Fechar();
        LimparTemporarios();
        _ = SincronizarAsync();
        return true;
    }

    private void LimparTemporarios()
    {
        // So arquivos que o proprio editor criou na pasta temporaria do app.
        foreach (string t in _temporarios.ToList())
        {
            try
            {
                File.Delete(t);
                _temporarios.Remove(t);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ainda aberto pela previa: fica para a proxima limpeza.
            }
        }
    }

    public void Dispose()
    {
        Visualizador.Dispose();
        Previa.Dispose();
        LimparTemporarios();
    }
}

internal static class IntervalosTexto
{
    /// <summary>Numeros como "1-3, 5".</summary>
    public static string ToIntervalos(this IEnumerable<int> numeros)
    {
        var lista = numeros.Order().ToList();
        var partes = new List<string>();
        for (int i = 0; i < lista.Count;)
        {
            int j = i;
            while (j + 1 < lista.Count && lista[j + 1] == lista[j] + 1)
            {
                j++;
            }

            partes.Add(i == j ? $"{lista[i]}" : $"{lista[i]}-{lista[j]}");
            i = j + 1;
        }

        return string.Join(", ", partes);
    }
}
