using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spobras.Core;
using Spobras.Core.Relatorio;
using Spobras.Documentos.Imagens;

namespace Spobras.App.ViewModels;

/// <summary>Tipo da foto de abertura da ficha: da a legenda automatica.</summary>
public enum TipoAbertura
{
    Placa,
    Fachada,
    Outra,
}

public sealed record ItemRascunho(string Id, string Nome, string Local, string Inicio, string Fim, string Descricao);

/// <summary>
/// Opcao da caixa "Item" de cada foto (Id vazio = sem item). A mesma instancia fica na lista enquanto o item existir
/// (so o nome muda): trocar a opcao escolhida faria a caixa da tela soltar a escolha.
/// </summary>
public sealed partial class OpcaoDeItem(string id, string nome) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    private string _nome = nome;
}

/// <summary>Botao do filtro: "Todas", cada item com a contagem e "Sem item".</summary>
public sealed record FiltroDeItem(string Chave, string Texto, int Quantas, bool Marcado)
{
    public string Rotulo => $"{Texto} ({Quantas})";
}

/// <summary>Um grupo da ordenacao "por legenda ou item" (o de cima vem primeiro).</summary>
public sealed record GrupoParaOrdenar(string Chave, string Nome, string Tipo, int Quantas);

/// <summary>Um item da vistoria (servico observado). Local, datas e descricao sao opcionais.</summary>
public sealed partial class ItemVm(string id) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    private string _nome = "";

    [ObservableProperty]
    private string _local = "";

    [ObservableProperty]
    private string _inicio = "";

    [ObservableProperty]
    private string _fim = "";

    [ObservableProperty]
    private string _descricao = "";

    [ObservableProperty]
    private int _quantas;

    public string Detalhe => (Local.Trim().Length > 0 ? Local.Trim() + " · " : "") + Formato.Plural(Quantas, "foto", "fotos");

    partial void OnLocalChanged(string value) => OnPropertyChanged(nameof(Detalhe));

    partial void OnQuantasChanged(int value) => OnPropertyChanged(nameof(Detalhe));

    public ItemRascunho ParaRascunho() => new(Id, Nome, Local, Inicio, Fim, Descricao);
}

/// <summary>
/// Modelo "Ficha de Obra", foto de abertura, itens da vistoria, ordenacoes e campos apagados de proposito.
/// Tudo fica no mesmo rascunho: trocar de modelo so muda o que aparece na tela e no papel.
/// </summary>
public sealed partial class RelatorioVm
{
    public const string ChaveTodas = "todas", ChaveSemItem = "sem";

    // ---- Modelo ----

    [ObservableProperty]
    private TipoRelatorio _tipo = TipoRelatorio.Fotografico;

    public bool ComFicha => Tipo == TipoRelatorio.Ficha;
    public bool ModeloSimples => !ComFicha;
    public bool Simplificado => Tipo == TipoRelatorio.Simplificado;
    public bool Fotografico => Tipo == TipoRelatorio.Fotografico;

    /// <summary>"Legenda e descricao do servico" nao existe no Simplificado.</summary>
    public bool MostrarModo => !Simplificado;

    /// <summary>Limite da descricao do modelo (450 no Fotografico, 700 no Simplificado; a ficha nao tem).</summary>
    public int? LimiteDoTexto => OpcoesRelatorio.MaximoDoTexto(Tipo);
    public int CaracteresDoTexto => TextoRico.Caracteres(Observacoes);
    public string TituloDaEtapaDados => ComFicha ? "Ficha" : "Dados";
    public string SubtituloDaEtapaDados => ComFicha ? "dados, foto de abertura e observações" : "cabeçalho";
    public string TituloDoTexto => ComFicha ? "Observações da vistoria" : "Descrição geral";

    /// <summary>O texto unico (Descricao geral no simples, Observacoes na ficha), com formatacao basica.</summary>
    [ObservableProperty]
    private string _observacoes = "";

    /// <summary>A descricao geral do modelo simples: o mesmo texto das observacoes, sem formatacao.</summary>
    public string Descricao
    {
        get => TextoRico.Plano(Observacoes);
        set => Observacoes = TextoRico.DeTextoSimples(value);
    }

    public string ContadorDoTexto => LimiteDoTexto is not { } limite
        ? "Sem limite de tamanho: se passar da primeira página, continua na seguinte."
        : Simplificado
            ? $"{CaracteresDoTexto} de {limite} caracteres. Sai só na primeira página, com os tópicos e o negrito."
            : $"{CaracteresDoTexto} de {limite} caracteres. Sai em todas as páginas, com os tópicos e o negrito.";

    public bool TextoPassouDoLimite => LimiteDoTexto is { } limite && CaracteresDoTexto > limite;

    [RelayCommand]
    private void EscolherModelo(string modelo)
    {
        var novo = modelo switch { "ficha" => TipoRelatorio.Ficha, "simplificado" => TipoRelatorio.Simplificado, _ => TipoRelatorio.Fotografico };
        if (novo == Tipo)
        {
            return;
        }

        Tipo = novo;
    }

    // ---- Campos extras da ficha (vem da Base; entram so se marcados) ----

    [ObservableProperty]
    private string _modalidade = "";

    [ObservableProperty]
    private string _terminoPrevisto = "";

    [ObservableProperty]
    private string _situacao = "";

    [ObservableProperty]
    private bool _incluirModalidade;

    [ObservableProperty]
    private bool _incluirTermino;

    [ObservableProperty]
    private bool _incluirSituacao;

    // ---- Foto de abertura ----

    [ObservableProperty]
    private string _abertura = "";

    [ObservableProperty]
    private bool _incluirAbertura;

    [ObservableProperty]
    private TipoAbertura _tipoAbertura = TipoAbertura.Placa;

    [ObservableProperty]
    private string _legendaAbertura = "Placa da obra";

    [ObservableProperty]
    private string? _miniaturaAbertura;

    private (int Largura, int Altura) _tamanhoAbertura = (4, 3);

    public bool TemAbertura => Abertura.Length > 0;
    public bool MostrarAbertura => IncluirAbertura && TemAbertura;
    public bool AberturaFaltando => IncluirAbertura && TemAbertura && !File.Exists(Abertura);
    public bool AberturaPlaca => TipoAbertura == TipoAbertura.Placa;
    public bool AberturaFachada => TipoAbertura == TipoAbertura.Fachada;
    public bool AberturaOutra => TipoAbertura == TipoAbertura.Outra;

    public static string LegendaDoTipo(TipoAbertura tipo) => tipo switch
    {
        TipoAbertura.Placa => "Placa da obra",
        TipoAbertura.Fachada => "Fachada da escola",
        _ => "",
    };

    [RelayCommand]
    private void EscolherAbertura()
    {
        string? caminho = _dialogos.EscolherArquivos("Foto de abertura (placa ou fachada)", "Fotos|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif", _preferencias.Atual.PastaTrabalho).FirstOrDefault();
        if (caminho is not null)
        {
            DefinirAbertura(caminho);
        }
    }

    /// <summary>Usa a foto como abertura (o arquivo nao e copiado nem alterado).</summary>
    public void DefinirAbertura(string caminho)
    {
        try
        {
            var info = Documentos.Imagens.Fotos.Ler(caminho);
            _tamanhoAbertura = (info.Largura, info.Altura);
            Abertura = caminho;
            IncluirAbertura = true;
            if (LegendaAbertura.Trim().Length == 0)
            {
                LegendaAbertura = LegendaDoTipo(TipoAbertura);
            }

            GerarMiniaturaDaAbertura();
        }
        catch (FotoInvalidaException ex)
        {
            _dialogos.Avisar("Foto de abertura", ex.Message);
        }
    }

    /// <summary>Borracha da foto de abertura: tira a foto e a legenda da ficha e desliga o interruptor. O arquivo fica onde esta.</summary>
    [RelayCommand]
    private void TirarAbertura()
    {
        IncluirAbertura = false;
        LegendaAbertura = "";
        Orientar("A foto de abertura saiu da ficha. O arquivo continua na pasta.");
    }

    [RelayCommand]
    private void EscolherTipoAbertura(string tipo)
    {
        TipoAbertura = tipo switch { "fachada" => TipoAbertura.Fachada, "outra" => TipoAbertura.Outra, _ => TipoAbertura.Placa };
    }

    private void LerTamanhoDaAbertura()
    {
        try
        {
            var info = Documentos.Imagens.Fotos.Ler(Abertura);
            _tamanhoAbertura = (info.Largura, info.Altura);
        }
        catch (FotoInvalidaException)
        {
            _tamanhoAbertura = (4, 3);
        }
    }

    private void GerarMiniaturaDaAbertura()
    {
        string caminho = Abertura;
        MiniaturaAbertura = null;
        if (caminho.Length == 0 || !File.Exists(caminho))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                string pasta = Path.Combine(Path.GetTempPath(), "spobras-miniaturas");
                Directory.CreateDirectory(pasta);
                string destino = Path.Combine(pasta, "abertura-" + Math.Abs(StringComparer.Ordinal.GetHashCode(caminho)).ToString(CultureInfo.InvariantCulture) + ".jpg");
                File.WriteAllBytes(destino, Documentos.Imagens.Fotos.Preparar(caminho, 480, 80));
                _interface.Executar(() =>
                {
                    if (Abertura == caminho)
                    {
                        MiniaturaAbertura = destino;
                        MontarPaginas();
                    }
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FotoInvalidaException)
            {
                // sem miniatura: a previa mostra o quadro vazio, o arquivo gerado usa a foto mesmo assim
            }
        });
    }

    private FotoRelatorio? FotoDeAbertura() =>
        ComFicha && MostrarAbertura ? new FotoRelatorio(Abertura, _tamanhoAbertura.Largura, _tamanhoAbertura.Altura) : null;

    // ---- Itens da vistoria ----

    public ObservableCollection<ItemVm> Itens { get; } = [];
    public ObservableCollection<OpcaoDeItem> OpcoesDeItem { get; } = [new("", "Sem item")];
    public ObservableCollection<FiltroDeItem> Filtros { get; } = [];

    [ObservableProperty]
    private string _filtro = ChaveTodas;

    /// <summary>Item aberto no editor (novo ou existente).</summary>
    [ObservableProperty]
    private ItemVm? _itemEmEdicao;

    /// <summary>O item do editor ainda nao foi salvo: Cancelar descarta.</summary>
    [ObservableProperty]
    private bool _itemNovo;

    [ObservableProperty]
    private string _nomeParaNovoItem = "";

    [ObservableProperty]
    private bool _itemNaFoto = true;

    [ObservableProperty]
    private bool _faixaDeItem;

    public bool TemItens => Itens.Count > 0;

    /// <summary>Os itens da vistoria como topicos ("Nome · Local"), para o botao "+ Itens" do editor. Sem titulo automatico.</summary>
    public IReadOnlyList<BlocoRico> ItensComoTopicos() =>
        [.. ItensDoRelatorio().Where(i => i.Nome.Trim().Length > 0)
            .Select(i => new BlocoRico(TipoDeBloco.Topico, 0, [new TrechoRico(i.Local.Trim().Length > 0 ? $"{i.Nome.Trim()} · {i.Local.Trim()}" : i.Nome.Trim())]))];
    public bool EditandoItem => ItemEmEdicao is not null;
    public bool EditandoItemExistente => ItemEmEdicao is not null && !ItemNovo;
    public int FotosSemItem => Fotos.Count(f => f.ItemId.Length == 0);

    private ItemVm? ItemPorId(string id) => id.Length == 0 ? null : Itens.FirstOrDefault(i => i.Id == id);

    private static string NovoId() => Guid.NewGuid().ToString("N")[..12];

    [RelayCommand]
    private void Filtrar(string chave)
    {
        Filtro = chave;
        if (ItemPorId(chave) is { } item && !ItemNovo)
        {
            ItemEmEdicao = item;
        }
    }

    [RelayCommand]
    private void NovoItem()
    {
        ItemEmEdicao = new ItemVm(NovoId());
        ItemNovo = true;
    }

    [RelayCommand]
    private void SalvarItem()
    {
        if (ItemEmEdicao is not { } item)
        {
            return;
        }

        if (item.Nome.Trim().Length == 0)
        {
            Resultado = "Dê um nome ao item para salvar.";
            ResultadoComFalha = true;
            return;
        }

        if (ItemNovo)
        {
            Itens.Add(item);
            ItemNovo = false;
            Filtro = item.Id;
            Resultado = $"Item “{item.Nome.Trim()}” salvo. Marque fotos e use “Vincular a item”.";
            ResultadoComFalha = false;
        }

        AtualizarItens();
        Replanejar();
    }

    /// <summary>Cancelar o item novo: o rascunho dele nao entra na lista.</summary>
    [RelayCommand]
    private void CancelarItem()
    {
        if (ItemNovo)
        {
            ItemEmEdicao = null;
            ItemNovo = false;
        }
        else
        {
            ItemEmEdicao = null;
        }
    }

    /// <summary>Apaga o item: as fotos dele vao para "Sem item", com as legendas. O Desfazer devolve o item e os vinculos.</summary>
    [RelayCommand]
    private void ApagarItem(ItemVm? item)
    {
        item ??= ItemEmEdicao;
        if (item is null || ItemNovo)
        {
            return;
        }

        int posicao = Itens.IndexOf(item);
        var fotos = Fotos.Where(f => f.ItemId == item.Id).ToList();
        foreach (var f in fotos)
        {
            f.Carregar(() => f.ItemId = "");
        }

        Itens.Remove(item);
        ItemEmEdicao = null;
        Filtro = fotos.Count > 0 ? ChaveSemItem : ChaveTodas;
        PrepararDesfazer($"Item “{item.Nome.Trim()}” apagado; {Formato.Plural(fotos.Count, "foto foi", "fotos foram")} para “Sem item”", () =>
        {
            Itens.Insert(Math.Min(posicao, Itens.Count), item);
            foreach (var f in fotos)
            {
                f.Carregar(() => f.ItemId = item.Id);
            }

            Filtro = item.Id;
        });
        AtualizarItens();
        Replanejar();
    }

    /// <summary>Vincula as fotos marcadas ao item (ou tira do item, com nulo), com Desfazer.</summary>
    [RelayCommand]
    private void VincularMarcadas(ItemVm? item)
    {
        var marcadas = Fotos.Where(f => f.Selecionada).ToList();
        if (marcadas.Count == 0)
        {
            Resultado = "Marque as fotos que vão para o item.";
            ResultadoComFalha = true;
            return;
        }

        var antes = marcadas.Select(f => (f, f.ItemId)).ToList();
        foreach (var f in marcadas)
        {
            f.Carregar(() => f.ItemId = item?.Id ?? "");
            f.Selecionada = false;
        }

        PrepararDesfazer(item is null
            ? $"{Formato.Plural(marcadas.Count, "foto saiu", "fotos saíram")} do item"
            : $"{Formato.Plural(marcadas.Count, "foto", "fotos")} em “{item.Nome.Trim()}”", () =>
        {
            foreach (var (f, id) in antes)
            {
                f.Carregar(() => f.ItemId = id);
            }
        });
        AtualizarItens();
        Replanejar();
    }

    [RelayCommand]
    private void TirarMarcadasDoItem() => VincularMarcadas(null);

    /// <summary>Cria o item ali mesmo, com o nome digitado, e vincula as marcadas a ele.</summary>
    [RelayCommand]
    private void CriarItemComMarcadas()
    {
        string nome = NomeParaNovoItem.Trim();
        if (nome.Length == 0)
        {
            Resultado = "Escreva o nome do item novo.";
            ResultadoComFalha = true;
            return;
        }

        if (!TemMarcadas)
        {
            Resultado = "Marque as fotos que vão para o item.";
            ResultadoComFalha = true;
            return;
        }

        var item = new ItemVm(NovoId()) { Nome = nome };
        Itens.Add(item);
        NomeParaNovoItem = "";
        VincularMarcadas(item);
    }

    /// <summary>Recalcula contagens, filtros, opcoes das caixas e quais fotos aparecem.</summary>
    private void AtualizarItens()
    {
        foreach (var item in Itens)
        {
            item.Quantas = Fotos.Count(f => f.ItemId == item.Id);
        }

        // Foto ligada a um item que nao existe mais (rascunho estranho) fica sem item.
        foreach (var f in Fotos.Where(f => f.ItemId.Length > 0 && ItemPorId(f.ItemId) is null))
        {
            f.Carregar(() => f.ItemId = "");
        }

        if (Filtro != ChaveTodas && Filtro != ChaveSemItem && ItemPorId(Filtro) is null)
        {
            Filtro = ChaveTodas;
        }

        // As opcoes sao atualizadas no lugar: a opcao de um item que continua existindo nunca e trocada.
        for (int k = OpcoesDeItem.Count - 1; k >= 1; k--)
        {
            if (ItemPorId(OpcoesDeItem[k].Id) is null)
            {
                OpcoesDeItem.RemoveAt(k);
            }
        }

        for (int k = 0; k < Itens.Count; k++)
        {
            var item = Itens[k];
            string nome = item.Nome.Trim().Length > 0 ? item.Nome.Trim() : "(sem nome)";
            int atual = -1;
            for (int j = 1; j < OpcoesDeItem.Count; j++)
            {
                if (OpcoesDeItem[j].Id == item.Id)
                {
                    atual = j;
                    break;
                }
            }

            if (atual < 0)
            {
                OpcoesDeItem.Insert(k + 1, new OpcaoDeItem(item.Id, nome));
            }
            else
            {
                if (atual != k + 1)
                {
                    OpcoesDeItem.Move(atual, k + 1);
                }

                OpcoesDeItem[k + 1].Nome = nome;
            }
        }

        Filtros.Clear();
        Filtros.Add(new FiltroDeItem(ChaveTodas, "Todas", Fotos.Count, Filtro == ChaveTodas));
        foreach (var item in Itens)
        {
            Filtros.Add(new FiltroDeItem(item.Id, item.Nome.Trim(), item.Quantas, Filtro == item.Id));
        }

        Filtros.Add(new FiltroDeItem(ChaveSemItem, "Sem item", FotosSemItem, Filtro == ChaveSemItem));
        foreach (var f in Fotos)
        {
            f.Visivel = Filtro == ChaveTodas || (Filtro == ChaveSemItem ? f.ItemId.Length == 0 : f.ItemId == Filtro);
            f.NomeDoItem = ItemPorId(f.ItemId)?.Nome.Trim() ?? "";
        }

        OnPropertyChanged(nameof(TemItens));
        OnPropertyChanged(nameof(FotosSemItem));
    }

    private List<ItemRelatorio> ItensDoRelatorio() =>
        [.. Itens.Where(i => i.Nome.Trim().Length > 0).Select(ItemDoRelatorio)];

    private static ItemRelatorio ItemDoRelatorio(ItemVm i) => new(i.Nome.Trim())
    {
        Local = i.Local.Trim(), Inicio = LerData(i.Inicio).Data, Fim = LerData(i.Fim).Data, Descricao = i.Descricao.Trim(),
    };

    private Dictionary<string, ItemRelatorio> ItensPorId() =>
        Itens.Where(i => i.Nome.Trim().Length > 0).ToDictionary(i => i.Id, ItemDoRelatorio);

    // ---- Desfazer de itens e ordenacoes (o mesmo Desfazer da tela) ----

    private Action? _desfazerExtra;

    private void PrepararDesfazer(string texto, Action desfazer)
    {
        _removidas = [];
        _ordemAnterior = null;
        _desfazerExtra = desfazer;
        TextoDesfazer = texto;
        int rodada = ++_rodadaDoDesfazer;
        _ = EsquecerDepois(rodada);
    }

    // ---- Ordenar ----

    public ObservableCollection<GrupoParaOrdenar> GruposParaOrdenar { get; } = [];

    [ObservableProperty]
    private bool _ordenandoPorGrupos;

    [ObservableProperty]
    private string _ultimaOrdenacao = "";

    private string ChaveDoGrupo(FotoVm f) => OrdemDasFotos.ChaveDoGrupo(f.ItemId, f.Legenda);

    private void Ordenar(List<FotoVm> nova, string nome)
    {
        var antes = Fotos.ToList();
        if (OrdemDasFotos.Mudancas(antes, nova) == 0)
        {
            Resultado = "As fotos já estavam nessa ordem.";
            ResultadoComFalha = false;
            UltimaOrdenacao = nome;
            return;
        }

        UltimaOrdenacao = nome;
        ReordenarComDesfazer(antes, nova, "Fotos ordenadas: " + nome);
    }

    [RelayCommand]
    private void OrdenarEmPePrimeiro() => Ordenar(OrdemDasFotos.EmPePrimeiro(Fotos.ToList(), f => (f.Largura, f.Altura)), "em pé primeiro");

    /// <summary>Abre a lista dos grupos (item ou, sem item, a legenda) para escolher qual vem primeiro.</summary>
    [RelayCommand]
    private void AbrirOrdemPorGrupos()
    {
        GruposParaOrdenar.Clear();
        foreach (string chave in OrdemDasFotos.Grupos(Fotos.ToList(), ChaveDoGrupo))
        {
            var exemplo = Fotos.First(f => ChaveDoGrupo(f) == chave);
            bool porItem = exemplo.ItemId.Length > 0;
            string nome = porItem ? ItemPorId(exemplo.ItemId)?.Nome.Trim() ?? "" : exemplo.Legenda.Trim();
            GruposParaOrdenar.Add(new GrupoParaOrdenar(chave, nome.Length > 0 ? nome : "(sem legenda)", porItem ? "item" : "legenda", Fotos.Count(f => ChaveDoGrupo(f) == chave)));
        }

        OrdenandoPorGrupos = GruposParaOrdenar.Count > 0;
    }

    [RelayCommand]
    private void SubirGrupo(GrupoParaOrdenar grupo)
    {
        int i = GruposParaOrdenar.IndexOf(grupo);
        if (i > 0)
        {
            GruposParaOrdenar.Move(i, i - 1);
        }
    }

    [RelayCommand]
    private void DescerGrupo(GrupoParaOrdenar grupo)
    {
        int i = GruposParaOrdenar.IndexOf(grupo);
        if (i >= 0 && i < GruposParaOrdenar.Count - 1)
        {
            GruposParaOrdenar.Move(i, i + 1);
        }
    }

    [RelayCommand]
    private void AplicarOrdemPorGrupos()
    {
        var ordem = GruposParaOrdenar.Select(g => g.Chave).ToList();
        OrdenandoPorGrupos = false;
        Ordenar(OrdemDasFotos.PorGrupos(Fotos.ToList(), ChaveDoGrupo, ordem), "por legenda ou item");
    }

    [RelayCommand]
    private void CancelarOrdemPorGrupos() => OrdenandoPorGrupos = false;

    // ---- Campos apagados de proposito (continuam apagados ao atualizar da Base) ----

    private readonly HashSet<string> _apagados = new(StringComparer.Ordinal);
    private Spobras.Core.Base.ObraLida? _obraDaBase;

    [ObservableProperty]
    private string _apagadosMantidos = "";

    public bool TemApagadosMantidos => ApagadosMantidos.Length > 0;

    /// <summary>Os campos que vem da Base e o valor atual de cada um.</summary>
    private IEnumerable<(string Nome, string Valor)> CamposDaBase() =>
    [
        ("Unidade", Unidade), ("Contratada", Contratada), ("Contrato", Contrato), ("Lote", Lote), ("Portaria", Portaria),
        ("Data da OS", DataOsTexto), ("Objeto", Objeto), ("Processo SEI", ProcessoSei),
        ("Modalidade", Modalidade), ("Término previsto", TerminoPrevisto), ("Situação", Situacao),
    ];

    /// <summary>Campo esvaziado pelo usuario (borracha ou apagando o texto) fica marcado; escrito de novo, desmarca.</summary>
    private void LembrarApagados(IReadOnlyDictionary<string, string> antes)
    {
        foreach (var (nome, valor) in CamposDaBase())
        {
            if (valor.Trim().Length > 0)
            {
                _apagados.Remove(nome);
            }
            else if (antes.TryGetValue(nome, out string? velho) && velho.Trim().Length > 0)
            {
                _apagados.Add(nome);
            }
        }
    }

    private Dictionary<string, string> FotoDosCampos() => CamposDaBase().ToDictionary(c => c.Nome, c => c.Valor, StringComparer.Ordinal);

    private Dictionary<string, string> _camposAntes = new(StringComparer.Ordinal);

    /// <summary>Volta os campos que o usuario tinha apagado de proposito, com os valores da Base.</summary>
    [RelayCommand]
    private void TrazerApagados()
    {
        if (_obraDaBase is not { } obra)
        {
            return;
        }

        var quais = _apagados.ToList();
        _apagados.Clear();
        _restaurando = true;
        var mudou = AplicarDaBase(obra);
        _restaurando = false;
        ApagadosMantidos = "";
        Orientar(mudou.Count == 0 ? "A Base de dados não tem valor para esses campos." : $"Voltaram da Base de dados: {string.Join(", ", mudou)}.");
        _camposAntes = FotoDosCampos();
        Replanejar();
        _ = quais;
    }

    partial void OnApagadosMantidosChanged(string value) => OnPropertyChanged(nameof(TemApagadosMantidos));

    partial void OnTipoChanged(TipoRelatorio value)
    {
        if (!_restaurando)
        {
            Orientar(value switch
            {
                TipoRelatorio.Ficha => "Modelo “Ficha de Obra”: a descrição geral virou as observações da vistoria e apareceram os campos da ficha e a foto de abertura. Nada foi perdido.",
                TipoRelatorio.Simplificado => "Modelo “Relatório Simplificado”: cabeçalho e descrição só na primeira página; nas outras, fotos maiores. Os campos da ficha ficam guardados no rascunho.",
                _ => "Modelo “Relatório Fotográfico”: cabeçalho e descrição (até 450 caracteres) em todas as páginas. Os campos da ficha ficam guardados no rascunho.",
            });
        }

        OnPropertyChanged(nameof(ComFicha));
        OnPropertyChanged(nameof(ModeloSimples));
        OnPropertyChanged(nameof(Simplificado));
        OnPropertyChanged(nameof(Fotografico));
        OnPropertyChanged(nameof(MostrarModo));
        OnPropertyChanged(nameof(ModoDescricao));
        OnPropertyChanged(nameof(ModoSoLegenda));
        OnPropertyChanged(nameof(DescricoesGuardadas));
        OnPropertyChanged(nameof(AvisoDescricoesGuardadas));
        OnPropertyChanged(nameof(LimiteDoTexto));
        OnPropertyChanged(nameof(OpcoesDeCapacidade));
        OnPropertyChanged(nameof(OpcoesNaPrimeira));
        OnPropertyChanged(nameof(TextoDoModoNaConferencia));
        OnPropertyChanged(nameof(TituloDaEtapaDados));
        OnPropertyChanged(nameof(SubtituloDaEtapaDados));
        OnPropertyChanged(nameof(TituloDoTexto));
        OnPropertyChanged(nameof(ContadorDoTexto));
        OnPropertyChanged(nameof(TextoPassouDoLimite));
        OnPropertyChanged(nameof(MostrarAbertura));
    }

    partial void OnObservacoesChanged(string value)
    {
        OnPropertyChanged(nameof(Descricao));
        OnPropertyChanged(nameof(CaracteresDoTexto));
        OnPropertyChanged(nameof(ContadorDoTexto));
        OnPropertyChanged(nameof(TextoPassouDoLimite));
    }

    partial void OnAberturaChanged(string value)
    {
        OnPropertyChanged(nameof(TemAbertura));
        OnPropertyChanged(nameof(MostrarAbertura));
        OnPropertyChanged(nameof(AberturaFaltando));
    }

    partial void OnIncluirAberturaChanged(bool value)
    {
        if (value && LegendaAbertura.Trim().Length == 0)
        {
            LegendaAbertura = LegendaDoTipo(TipoAbertura);
        }

        OnPropertyChanged(nameof(MostrarAbertura));
        OnPropertyChanged(nameof(AberturaFaltando));
    }

    partial void OnTipoAberturaChanged(TipoAbertura value)
    {
        if (!_restaurando)
        {
            LegendaAbertura = LegendaDoTipo(value);
        }

        OnPropertyChanged(nameof(AberturaPlaca));
        OnPropertyChanged(nameof(AberturaFachada));
        OnPropertyChanged(nameof(AberturaOutra));
    }

    partial void OnFiltroChanged(string value) => AtualizarItens();

    partial void OnItemEmEdicaoChanged(ItemVm? oldValue, ItemVm? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= ItemMudou;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += ItemMudou;
        }

        OnPropertyChanged(nameof(EditandoItem));
        OnPropertyChanged(nameof(EditandoItemExistente));
    }

    partial void OnItemNovoChanged(bool value) => OnPropertyChanged(nameof(EditandoItemExistente));

    private void ItemMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Item ja salvo: o que muda nele vai para o papel na hora. O item novo so entra ao salvar.
        if (!ItemNovo && e.PropertyName is nameof(ItemVm.Nome) or nameof(ItemVm.Local) or nameof(ItemVm.Inicio) or nameof(ItemVm.Fim) or nameof(ItemVm.Descricao))
        {
            AtualizarItens();
            Replanejar();
        }
    }
}
