namespace Spobras.Core.Relatorio;

/// <summary>Dados do cabecalho. Todos opcionais: campo vazio nao aparece no documento.</summary>
public sealed record DadosRelatorio
{
    public string Unidade { get; init; } = "";
    public string Contratada { get; init; } = "";
    public string Contrato { get; init; } = "";
    public string Lote { get; init; } = "";
    public string Portaria { get; init; } = "";
    public string ProcessoSei { get; init; } = "";
    public string Objeto { get; init; } = "";
    /// <summary>Fiscal da obra (o nome antigo da propriedade fica para os rascunhos ja gravados).</summary>
    public string Responsavel { get; init; } = "";

    /// <summary>Descricao geral do relatorio, opcional, no fim do cabecalho.</summary>
    public string Descricao { get; init; } = "";
    public DateOnly? Data { get; init; }

    /// <summary>Data da Ordem de Servico (inicio da obra), quando conhecida.</summary>
    public DateOnly? DataOs { get; init; }

    /// <summary>
    /// Observacoes da vistoria com formatacao basica (ver <see cref="TextoRico"/>). E o mesmo texto da descricao
    /// geral: a ficha usa este, formatado; o modelo simples usa <see cref="Descricao"/> (o mesmo texto, sem formatacao).
    /// </summary>
    public string Observacoes { get; init; } = "";

    /// <summary>Campos extras da ficha, vindos da Base (vazio = nao aparece).</summary>
    public string Modalidade { get; init; } = "";
    public string TerminoPrevisto { get; init; } = "";
    public string Situacao { get; init; } = "";

    /// <summary>Foto de abertura da ficha (placa ou fachada); nula = a ficha sai sem foto.</summary>
    public FotoRelatorio? Abertura { get; init; }
    public string LegendaDaAbertura { get; init; } = "";

    /// <summary>Itens da vistoria, na ordem do usuario (tabela "Itens" da ficha).</summary>
    public IReadOnlyList<ItemRelatorio> Itens { get; init; } = [];
}

/// <summary>Modelo do relatorio: o de sempre ou com a ficha da obra na primeira pagina.</summary>
public enum TipoRelatorio
{
    /// <summary>Cabecalho completo em todas as paginas (o modelo de sempre).</summary>
    Fotografico,

    /// <summary>Ficha da obra e da vistoria na primeira pagina; nas paginas de fotos, so uma linha de cabecalho.</summary>
    Ficha,
}

/// <summary>Um item da vistoria (servico observado). Local, datas e descricao sao opcionais.</summary>
public sealed record ItemRelatorio(string Nome)
{
    public string Local { get; init; } = "";
    public DateOnly? Inicio { get; init; }
    public DateOnly? Fim { get; init; }
    public string Descricao { get; init; } = "";

    /// <summary>A linha que vai embaixo da foto: "Nome · Local" (sem local, so o nome).</summary>
    public string LinhaDaFoto => TextoMedido.Limpar(Local).Trim() is { Length: > 0 } local ? $"{TextoMedido.Limpar(Nome).Trim()} · {local}" : TextoMedido.Limpar(Nome).Trim();
}

public enum ModoLegenda
{
    /// <summary>"Foto 01 — legenda".</summary>
    LegendaCurta,

    /// <summary>"Foto 01 — legenda" e, abaixo, a descricao do servico.</summary>
    DescricaoServico,
}

public sealed record OpcoesRelatorio
{
    /// <summary>Capacidade desejada por pagina: 1, 2, 4, 6 ou 8 (com descricao do servico, no maximo 4).</summary>
    public int FotosPorPagina { get; init; } = 6;
    public ModoLegenda Modo { get; init; } = ModoLegenda.LegendaCurta;
    public TipoRelatorio Tipo { get; init; } = TipoRelatorio.Fotografico;

    /// <summary>Nome do item (e local) em linha propria embaixo da legenda.</summary>
    public bool ItemNaFoto { get; init; } = true;

    /// <summary>So na ficha: fotos seguidas do mesmo item abrem com uma faixa (nome, local e descricao do item).</summary>
    public bool FaixaDeItem { get; init; }
    public bool Assinaturas { get; init; }
    public string AssinaturaFiscal { get; init; } = "";
    public string AssinaturaContratada { get; init; } = "";

    /// <summary>Maior lado, em pixels, da copia da foto que vai para o documento.</summary>
    public int LadoMaximoFoto { get; init; } = 1600;

    /// <summary>Qualidade JPEG da copia (1 a 100).</summary>
    public int QualidadeFoto { get; init; } = 82;

    public static readonly IReadOnlyList<int> Capacidades = [1, 2, 4, 6, 8];

    /// <summary>Com legenda e descricao do servico, o texto ocupa mais espaco: cabem no maximo 4 fotos por pagina.</summary>
    public const int MaximoComDescricao = 4;

    /// <summary>Limites de caracteres: com eles o texto sempre cabe no espaco reservado embaixo da foto.</summary>
    public const int MaximoDaLegenda = 100, MaximoDaDescricao = 300, MaximoDaDescricaoGeral = 300;

    /// <summary>Capacidades que cabem no modo escolhido.</summary>
    public static IReadOnlyList<int> CapacidadesDoModo(ModoLegenda modo) =>
        modo == ModoLegenda.DescricaoServico ? [.. Capacidades.Where(c => c <= MaximoComDescricao)] : Capacidades;

    /// <summary>A capacidade que vale de fato: com descricao, 6 ou 8 viram 4.</summary>
    public int Capacidade => Modo == ModoLegenda.DescricaoServico ? Math.Min(FotosPorPagina, MaximoComDescricao) : FotosPorPagina;
}

/// <summary>Uma foto do relatorio. Largura e altura ja com a orientacao EXIF e a rotacao manual aplicadas.</summary>
public sealed record FotoRelatorio(string Caminho, int Largura, int Altura)
{
    public string Legenda { get; init; } = "";
    public string Descricao { get; init; } = "";

    /// <summary>Rotacao manual em graus (0, 90, 180, 270), alem da orientacao EXIF.</summary>
    public int Rotacao { get; init; }

    /// <summary>Item da vistoria a que a foto pertence (nulo = sem item).</summary>
    public ItemRelatorio? Item { get; init; }
}

/// <summary>Retangulo em pontos na folha A4 (origem no canto de cima a esquerda da folha).</summary>
public readonly record struct Area(double X, double Y, double Largura, double Altura)
{
    public double Direita => X + Largura;
    public double Base => Y + Altura;
}

/// <summary>
/// Uma foto posicionada: o espaco todo (quadro e textos), o quadro cinza claro, a foto encaixada nele sem cortar
/// nem distorcer, e as linhas ja quebradas da legenda e da descricao (o PDF e a previa desenham exatamente estas).
/// </summary>
public sealed record FotoNaPagina(
    FotoRelatorio Foto,
    int Numero,
    Area Espaco,
    Area Quadro,
    Area Imagem,
    Area Legenda,
    IReadOnlyList<string> LinhasDaLegenda,
    Area Descricao,
    IReadOnlyList<string> LinhasDaDescricao,
    int Coluna,
    int Colunas,
    int Faixa,
    Area AreaDoItem = default,
    IReadOnlyList<string>? LinhasDoItem = null)
{
    /// <summary>Linha do item (nome e local) embaixo da legenda; vazia quando nao sai.</summary>
    public IReadOnlyList<string> LinhasDoItemOuVazio => LinhasDoItem ?? [];

    /// <summary>A linha do item como sai no papel.</summary>
    public string TextoDoItem => LinhasDoItemOuVazio.Count == 0 ? "" : string.Join(" ", LinhasDoItemOuVazio);

    /// <summary>A legenda e a descricao como saem no papel (um paragrafo, so com simbolos que a fonte tem).</summary>
    public string Titulo => TextoMedido.Limpar(Foto.Legenda);
    public string TextoDaDescricao => LinhasDaDescricao.Count == 0 ? "" : TextoMedido.Limpar(Foto.Descricao);
}

/// <summary>Bloco das assinaturas, no pe da ultima pagina (nunca sozinho numa pagina).</summary>
public sealed record BlocoAssinaturas(Area Espaco);

/// <summary>
/// Faixa que abre um grupo de fotos seguidas do mesmo item (so na ficha): nome em negrito, local e a descricao do
/// item. Na pagina seguinte, o mesmo grupo continua com uma faixa so com o nome e "(continuação)".
/// </summary>
public sealed record FaixaNaPagina(Area Espaco, string Nome, string Local, IReadOnlyList<string> LinhasDaDescricao, bool Continuacao);

public sealed record PaginaRelatorio(
    int Numero,
    IReadOnlyList<FotoNaPagina> Fotos,
    BlocoAssinaturas? Assinaturas,
    double TopoDasFotos,
    IReadOnlyList<FaixaNaPagina>? Faixas = null,
    IReadOnlyList<BlocoDaFicha>? Ficha = null,
    bool ContinuacaoDaFicha = false)
{
    public IReadOnlyList<FaixaNaPagina> FaixasOuVazio => Faixas ?? [];

    /// <summary>Pagina da ficha (sem fotos).</summary>
    public bool DaFicha => Ficha is not null;

    /// <summary>Altura das faixas de fotos desta pagina, de cima para baixo (pontos).</summary>
    public double BaseDasFotos => Fotos.Count == 0 ? TopoDasFotos : Fotos.Max(f => f.Espaco.Base);
}

public sealed record PlanoRelatorio(
    IReadOnlyList<PaginaRelatorio> Paginas,
    IReadOnlyList<Aviso> Avisos,
    OpcoesRelatorio Opcoes,
    DadosRelatorio Dados,
    CabecalhoMontado Cabecalho)
{
    public bool PodeGerar => Paginas.Count > 0 && !Avisos.Any(a => a.Gravidade == Gravidade.ImpedeGerar);
    public bool ComFicha => Opcoes.Tipo == TipoRelatorio.Ficha;
    public int TotalDeFotos => Paginas.Sum(p => p.Fotos.Count);

    /// <summary>Altura do quadro das fotos (igual em todo o relatorio).</summary>
    public double AlturaDoQuadro => Paginas.SelectMany(p => p.Fotos).Select(f => f.Quadro.Altura).DefaultIfEmpty(0).First();
}
