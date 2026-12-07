using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Graphics.Colors;

namespace Spobras.Documentos.Pdf;

public enum AlinhamentoCelula
{
    Esquerda,
    Centro,
    Direita,
}

/// <summary>Uma celula lida do PDF, com a aparencia dela (para a planilha ficar parecida com o PDF).</summary>
public sealed record CelulaTabela(string Texto)
{
    public bool Negrito { get; init; }

    /// <summary>Tamanho da letra em pontos, como no PDF.</summary>
    public double Fonte { get; init; } = 11;

    /// <summary>Cor da letra "RRGGBB" (null = preta).</summary>
    public string? Cor { get; init; }

    /// <summary>Cor de fundo "RRGGBB" (null = sem fundo).</summary>
    public string? Fundo { get; init; }

    public AlinhamentoCelula Alinhamento { get; init; }

    /// <summary>A celula tem a grade em volta (tabela com linhas no PDF).</summary>
    public bool Borda { get; init; }

    /// <summary>Quantas colunas a celula ocupa (mesclada no PDF).</summary>
    public int Colunas { get; init; } = 1;

    /// <summary>Texto corrido: quebra linha dentro da celula.</summary>
    public bool Quebrar { get; init; }

    /// <summary>Texto encostado no alto da celula (paragrafo), e nao no meio.</summary>
    public bool Topo { get; init; }

    /// <summary>Partes com aparencia diferente (negrito so numa parte do paragrafo). Null = tudo igual.</summary>
    public IReadOnlyList<TrechoCelula>? Trechos { get; init; }
}

/// <summary>Um pedaco do texto de uma celula, com ou sem negrito.</summary>
public sealed record TrechoCelula(string Texto, bool Negrito);

/// <summary>Uma linha da tabela. <see cref="Celulas"/> tem uma posicao por coluna; null = coberta por uma mescla.</summary>
public sealed record LinhaTabela(int Pagina, double Altura, IReadOnlyList<CelulaTabela?> Celulas)
{
    public IEnumerable<string> Textos => Celulas.Where(c => c is not null).Select(c => c!.Texto);
    public bool Vazia => !Espaco && Celulas.All(c => c is null || c.Texto.Length == 0);

    /// <summary>Texto corrido (paragrafo, titulo, assinatura, rodape), fora de tabela.</summary>
    public bool DeTexto { get; init; }

    /// <summary>Linha em branco que repete um espaco maior do PDF (entre paragrafos, antes da assinatura).</summary>
    public bool Espaco { get; init; }

    /// <summary>Distancia (pontos) do alto da pagina ate o alto da linha, quando conhecida. Serve para pôr as imagens no lugar.</summary>
    public double? Topo { get; init; }
}

public sealed record TabelaLida(
    IReadOnlyList<double> Larguras,
    IReadOnlyList<LinhaTabela> Linhas,
    int Paginas,
    IReadOnlyList<int> PaginasPorGrade,
    IReadOnlyList<int> PaginasPorAlinhamento,
    IReadOnlyList<int> PaginasPorOcr,
    IReadOnlyList<int> PaginasSemTexto,
    int? LinhaDoCabecalho,
    bool Paisagem)
{
    /// <summary>Linhas (a partir de 0) que comecam uma pagina nova do PDF, onde a planilha tambem quebra a pagina.</summary>
    public IReadOnlyList<int> QuebrasDePagina { get; init; } = [];

    /// <summary>Paginas sem tabela nenhuma: so texto corrido, que saiu em paragrafos.</summary>
    public IReadOnlyList<int> PaginasDeTexto { get; init; } = [];

    /// <summary>Paginas que sao desenho (planta, prancha de projeto): ficam de fora da planilha, com aviso.</summary>
    public IReadOnlyList<int> PaginasDeDesenho { get; init; } = [];

    /// <summary>Imagens do PDF (logo, selo, foto) para ir no mesmo lugar da planilha.</summary>
    public IReadOnlyList<ImagemPdf> Imagens { get; init; } = [];

    /// <summary>
    /// Paginas com texto embaralhado (a fonte nao diz qual letra e cada desenho). Com OCR, foram lidas pela pagina
    /// desenhada (e tambem estao em <see cref="PaginasPorOcr"/>); sem OCR, ficaram de fora (em <see cref="PaginasSemTexto"/>).
    /// </summary>
    public IReadOnlyList<int> PaginasIlegiveis { get; init; } = [];
}

/// <summary>Imagem recortada da pagina (PNG), com o lugar dela em pontos (origem no alto a esquerda).</summary>
public sealed record ImagemPdf(int Pagina, double Esquerda, double Topo, double Largura, double Altura, double LarguraDaPagina, byte[] Png);

/// <summary>Area marcada a mao: so o que esta dentro dela, na pagina indicada (1 = primeira), vira planilha.</summary>
public sealed record AreaPdf(int Pagina, RetanguloPdf Area);

/// <summary>
/// Le tabelas de PDF para virar planilha fiel. Pagina com as linhas da grade (PDF feito pelo Excel ou por
/// sistema): as celulas saem das proprias linhas, com mesclas, negrito, cores e alinhamento. Pagina sem grade:
/// as colunas saem do alinhamento da pagina inteira, e o texto corrido (oficio, despacho) vira paragrafos.
/// Pagina escaneada: OCR, com o mesmo alinhamento.
/// O cabecalho que se repete em cada pagina entra uma vez so; "Pagina X de Y" fica de fora.
/// </summary>
public static partial class TabelaPdf
{
    private const double Fina = 2.5;     // espessura maxima (pt) de um traco da grade
    private const double Tolerancia = 1.6; // pt para juntar tracos na mesma posicao

    private sealed record Traco(double Pos, double De, double Ate);

    private sealed record Fundo(PdfRectangle Area, string Cor);

    /// <param name="Desenho">Planta ou desenho tecnico (grade enorme e quase vazia): nao vira planilha.</param>
    private sealed record PaginaLida(int Numero, List<double> Larguras, List<LinhaTabela> Linhas, bool Grade, bool Desenho = false);

    /// <summary>Acima disso, a "tabela" e um desenho (planta, prancha de projeto), nao uma tabela de verdade.</summary>
    private const int MaximoDeColunas = 100;

    public static TabelaLida Ler(string caminho, CancellationToken cancelamento = default, IOcr? ocr = null, AreaPdf? area = null)
    {
        PdfDocument doc;
        try
        {
            doc = PdfDocument.Open(caminho);
        }
        catch (PdfDocumentEncryptedException)
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(caminho)}\" é protegido por senha. O app não lê PDF protegido.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfInvalidoException($"Não foi possível abrir \"{Path.GetFileName(caminho)}\": {ex.Message}");
        }
        catch (Exception ex) when (ex is PdfDocumentFormatException or InvalidOperationException or ArgumentException or FormatException)
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(caminho)}\" não pôde ser lido como PDF: {ex.Message}");
        }

        using (doc)
        {
            var paginas = new List<PaginaLida>();
            var semTexto = new List<int>();
            var porOcr = new List<int>();
            var ilegiveis = new List<int>();
            DocumentoVisualizado? visual = null;
            bool paisagem = false;

            // Paginas sem grade ficam para o fim: as colunas de formulario saem de todas juntas (iguais em todas).
            var porAlinhar = new List<(int Lugar, int Numero, List<PalavraPosicionada> Palavras, double Largura)>();
            void Alinhar(int numero, List<PalavraPosicionada> palavras, double largura)
            {
                porAlinhar.Add((paginas.Count, numero, palavras, largura));
                paginas.Add(null!);
            }

            try
            {
                foreach (var pagina in doc.GetPages())
                {
                    cancelamento.ThrowIfCancellationRequested();
                    if (area is not null && pagina.Number != area.Pagina)
                    {
                        continue;
                    }

                    // Area marcada: em pontos do PDF (origem embaixo), com folga de meio ponto.
                    PdfRectangle? recorte = area is null ? null : new PdfRectangle(
                        area.Area.X - 0.5, pagina.Height - area.Area.Y - area.Area.Altura - 0.5, area.Area.X + area.Area.Largura + 0.5, pagina.Height - area.Area.Y + 0.5);
                    bool Dentro(double x, double y) => recorte is not { } r || (x >= r.Left && x <= r.Right && y >= r.Bottom && y <= r.Top);
                    paisagem |= pagina.Width > pagina.Height;
                    var letras = pagina.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value) && Dentro(Centro(l).X, Centro(l).Y)).ToList();
                    if (letras.Count > 0 && LegibilidadePdf.Ilegivel(pagina.Letters.Select(l => l.Value)))
                    {
                        // Texto embaralhado (fonte sem tabela de letras): le a pagina desenhada pelo OCR.
                        ilegiveis.Add(pagina.Number);
                        var doDesenho = new List<PalavraPosicionada>();
                        if (ocr is { Disponivel: true })
                        {
                            visual ??= DocumentoVisualizado.Abrir(caminho);
                            doDesenho = [.. LegibilidadePdf.LerPeloDesenho(visual, pagina.Number, ocr)
                                .Where(p => Dentro((p.Esquerda + p.Direita) / 2, pagina.Height - p.Topo - p.Altura / 2))];
                        }

                        if (doDesenho.Count == 0)
                        {
                            semTexto.Add(pagina.Number);
                            continue;
                        }

                        porOcr.Add(pagina.Number);
                        Alinhar(pagina.Number, ComFonte(doDesenho), pagina.Width);
                        continue;
                    }

                    if (letras.Count > 0)
                    {
                        var palavras = Palavras(pagina).Where(p => Dentro((p.Esquerda + p.Direita) / 2, pagina.Height - p.Topo - p.Altura / 2)).ToList();
                        if (PorGrade(pagina, letras, recorte) is { } comGrade)
                        {
                            paginas.Add(comGrade);
                        }
                        else
                        {
                            Alinhar(pagina.Number, palavras, pagina.Width);
                        }

                        continue;
                    }

                    if (area is not null)
                    {
                        semTexto.Add(pagina.Number); // area sem texto: o OCR nao entra na marcacao a mao
                        continue;
                    }

                    var lidas = LerPorOcr(pagina, ocr);
                    if (lidas.Count == 0)
                    {
                        semTexto.Add(pagina.Number);
                        continue;
                    }

                    porOcr.Add(pagina.Number);
                    Alinhar(pagina.Number, ComFonte(lidas), pagina.Width);
                }
            }
            finally
            {
                visual?.Dispose();
            }

            var formulario = Formulario.Achar(porAlinhar.Select(p => (p.Numero, p.Palavras)));
            foreach (var (lugar, numero, palavras, largura) in porAlinhar)
            {
                paginas[lugar] = PorAlinhamento(numero, palavras, largura, formulario);
            }

            return Juntar(paginas, doc.NumberOfPages, porOcr, semTexto, paisagem) with { PaginasIlegiveis = ilegiveis };
        }
    }

    /// <summary>Foto de documento: tudo pelo OCR, colunas pelo alinhamento.</summary>
    public static TabelaLida LerImagem(string imagem, IOcr ocr)
    {
        var palavras = ComFonte(Escalar(ocr.LerImagem(imagem), null));
        var paginas = palavras.Count == 0 ? [] : new List<PaginaLida> { PorAlinhamento(1, palavras, null, Formulario.Achar([(1, palavras)])) };
        return Juntar(paginas, 1, palavras.Count == 0 ? [] : [1], palavras.Count == 0 ? [1] : [], false);
    }

    // ---------------- Pagina com grade ----------------

    private static PaginaLida? PorGrade(Page pagina, List<Letter> letras, PdfRectangle? recorte = null)
    {
        var horizontais = new List<Traco>();
        var verticais = new List<Traco>();
        var fundos = new List<Fundo>();
        foreach (var caminho in pagina.Paths)
        {
            if (!caminho.IsFilled && !caminho.IsStroked)
            {
                continue; // recorte (clip): nao aparece na pagina
            }

            foreach (var parte in caminho)
            {
                if (parte.GetBoundingRectangle() is not { } r)
                {
                    continue;
                }

                if (recorte is { } c && (r.Right < c.Left || r.Left > c.Right || r.Top < c.Bottom || r.Bottom > c.Top))
                {
                    continue; // traco fora da area marcada
                }

                double espessura = caminho.IsStroked ? Math.Max(caminho.LineWidth, 0.1) : 0;
                double largura = r.Width + espessura, altura = r.Height + espessura;
                if (largura <= Fina && altura > Fina)
                {
                    verticais.Add(new Traco((r.Left + r.Right) / 2, r.Bottom, r.Top));
                }
                else if (altura <= Fina && largura > Fina)
                {
                    horizontais.Add(new Traco((r.Bottom + r.Top) / 2, r.Left, r.Right));
                }
                else if (caminho.IsFilled && largura > Fina && altura > Fina && Hex(caminho.FillColor) is { } cor && cor != "FFFFFF")
                {
                    fundos.Add(new Fundo(r, cor));

                    // Excel desenha a borda de celula com fundo como retangulo: as bordas dele contam como grade.
                }
            }
        }

        var xs = Agrupar(verticais.Select(v => v.Pos));
        var ys = Agrupar(horizontais.Select(h => h.Pos)).OrderByDescending(y => y).ToList();
        if (xs.Count < 2 || ys.Count < 2)
        {
            return null;
        }

        // Linhas muito baixas (traco duplo) nao sao linhas da tabela.
        ys = Limpar(ys);
        xs = Limpar(xs);
        if (xs.Count < 2 || ys.Count < 2)
        {
            return null;
        }

        int colunas = xs.Count - 1, linhas = ys.Count - 1;
        var dentro = letras.Where(l => Centro(l) is var (x, y) && x >= xs[0] - 1 && x <= xs[^1] + 1 && y <= ys[0] + 1 && y >= ys[^1] - 1).ToList();
        var fora = letras.Except(dentro).ToList();
        if (dentro.Count < letras.Count / 3)
        {
            return null; // a grade e decoracao (moldura), nao a tabela
        }

        bool TemVertical(double x, double y1, double y2) =>
            verticais.Any(v => Math.Abs(v.Pos - x) <= Tolerancia && v.De <= Math.Min(y1, y2) + Tolerancia && v.Ate >= Math.Max(y1, y2) - Tolerancia);

        // Celulas por letra (centro da letra), ja resolvendo as mesclas: sem traco entre duas colunas, e a mesma celula.
        var porCelula = new Dictionary<(int Linha, int Coluna), List<Letter>>();
        var inicioDaMescla = new int[linhas, colunas];
        var larguraDaMescla = new int[linhas, colunas];
        for (int i = 0; i < linhas; i++)
        {
            int inicio = 0;
            for (int j = 0; j < colunas; j++)
            {
                bool separa = j == 0 || TemVertical(xs[j], ys[i], ys[i + 1]);
                if (separa)
                {
                    inicio = j;
                }

                inicioDaMescla[i, j] = inicio;
                larguraDaMescla[i, inicio]++;
            }
        }

        // A palavra inteira fica na celula onde comeca: valor escrito por cima de um traco (barra de cronograma)
        // nao se parte em duas celulas.
        var inicioDaPalavra = new Dictionary<Letter, Letter>(ReferenceEqualityComparer.Instance);
        foreach (var palavra in pagina.GetWords())
        {
            var suas = palavra.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
            if (suas.Count > 1)
            {
                var primeira = suas.MinBy(l => l.BoundingBox.Left)!;
                foreach (var l in suas)
                {
                    inicioDaPalavra[l] = primeira;
                }
            }
        }

        foreach (var letra in dentro)
        {
            var (x, y) = Centro(inicioDaPalavra.TryGetValue(letra, out var primeiraLetra) ? primeiraLetra : letra);
            int j = Math.Clamp(Indice(xs, x), 0, colunas - 1);
            int i = Math.Clamp(ys.FindIndex(v => v < y) - 1, 0, linhas - 1);
            if (ys.FindIndex(v => v < y) < 0)
            {
                i = linhas - 1;
            }

            var chave = (i, inicioDaMescla[i, j]);
            if (!porCelula.TryGetValue(chave, out var lista))
            {
                porCelula[chave] = lista = [];
            }

            lista.Add(letra);
        }

        // Prancha de projeto: as linhas do desenho parecem grade, mas quase nenhuma "celula" tem texto.
        int celulasDaGrade = 0;
        for (int i = 0; i < linhas; i++)
        {
            for (int j = 0; j < colunas; j++)
            {
                celulasDaGrade += inicioDaMescla[i, j] == j ? 1 : 0;
            }
        }

        if (colunas > MaximoDeColunas || (celulasDaGrade > 400 && porCelula.Count < celulasDaGrade * 0.05))
        {
            return new PaginaLida(pagina.Number, [], [], true, Desenho: true);
        }

        var resultado = new List<LinhaTabela>();
        resultado.AddRange(Soltas(fora.Where(l => Centro(l).Y > ys[0]).ToList(), pagina.Number, colunas));
        for (int i = 0; i < linhas; i++)
        {
            var celulas = new CelulaTabela?[colunas];
            for (int j = 0; j < colunas; j++)
            {
                if (inicioDaMescla[i, j] != j)
                {
                    continue;
                }

                int largura = larguraDaMescla[i, j];
                var area = new PdfRectangle(xs[j], ys[i + 1], xs[j + largura], ys[i]);
                porCelula.TryGetValue((i, j), out var suas);
                celulas[j] = Celula(suas ?? [], area, fundos) with { Borda = true, Colunas = largura };
            }

            resultado.Add(new LinhaTabela(pagina.Number, ys[i] - ys[i + 1], celulas) { Topo = pagina.Height - ys[i] });
        }

        resultado.AddRange(Soltas(fora.Where(l => Centro(l).Y < ys[^1]).ToList(), pagina.Number, colunas));
        return new PaginaLida(pagina.Number, [.. xs.Zip(xs.Skip(1), (a, b) => b - a)], resultado, true);
    }

    /// <summary>Texto fora da grade (titulo acima, observacao abaixo): uma linha mesclada na largura toda.</summary>
    private static IEnumerable<LinhaTabela> Soltas(List<Letter> letras, int pagina, int colunas)
    {
        foreach (var linha in EmLinhas(letras))
        {
            string texto = Texto([linha]);
            if (texto.Length == 0 || NumeroDePagina().IsMatch(texto))
            {
                continue;
            }

            var celulas = new CelulaTabela?[colunas];
            celulas[0] = new CelulaTabela(texto)
            {
                Negrito = Negrito(linha), Fonte = Tamanho(linha), Cor = CorDoTexto(linha), Colunas = colunas, Alinhamento = AlinhamentoCelula.Esquerda,
            };
            yield return new LinhaTabela(pagina, Tamanho(linha) * 1.6, celulas) { DeTexto = true };
        }
    }

    private static CelulaTabela Celula(List<Letter> letras, PdfRectangle area, List<Fundo> fundos)
    {
        string? fundo = fundos.Where(f => f.Area.Left <= area.Centroid.X && f.Area.Right >= area.Centroid.X && f.Area.Bottom <= area.Centroid.Y && f.Area.Top >= area.Centroid.Y)
            .OrderBy(f => f.Area.Width * f.Area.Height).Select(f => f.Cor).FirstOrDefault();
        if (letras.Count == 0)
        {
            return new CelulaTabela("") { Fundo = fundo };
        }

        var linhas = EmLinhas(letras);
        string texto = Compactar(Texto(linhas));
        double esquerda = letras.Min(l => l.BoundingBox.Left), direita = letras.Max(l => l.BoundingBox.Right);
        double folgaEsq = esquerda - area.Left, folgaDir = area.Right - direita;
        // Centralizado quando as duas folgas sao parecidas em relacao ao espaco livre (texto que quase enche a
        // celula, com folgas pequenas e diferentes, e alinhado a esquerda ou a direita).
        var alinhamento = Math.Abs(folgaEsq - folgaDir) <= Math.Max(1.2, (folgaEsq + folgaDir) * 0.25)
            ? AlinhamentoCelula.Centro
            : folgaEsq < folgaDir ? AlinhamentoCelula.Esquerda : AlinhamentoCelula.Direita;
        return new CelulaTabela(texto)
        {
            Negrito = Negrito(letras), Fonte = Tamanho(letras), Cor = CorDoTexto(letras), Fundo = fundo, Alinhamento = alinhamento,
        };
    }

    // ---------------- Pagina sem grade (ou OCR) ----------------

    private static List<PalavraPosicionada> Palavras(Page pagina) =>
        [.. pagina.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .Select(w =>
            {
                var letras = w.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
                return new PalavraPosicionada(TextoPdf.Normalizar(w.Text), w.BoundingBox.Left, w.BoundingBox.Right, pagina.Height - w.BoundingBox.Top, w.BoundingBox.Height)
                {
                    Negrito = letras.Count > 0 && Negrito(letras),
                    Fonte = letras.Count > 0 ? Tamanho(letras) : null,
                    Cor = letras.Count > 0 ? CorDoTexto(letras) : null,
                };
            })
            .Where(p => p.Texto.Length > 0)];

    /// <summary>
    /// Pagina sem grade. Primeiro as colunas, pelo alinhamento da pagina inteira (faixas verticais que quase nenhuma
    /// linha atravessa); um corte so vale se pelo menos 2 linhas tiverem texto dos dois lados dele (um rodape com um
    /// vao no meio nao cria coluna). Depois cada linha e de tabela (texto em 2 ou mais colunas) ou de texto corrido.
    /// As de texto viram paragrafos (as linhas que o PDF quebrou voltam a ser uma so), com negrito, tamanho, cor e
    /// alinhamento, numa celula com a largura toda e quebra de linha. Espacos maiores do PDF viram uma linha em branco.
    /// </summary>
    private static List<List<PalavraPosicionada>> LinhasDaPagina(List<PalavraPosicionada> palavras) =>
        [.. Agrupar(palavras).Select(l => l.OrderBy(p => p.Esquerda).ToList())
            .Where(l => !NumeroDePagina().IsMatch(string.Join(" ", l.Select(p => p.Texto))))];

    private static PaginaLida PorAlinhamento(int numero, List<PalavraPosicionada> palavras, double? larguraDaPagina = null, Formulario? formulario = null)
    {
        var linhas = LinhasDaPagina(palavras);
        if (linhas.Count == 0)
        {
            return new PaginaLida(numero, [], [], false);
        }

        double inicio = linhas.Min(l => l[0].Esquerda), fim = linhas.Max(l => l.Max(p => p.Direita));
        var cortes = Cortes(linhas, inicio, fim);
        bool deFormulario = formulario is not null && formulario.Paginas.Contains(numero);
        if (deFormulario)
        {
            inicio = formulario!.Bordas[0];
            fim = formulario.Bordas[^1];
            cortes = [.. formulario.Bordas.Skip(1).SkipLast(1)];
        }

        // Margens para saber o que e centralizado: as do texto; com pouco texto na pagina (so um rodape), as da folha.
        double margemEsquerda = inicio, margemDireita = fim;
        if (linhas.Count < 4 && larguraDaPagina is > 0 and var folha && fim <= folha)
        {
            margemEsquerda = 0;
            margemDireita = folha;
        }
        var bordas = new List<double> { inicio };
        bordas.AddRange(cortes);
        bordas.Add(fim);
        int colunas = bordas.Count - 1;
        if (colunas > MaximoDeColunas / 2)
        {
            return new PaginaLida(numero, [], [], false, Desenho: true); // rotulos soltos de um desenho
        }

        // Linha de tabela: texto em 2 ou mais colunas, sem palavra atravessando um corte. No formulario, toda linha
        // com espaco largo (rotulo e valor).
        var deTabela = linhas.Select(l => deFormulario ? VaoLargo(l) : DeTabela(l, cortes)).ToArray();

        // Linha sozinha entre duas linhas de tabela (nome que quebrou, total so com o valor) continua na tabela.
        for (int i = 0; i < linhas.Count; i++)
        {
            if (deTabela[i])
            {
                continue;
            }

            int antes = Array.FindLastIndex(deTabela, i, i + 1, d => d);
            int depois = Array.FindIndex(deTabela, i, d => d);
            if (antes >= 0 && depois > i && depois - antes - 1 <= 3)
            {
                double tamanho = Tamanho(linhas[antes]);
                double vao = linhas[depois].Min(p => p.Topo) - linhas[antes].Max(p => p.Base);
                if (vao <= (depois - antes) * 2.2 * tamanho)
                {
                    for (int k = antes + 1; k < depois; k++)
                    {
                        deTabela[k] = true;
                    }
                }
            }
        }

        var resultado = new List<LinhaTabela>();
        double ultimaBase = double.NaN;
        bool ultimaDeTexto = false;
        void Espaco(double topo, bool deTexto, double tamanho)
        {
            if (resultado.Count == 0 || !(deTexto || ultimaDeTexto))
            {
                return;
            }

            double vao = topo - ultimaBase;
            if (vao > 1.1 * tamanho)
            {
                resultado.Add(new LinhaTabela(numero, Math.Min(vao - 0.4 * tamanho, 40), new CelulaTabela?[colunas]) { Espaco = true, DeTexto = true });
            }
        }

        for (int i = 0; i < linhas.Count;)
        {
            if (deTabela[i])
            {
                var linha = linhas[i];
                Espaco(linha.Min(p => p.Topo), false, Tamanho(linha));
                resultado.Add(deFormulario ? LinhaDeFormulario(numero, linha, bordas) : LinhaDaTabela(numero, linha, bordas));
                ultimaBase = linha.Max(p => p.Base);
                ultimaDeTexto = false;
                i++;
                continue;
            }

            // Paragrafo: esta linha e as seguintes que continuam a frase.
            int fimDoParagrafo = i + 1;
            while (fimDoParagrafo < linhas.Count && !deTabela[fimDoParagrafo]
                   && Continua(linhas, i, fimDoParagrafo, inicio, fim))
            {
                fimDoParagrafo++;
            }

            Espaco(linhas[i].Min(p => p.Topo), true, Tamanho(linhas[i]));
            // Paragrafo muito longo vai em pedacos (o Excel nao passa de 409 pontos de altura por linha).
            for (int k = i; k < fimDoParagrafo; k += MaximoDeLinhasPorCelula)
            {
                int ate = Math.Min(fimDoParagrafo, k + MaximoDeLinhasPorCelula);
                var vizinhas = new[] { i > 0 ? linhas[i - 1] : null, fimDoParagrafo < linhas.Count ? linhas[fimDoParagrafo] : null };
                resultado.Add(Paragrafo(numero, linhas.GetRange(k, ate - k), margemEsquerda, margemDireita, colunas, vizinhas));
            }

            ultimaBase = linhas[fimDoParagrafo - 1].Max(p => p.Base);
            ultimaDeTexto = true;
            i = fimDoParagrafo;
        }

        return new PaginaLida(numero, [.. bordas.Zip(bordas.Skip(1), (a, b) => b - a)], resultado, false);
    }

    private const int MaximoDeLinhasPorCelula = 25;

    /// <summary>
    /// Cortes de coluna: meio de cada faixa vertical que no maximo 10% das linhas com vao largo (maior que a letra)
    /// atravessa, com largura minima. Paragrafo nao entra na conta: ele cobre a largura toda e esconderia a tabela
    /// que esta no meio do texto. So fica o corte que pelo menos 2 linhas usam (texto dos dois lados, nada atravessando).
    /// </summary>
    private static List<double> Cortes(List<List<PalavraPosicionada>> linhas, double inicio, double fim)
    {
        int largura = (int)Math.Ceiling(fim - inicio) + 1;
        var cobertura = new int[largura];
        var comVarias = linhas.Where(VaoLargo).ToList();
        if (comVarias.Count < 2)
        {
            return [];
        }

        foreach (var linha in comVarias)
        {
            foreach (var p in linha)
            {
                for (int x = (int)(p.Esquerda - inicio); x <= (int)(p.Direita - inicio) && x < largura; x++)
                {
                    cobertura[Math.Max(0, x)]++;
                }
            }
        }

        double limite = comVarias.Count * 0.1;
        double altura = comVarias.SelectMany(l => l).Average(p => p.Altura);
        var cortes = new List<double>();
        for (int x = 0; x < largura;)
        {
            if (cobertura[x] <= limite)
            {
                int y = x;
                while (y < largura && cobertura[y] <= limite)
                {
                    y++;
                }

                if (x > 0 && y < largura && y - x >= Math.Max(4, altura * 0.6))
                {
                    cortes.Add(inicio + (x + y) / 2.0);
                }

                x = y;
            }
            else
            {
                x++;
            }
        }

        return [.. cortes.Where(c => linhas.Count(l => l.Any(p => p.Direita < c) && l.Any(p => p.Esquerda > c) && !l.Any(p => p.Esquerda < c && p.Direita > c)) >= 2)];
    }

    /// <summary>Linha com espaco entre palavras maior que a letra: candidata a linha de tabela (texto corrido nao tem).</summary>
    private static bool VaoLargo(List<PalavraPosicionada> linha)
    {
        if (linha.Count < 2)
        {
            return false;
        }

        double minimo = 1.2 * Tamanho(linha);
        for (int i = 1; i < linha.Count; i++)
        {
            if (linha[i].Esquerda - linha[i - 1].Direita >= minimo)
            {
                return true;
            }
        }

        return false;
    }

    private static bool DeTabela(List<PalavraPosicionada> linha, List<double> cortes)
    {
        // Sem vao largo e linha de paragrafo, mesmo que um espaco comum caia por acaso em cima de um corte.
        if (cortes.Count == 0 || !VaoLargo(linha) || linha.Any(p => cortes.Any(c => p.Esquerda < c && p.Direita > c)))
        {
            return false;
        }

        return linha.Select(p => cortes.Count(c => c < (p.Esquerda + p.Direita) / 2)).Distinct().Count() >= 2;
    }

    private static LinhaTabela LinhaDaTabela(int numero, List<PalavraPosicionada> linha, List<double> bordas)
    {
        int colunas = bordas.Count - 1;
        var porColuna = new List<PalavraPosicionada>?[colunas];
        foreach (var p in linha)
        {
            int j = Math.Clamp(Indice(bordas, (p.Esquerda + p.Direita) / 2), 0, colunas - 1);
            (porColuna[j] ??= []).Add(p);
        }

        var celulas = new CelulaTabela?[colunas];
        for (int j = 0; j < colunas; j++)
        {
            var suas = porColuna[j];
            celulas[j] = suas is null
                ? new CelulaTabela("")
                : new CelulaTabela(Compactar(string.Join(" ", suas.Select(p => p.Texto))))
                {
                    Negrito = NegritoDe(suas), Fonte = Tamanho(suas), Cor = CorDe(suas),
                };
        }

        return new LinhaTabela(numero, Math.Max(12, Tamanho(linha) * 1.5), celulas) { Topo = linha.Min(p => p.Topo) };
    }

    /// <summary>
    /// Linha de formulario: cada trecho (separado por espaco largo) vai para a coluna onde comeca e ocupa as colunas
    /// ate o trecho seguinte, como no PDF ("Unidade:" | "EMEF Alfa" | "SEC").
    /// </summary>
    private static LinhaTabela LinhaDeFormulario(int numero, List<PalavraPosicionada> linha, List<double> bordas)
    {
        int colunas = bordas.Count - 1;
        var trechos = Trechos(linha);
        var porColuna = new List<(int Coluna, List<PalavraPosicionada> Palavras)>();
        foreach (var trecho in trechos)
        {
            int j = Math.Clamp(Indice(bordas, trecho[0].Esquerda + 0.5), 0, colunas - 1);
            if (porColuna.Count > 0 && porColuna[^1].Coluna >= j)
            {
                porColuna[^1].Palavras.AddRange(trecho); // dois trechos na mesma coluna: juntos
            }
            else
            {
                porColuna.Add((j, [.. trecho]));
            }
        }

        var celulas = new CelulaTabela?[colunas];
        for (int j = 0; j < colunas; j++)
        {
            celulas[j] = new CelulaTabela("");
        }

        for (int k = 0; k < porColuna.Count; k++)
        {
            var (j, suas) = porColuna[k];
            int ate = k + 1 < porColuna.Count ? porColuna[k + 1].Coluna : colunas;
            celulas[j] = new CelulaTabela(Compactar(string.Join(" ", suas.Select(p => p.Texto))))
            {
                Negrito = NegritoDe(suas), Fonte = Tamanho(suas), Cor = CorDe(suas), Colunas = Math.Max(1, ate - j),
            };
            for (int m = j + 1; m < ate; m++)
            {
                celulas[m] = null;
            }
        }

        return new LinhaTabela(numero, Math.Max(12, Tamanho(linha) * 1.5), celulas) { Topo = linha.Min(p => p.Topo) };
    }

    /// <summary>Algum espaco largo da linha fica sem corte de coluna (os dois lados iriam para a mesma celula).</summary>
    private static bool PerdeVao(List<PalavraPosicionada> linha, List<double> cortes)
    {
        var trechos = Trechos(linha);
        for (int i = 1; i < trechos.Count; i++)
        {
            double de = trechos[i - 1][^1].Direita, ate = trechos[i][0].Esquerda;
            if (!cortes.Any(c => c > de && c < ate))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Partes da linha separadas por espaco largo (maior que a letra).</summary>
    private static List<List<PalavraPosicionada>> Trechos(List<PalavraPosicionada> linha)
    {
        double minimo = 1.2 * Tamanho(linha);
        var trechos = new List<List<PalavraPosicionada>> { new() { linha[0] } };
        for (int i = 1; i < linha.Count; i++)
        {
            if (linha[i].Esquerda - linha[i - 1].Direita >= minimo)
            {
                trechos.Add([]);
            }

            trechos[^1].Add(linha[i]);
        }

        return trechos;
    }

    /// <summary>
    /// Formulario (nota, requisicao, ficha): rotulo e valor em linhas com espaco largo, mas sem colunas que atravessem a
    /// pagina (cada secao poe o valor num lugar). As colunas saem dos lugares onde os trechos comecam, nas paginas todas
    /// juntas, para a mesma informacao ficar na mesma coluna em todas as paginas.
    /// </summary>
    private sealed record Formulario(List<double> Bordas, HashSet<int> Paginas)
    {
        private const double Junta = 4; // pontos: inicios mais perto que isso sao a mesma coluna

        public static Formulario? Achar(IEnumerable<(int Numero, List<PalavraPosicionada> Palavras)> paginas)
        {
            var dele = new HashSet<int>();
            var inicios = new List<double>();
            double inicio = double.MaxValue, fim = double.MinValue;
            foreach (var (numero, palavras) in paginas)
            {
                var linhas = LinhasDaPagina(palavras);
                if (linhas.Count == 0)
                {
                    continue;
                }

                double a = linhas.Min(l => l[0].Esquerda), b = linhas.Max(l => l.Max(p => p.Direita));
                var cortes = Cortes(linhas, a, b);
                var largas = linhas.Where(VaoLargo).ToList();
                // Linha que perde um espaco largo: o rotulo e o valor cairiam na mesma celula.
                int foraDaTabela = largas.Count(l => !DeTabela(l, cortes) || PerdeVao(l, cortes));
                if (foraDaTabela < 3 || foraDaTabela < largas.Count * 0.25)
                {
                    continue; // texto corrido ou tabela alinhada: o jeito de sempre
                }

                dele.Add(numero);
                inicio = Math.Min(inicio, a);
                fim = Math.Max(fim, b);
                inicios.AddRange(largas.SelectMany(l => Trechos(l).Skip(1).Select(t => t[0].Esquerda)));
            }

            if (dele.Count == 0)
            {
                return null;
            }

            // Grupos de inicios proximos; com varias paginas, so os que se repetem (o OCR varia um pouco o lugar).
            var grupos = new List<List<double>>();
            foreach (double x in inicios.Order())
            {
                if (grupos.Count == 0 || x - grupos[^1][^1] > Junta)
                {
                    grupos.Add([]);
                }

                grupos[^1].Add(x);
            }

            var bordas = new List<double> { inicio };
            bordas.AddRange(grupos.Where(g => dele.Count == 1 || g.Count >= 2).Select(g => g[0] - 1).Where(x => x > inicio + Junta && x < fim - Junta));
            bordas.Add(fim);
            return bordas.Count - 1 > MaximoDeColunas / 2 ? null : new Formulario(bordas, dele);
        }
    }

    /// <summary>
    /// A linha <paramref name="b"/> continua o paragrafo que comecou na linha <paramref name="inicio"/>? Sim quando:
    /// esta logo abaixo, com o mesmo espacamento; tem a mesma letra (tamanho e negrito); comeca na mesma margem
    /// (ou a primeira linha tinha recuo); nao comeca com topico ou numero de lista; e a linha de cima estava cheia
    /// (a primeira palavra desta nao cabia no fim dela). Titulo centralizado, assinatura e linhas curtas ficam sozinhos.
    /// </summary>
    private static bool Continua(List<List<PalavraPosicionada>> linhas, int inicio, int b, double margemEsquerda, double margemDireita)
    {
        var de = linhas[b - 1];
        var esta = linhas[b];
        double tamanho = Tamanho(de);
        // Mudanca de letra separa paragrafos; negrito so separa quando uma linha e toda em negrito e a outra nao tem nenhum.
        if (Math.Abs(tamanho - Tamanho(esta)) > 0.6
            || (de.All(p => p.Negrito) && !esta.Any(p => p.Negrito)) || (esta.All(p => p.Negrito) && !de.Any(p => p.Negrito)))
        {
            return false;
        }

        double passo = esta.Max(p => p.Base) - de.Max(p => p.Base);
        if (passo <= 0 || passo > 1.9 * tamanho)
        {
            return false;
        }

        if (b - 1 > inicio)
        {
            double passoAnterior = de.Max(p => p.Base) - linhas[b - 2].Max(p => p.Base);
            if (Math.Abs(passo - passoAnterior) > 0.35 * tamanho)
            {
                return false;
            }
        }

        double margem = linhas[b - 1 > inicio ? b - 1 : inicio][0].Esquerda;
        double recuo = linhas[inicio][0].Esquerda - esta[0].Esquerda;
        bool mesmaMargem = Math.Abs(esta[0].Esquerda - margem) <= Math.Max(2, 0.3 * tamanho);
        bool depoisDoRecuo = b - 1 == inicio && recuo > 0 && recuo <= 6 * tamanho;
        if (!mesmaMargem && !depoisDoRecuo)
        {
            return false;
        }

        if (Topico().IsMatch(esta[0].Texto))
        {
            return false;
        }

        // A linha de cima so quebrou porque a proxima palavra nao cabia.
        var primeira = esta[0];
        double folga = margemDireita - de[^1].Direita;
        return folga < (primeira.Direita - primeira.Esquerda) + 0.6 * tamanho;
    }

    private static LinhaTabela Paragrafo(int numero, List<List<PalavraPosicionada>> linhas, double margemEsquerda, double margemDireita, int colunas,
        IReadOnlyList<List<PalavraPosicionada>?> vizinhas)
    {
        var palavras = linhas.SelectMany(l => l).ToList();
        double tamanho = Tamanho(palavras);
        bool negrito = NegritoDe(palavras);

        // Texto e trechos (o negrito so onde estava): palavras com espaco; linha que termina em hifen junta sem espaco.
        var texto = new StringBuilder();
        var trechos = new List<TrechoCelula>();
        void Juntar(string parte, bool emNegrito)
        {
            texto.Append(parte);
            if (trechos.Count > 0 && trechos[^1].Negrito == emNegrito)
            {
                trechos[^1] = trechos[^1] with { Texto = trechos[^1].Texto + parte };
            }
            else
            {
                trechos.Add(new TrechoCelula(parte, emNegrito));
            }
        }

        for (int i = 0; i < linhas.Count; i++)
        {
            for (int k = 0; k < linhas[i].Count; k++)
            {
                var p = linhas[i][k];
                bool primeira = i == 0 && k == 0;
                bool juntaSemEspaco = k == 0 && i > 0 && texto.Length > 1 && texto[^1] == '-' && char.IsLetter(texto[^2]);
                if (!primeira && !juntaSemEspaco)
                {
                    Juntar(" ", trechos.Count > 0 && trechos[^1].Negrito && p.Negrito);
                }

                Juntar(p.Texto, p.Negrito);
            }
        }

        double largura = margemDireita - margemEsquerda;
        bool Centralizada(List<PalavraPosicionada> l)
        {
            double esquerda = l[0].Esquerda - margemEsquerda, direita = margemDireita - l[^1].Direita;
            return esquerda > largura * 0.08 && Math.Abs(esquerda - direita) <= Math.Max(6, largura * 0.04);
        }

        // Linha que comeca junto com a de cima ou a de baixo (bloco de assinatura, endereco) e alinhada a esquerda,
        // mesmo que pareca centralizada sozinha.
        bool AlinhadaComVizinha = vizinhas.Any(v => v is not null && !Centralizada(v) && Math.Abs(v[0].Esquerda - linhas[0][0].Esquerda) <= 2);
        var alinhamento = AlinhamentoCelula.Esquerda;
        if (!AlinhadaComVizinha && linhas.All(Centralizada))
        {
            alinhamento = AlinhamentoCelula.Centro;
        }
        else if (linhas.Count == 1 && margemDireita - linhas[0][^1].Direita <= Math.Max(3, largura * 0.01) && linhas[0][0].Esquerda - margemEsquerda > largura * 0.35)
        {
            alinhamento = AlinhamentoCelula.Direita;
        }

        // Altura: as linhas do PDF ou as que o Excel vai precisar (letra media de meio "eme"), o que for maior.
        double passo = linhas.Count > 1
            ? (linhas[^1].Max(p => p.Base) - linhas[0].Max(p => p.Base)) / (linhas.Count - 1)
            : tamanho * 1.25;
        double alturaDaLinha = Math.Max(passo, tamanho * 1.25);
        int noExcel = (int)Math.Ceiling(texto.Length * tamanho * 0.5 / Math.Max(largura, 1));
        double altura = Math.Min(409, Math.Max(linhas.Count, noExcel) * alturaDaLinha + tamanho * 0.5);

        string final = linhas.Count == 1 ? Compactar(texto.ToString()) : texto.ToString();
        var celulas = new CelulaTabela?[colunas];
        celulas[0] = new CelulaTabela(final)
        {
            Negrito = negrito, Fonte = tamanho, Cor = CorDe(palavras), Alinhamento = alinhamento, Colunas = colunas,
            Quebrar = linhas.Count > 1 || noExcel > 1, Topo = true,
            Trechos = trechos.Select(t => t.Negrito).Distinct().Count() > 1 && final == texto.ToString() ? trechos : null,
        };
        return new LinhaTabela(numero, Math.Max(12, altura), celulas) { DeTexto = true, Topo = linhas[0].Min(p => p.Topo) };
    }

    /// <summary>
    /// Tamanho da letra das palavras do OCR, que so da a altura de cada palavra (acento e letra descendente aumentam).
    /// Cada linha leva a altura mediana dela; linhas perto do tamanho mais comum da pagina ficam com ele (texto comum
    /// sai todo igual) e as bem maiores ou menores (titulo, rodape) mantem o seu.
    /// </summary>
    private static List<PalavraPosicionada> ComFonte(List<PalavraPosicionada> palavras)
    {
        if (palavras.Count == 0)
        {
            return palavras;
        }

        var linhas = Agrupar(palavras).Select(l => (Palavras: l, Tamanho: l.Select(p => p.Altura).Order().ElementAt(l.Count / 2) / 0.8)).ToList();
        var todos = linhas.SelectMany(l => l.Palavras.Select(_ => l.Tamanho)).Order().ToList();
        double comum = todos[todos.Count / 2];
        return [.. linhas.SelectMany(l =>
        {
            double t = Math.Abs(l.Tamanho - comum) <= comum * 0.25 ? comum : l.Tamanho;
            t = Math.Clamp(Math.Round(t * 2) / 2, 6, 24);
            return l.Palavras.Select(p => p with { Fonte = t });
        })];
    }

    /// <summary>Tamanho da letra: o do PDF; sem ele (OCR), estimado pela altura das palavras.</summary>
    private static double Tamanho(List<PalavraPosicionada> palavras)
    {
        var conhecidos = palavras.Where(p => p.Fonte is >= 4 and <= 72).Select(p => Math.Round(p.Fonte!.Value * 2) / 2).ToList();
        if (conhecidos.Count > 0)
        {
            return conhecidos.GroupBy(t => t).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;
        }

        var alturas = palavras.Select(p => p.Altura).Order().ToList();
        double mediana = alturas[alturas.Count / 2];
        return Math.Clamp(Math.Round(mediana / 0.8 * 2) / 2, 6, 24);
    }

    private static bool NegritoDe(List<PalavraPosicionada> palavras) =>
        palavras.Where(p => p.Negrito).Sum(p => p.Texto.Length) * 2 > palavras.Sum(p => p.Texto.Length);

    private static string? CorDe(List<PalavraPosicionada> palavras) =>
        palavras.GroupBy(p => p.Cor).OrderByDescending(g => g.Sum(p => p.Texto.Length)).First().Key;

    [GeneratedRegex(@"^([•●▪◦■□➢►\-–—*]|\d{1,3}[.)]|\d{1,2}(\.\d{1,2})+\.?|[a-z]\)|[ivx]{1,4}\))$|^[•●▪◦■□➢►]")]
    private static partial Regex Topico();

    private static List<List<PalavraPosicionada>> Agrupar(List<PalavraPosicionada> palavras)
    {
        var linhas = new List<List<PalavraPosicionada>>();
        foreach (var p in palavras.OrderBy(p => p.Base))
        {
            var ultima = linhas.LastOrDefault();
            if (ultima is not null && Math.Abs(ultima[0].Base - p.Base) <= Math.Max(2, p.Altura * 0.5))
            {
                ultima.Add(p);
            }
            else
            {
                linhas.Add([p]);
            }
        }

        return linhas;
    }

    private static List<PalavraPosicionada> LerPorOcr(Page pagina, IOcr? ocr)
    {
        if (ocr is not { Disponivel: true } || ImagemDaPagina(pagina) is not { } imagem)
        {
            return [];
        }

        string temporario = Path.Combine(Path.GetTempPath(), $"spobras-ocr-{Guid.NewGuid():N}{imagem.Extensao}");
        try
        {
            File.WriteAllBytes(temporario, imagem.Dados);
            return Escalar(ocr.LerImagem(temporario), imagem.Largura > 0 ? pagina.Width / imagem.Largura : null);
        }
        finally
        {
            File.Delete(temporario);
        }
    }

    /// <summary>
    /// Palavras do OCR em pontos, como as do PDF: na pagina escaneada, pela largura da pagina; na foto, supondo letra
    /// de 9 pontos. Assim alturas de linha, larguras e espacos saem parecidos com os de um PDF com texto.
    /// </summary>
    private static List<PalavraPosicionada> Escalar(IReadOnlyList<PalavraPosicionada> lidas, double? escala)
    {
        var palavras = lidas.Select(p => p with { Texto = TextoPdf.Normalizar(p.Texto) }).Where(p => !string.IsNullOrWhiteSpace(p.Texto)).ToList();
        if (palavras.Count == 0)
        {
            return palavras;
        }

        double e = escala ?? 9 * 0.8 / palavras.Select(p => p.Altura).Order().ElementAt(palavras.Count / 2);
        if (double.IsNaN(e) || double.IsInfinity(e) || e <= 0)
        {
            return palavras;
        }

        return [.. palavras.Select(p => p with { Esquerda = p.Esquerda * e, Direita = p.Direita * e, Topo = p.Topo * e, Altura = p.Altura * e })];
    }

    private static (byte[] Dados, string Extensao, int Largura)? ImagemDaPagina(Page pagina)
    {
        foreach (var imagem in pagina.GetImages().Where(i => !i.IsImageMask).OrderByDescending(i => (long)i.WidthInSamples * i.HeightInSamples))
        {
            byte[] bruto = imagem.RawMemory.ToArray();
            if (bruto.Length > 3 && bruto[0] == 0xFF && bruto[1] == 0xD8)
            {
                return (bruto, ".jpg", imagem.WidthInSamples);
            }

            if (imagem.TryGetPng(out byte[]? png) && png is not null)
            {
                return (png, ".png", imagem.WidthInSamples);
            }
        }

        return null;
    }

    // ---------------- Juntar as paginas ----------------

    private static TabelaLida Juntar(List<PaginaLida> todas, int total, List<int> porOcr, List<int> semTexto, bool paisagem)
    {
        var desenhos = todas.Where(p => p.Desenho).Select(p => p.Numero).ToList();
        var paginas = todas.Where(p => !p.Desenho).ToList();
        if (paginas.Count == 0)
        {
            return new TabelaLida([], [], total, [], [], porOcr, semTexto, null, paisagem) { PaginasDeDesenho = desenhos };
        }

        // As colunas vem da primeira pagina com grade (ou da primeira pagina); as outras se encaixam nelas.
        var molde = paginas.FirstOrDefault(p => p.Grade) ?? paginas[0];
        int colunas = paginas.Max(p => p.Larguras.Count);
        var larguras = molde.Larguras.Count == colunas ? molde.Larguras : paginas.First(p => p.Larguras.Count == colunas).Larguras;

        var linhas = new List<LinhaTabela>();
        var quebras = new List<int>();
        int? cabecalho = null;
        List<string>? textosDoTopo = null;
        void Quebra(List<LinhaTabela> dela, int pular)
        {
            // Pagina nova do PDF, pagina nova na planilha, menos quando a mesma tabela continua (assim a tabela
            // longa fica inteira para filtrar e somar).
            if (linhas.Count > 0 && dela.Count > pular && (linhas[^1].DeTexto || dela[pular].DeTexto))
            {
                quebras.Add(linhas.Count);
            }
        }

        foreach (var pagina in paginas)
        {
            var dela = pagina.Linhas.Select(l => Alargar(l, colunas)).Where(l => !l.Vazia).ToList();
            if (textosDoTopo is null)
            {
                int c = Cabecalho(dela);
                if (c >= 0)
                {
                    cabecalho = linhas.Count + c;
                    textosDoTopo = [.. dela.Take(c + 1).Select(Chave)];
                }

                Quebra(dela, 0);
                linhas.AddRange(dela);
                continue;
            }

            // Cabecalho e titulo repetidos no alto da pagina seguinte entram uma vez so.
            int pular = 0;
            while (pular < dela.Count && textosDoTopo.Contains(Chave(dela[pular])))
            {
                pular++;
            }

            Quebra(dela, pular);
            linhas.AddRange(dela.Skip(pular));
        }

        return new TabelaLida(larguras, linhas, total,
            [.. paginas.Where(p => p.Grade).Select(p => p.Numero)],
            [.. paginas.Where(p => !p.Grade && !porOcr.Contains(p.Numero)).Select(p => p.Numero)],
            porOcr, semTexto, cabecalho, paisagem)
        {
            QuebrasDePagina = quebras,
            PaginasDeDesenho = desenhos,
            PaginasDeTexto = [.. paginas.Where(p => !p.Grade && p.Linhas.Count > 0 && p.Linhas.All(l => l.DeTexto)).Select(p => p.Numero)],
        };
    }

    private static string Chave(LinhaTabela l) => string.Join("|", l.Textos);

    private static LinhaTabela Alargar(LinhaTabela linha, int colunas)
    {
        if (linha.Celulas.Count >= colunas)
        {
            return linha;
        }

        var celulas = linha.Celulas.ToList();
        var ultima = celulas.FindLastIndex(c => c is not null);
        while (celulas.Count < colunas)
        {
            celulas.Add(null);
        }

        // A ultima celula cresce ate o fim (assim nada fica sem lugar).
        if (ultima >= 0)
        {
            celulas[ultima] = celulas[ultima]! with { Colunas = colunas - ultima };
        }

        return linha with { Celulas = celulas };
    }

    /// <summary>A linha de titulos: a primeira com quase todas as colunas preenchidas so com texto, seguida de dados.</summary>
    private static int Cabecalho(List<LinhaTabela> linhas)
    {
        for (int i = 0; i < Math.Min(linhas.Count - 1, 15); i++)
        {
            var celulas = linhas[i].Celulas.Where(c => c is not null).ToList();
            int preenchidas = celulas.Count(c => c!.Texto.Length > 0);
            bool soTexto = celulas.All(c => c!.Texto.Length == 0 || TextoPdf.Valor(c.Texto) is string);
            if (celulas.Count >= 2 && preenchidas >= Math.Max(2, linhas[i].Celulas.Count * 0.6) && soTexto
                && linhas[i + 1].Celulas.Any(c => c is not null && TextoPdf.Valor(c.Texto) is not string))
            {
                return i;
            }
        }

        return -1;
    }

    // ---------------- Texto e aparencia ----------------

    private static (double X, double Y) Centro(Letter l) => ((l.BoundingBox.Left + l.BoundingBox.Right) / 2, (l.BoundingBox.Bottom + l.BoundingBox.Top) / 2);

    private static List<List<Letter>> EmLinhas(List<Letter> letras)
    {
        var linhas = new List<List<Letter>>();
        foreach (var l in letras.OrderByDescending(l => l.StartBaseLine.Y))
        {
            var ultima = linhas.LastOrDefault();
            if (ultima is not null && Math.Abs(ultima[0].StartBaseLine.Y - l.StartBaseLine.Y) <= Math.Max(1, l.PointSize * 0.4))
            {
                ultima.Add(l);
            }
            else
            {
                linhas.Add([l]);
            }
        }

        return linhas;
    }

    /// <summary>Letras em texto: espaco onde o vao entre letras e maior que um quarto do tamanho da fonte.</summary>
    private static string Texto(List<List<Letter>> linhas)
    {
        var partes = new List<string>();
        foreach (var linha in linhas)
        {
            var texto = new StringBuilder();
            Letter? anterior = null;
            foreach (var l in linha.OrderBy(l => l.BoundingBox.Left))
            {
                // Vao medido pelo avanco da letra anterior (onde a "caneta" parou), e nao pela caixa do desenho:
                // assim letras estreitas como "1" nao parecem separadas, em qualquer fonte.
                double vao = l.StartBaseLine.X - Math.Max(anterior?.EndBaseLine.X ?? 0, anterior?.BoundingBox.Left ?? 0);
                if (anterior is not null && vao > Math.Max(0.6, l.PointSize * 0.18))
                {
                    texto.Append(' ');
                }

                texto.Append(l.Value);
                anterior = l;
            }

            partes.Add(TextoPdf.Normalizar(texto.ToString()).Trim());
        }

        return string.Join("\n", partes.Where(p => p.Length > 0));
    }

    /// <summary>
    /// Numero que o PDF separou com um espaco no meio ("3 5.000,00", "2 .318,59", "R$ 1 .850,00") volta inteiro.
    /// So mexe quando, sem os espacos, o texto e um valor ou uma data; o resto fica como esta.
    /// </summary>
    public static string Compactar(string texto)
    {
        string t = texto.Trim();
        if (!t.Any(char.IsDigit) || !SoNumero().IsMatch(t))
        {
            return t;
        }

        bool reais = t.StartsWith("R$", StringComparison.Ordinal);
        string junto = (reais ? t[2..] : t).Replace(" ", "");
        if (TextoPdf.Valor(junto) is string)
        {
            return t;
        }

        return reais ? "R$ " + junto : junto;
    }

    private static bool Negrito(IEnumerable<Letter> letras)
    {
        var lista = letras.ToList();
        return lista.Count(l => l.FontName?.Contains("Bold", StringComparison.OrdinalIgnoreCase) == true) * 2 > lista.Count;
    }

    private static bool Negrito(List<List<Letter>> linhas) => Negrito(linhas.SelectMany(l => l));

    private static double Tamanho(IEnumerable<Letter> letras) =>
        Math.Round(letras.GroupBy(l => Math.Round(l.PointSize * 2) / 2).OrderByDescending(g => g.Count()).First().Key, 1);

    private static double Tamanho(List<List<Letter>> linhas) => Tamanho(linhas.SelectMany(l => l));

    private static string? CorDoTexto(IEnumerable<Letter> letras)
    {
        string? cor = letras.GroupBy(l => Hex(l.Color)).OrderByDescending(g => g.Count()).First().Key;
        return cor is null or "000000" ? null : cor;
    }

    private static string? CorDoTexto(List<List<Letter>> linhas) => CorDoTexto(linhas.SelectMany(l => l));

    private static string? Hex(IColor? cor)
    {
        if (cor is null)
        {
            return null;
        }

        double r, g, b;
        try
        {
            (r, g, b) = cor.ToRGBValues();
        }
        catch (InvalidOperationException)
        {
            return null; // cor de padrao (textura): sem uma cor so
        }

        return string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}");
    }

    private static List<double> Agrupar(IEnumerable<double> posicoes)
    {
        var grupos = new List<List<double>>();
        foreach (double p in posicoes.Order())
        {
            if (grupos.Count > 0 && p - grupos[^1][^1] <= Tolerancia)
            {
                grupos[^1].Add(p);
            }
            else
            {
                grupos.Add([p]);
            }
        }

        return [.. grupos.Select(g => g.Average())];
    }

    /// <summary>Tira posicoes coladas demais (traco duplo vira um so).</summary>
    private static List<double> Limpar(List<double> posicoes)
    {
        var limpas = new List<double>();
        foreach (double p in posicoes)
        {
            if (limpas.Count == 0 || Math.Abs(p - limpas[^1]) > 3)
            {
                limpas.Add(p);
            }
        }

        return limpas;
    }

    /// <summary>Em qual faixa [bordas[j], bordas[j+1]) cai o valor.</summary>
    private static int Indice(IReadOnlyList<double> bordas, double valor)
    {
        for (int j = 0; j < bordas.Count - 1; j++)
        {
            if (valor < bordas[j + 1])
            {
                return j;
            }
        }

        return bordas.Count - 2;
    }

    [GeneratedRegex(@"^(R\$)?\s?-?[\d\s.,/]+$")]
    private static partial Regex SoNumero();

    [GeneratedRegex(@"^p[áa]gina\s+\d+(\s+de\s+\d+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NumeroDePagina();
}
