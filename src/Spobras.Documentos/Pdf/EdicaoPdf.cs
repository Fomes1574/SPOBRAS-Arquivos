using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Spobras.Documentos.Imagens;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Uma pagina do PDF editado: de que arquivo e pagina ela vem (ou em branco) e o giro extra da edicao.
/// O original nunca e alterado; a edicao gera um arquivo novo.
/// </summary>
public sealed record PaginaEdicao
{
    /// <summary>Arquivo de origem; nulo para pagina em branco.</summary>
    public string? Arquivo { get; init; }

    /// <summary>Pagina na origem (a partir de 0).</summary>
    public int Pagina { get; init; }

    /// <summary>Giro da edicao, alem do que o PDF ja tem: 0, 90, 180 ou 270.</summary>
    public int Giro { get; init; }

    /// <summary>Tamanho da pagina em branco, em pontos (A4 em pe).</summary>
    public double LarguraBranca { get; init; } = 595.28;
    public double AlturaBranca { get; init; } = 841.89;

    public static PaginaEdicao EmBranco(double largura = 595.28, double altura = 841.89) =>
        new() { LarguraBranca = largura, AlturaBranca = altura };
}

public enum AlinhamentoTexto
{
    Esquerda,
    Centro,
    Direita,
}

public enum TipoMarca
{
    Certo,
    Errado,
    Ponto,
}

public enum TipoForma
{
    Retangulo,
    Elipse,
    Linha,
    Seta,
    Realce,
    Livre,
}

/// <summary>
/// Algo acrescentado por cima de uma pagina do PDF editado (indice na lista de paginas editadas). Posicao em pontos,
/// com origem no alto a esquerda da pagina como aparece na edicao (ja girada). Ao salvar, vira parte da pagina.
/// </summary>
public abstract record ItemSobre(int Pagina, double X, double Y, double Largura, double Altura);

public sealed record TextoSobre(int Pagina, double X, double Y, double Largura, double Altura, string Texto) : ItemSobre(Pagina, X, Y, Largura, Altura)
{
    public double Tamanho { get; init; } = 11;
    public string Cor { get; init; } = "000000";
    public bool Negrito { get; init; }
    public AlinhamentoTexto Alinhamento { get; init; }
}

public sealed record MarcaSobre(int Pagina, double X, double Y, double Largura, double Altura, TipoMarca Tipo) : ItemSobre(Pagina, X, Y, Largura, Altura)
{
    public string Cor { get; init; } = "000000";
}

/// <summary>Forma. Linha, seta e desenho a mao usam <see cref="Pontos"/> (na pagina); as outras, o retangulo.</summary>
public sealed record FormaSobre(int Pagina, double X, double Y, double Largura, double Altura, TipoForma Tipo) : ItemSobre(Pagina, X, Y, Largura, Altura)
{
    public string Cor { get; init; } = "C62828";
    public double Espessura { get; init; } = 1.5;
    public IReadOnlyList<(double X, double Y)> Pontos { get; init; } = [];
}

public sealed record ImagemSobre(int Pagina, double X, double Y, double Largura, double Altura, string Caminho) : ItemSobre(Pagina, X, Y, Largura, Altura);

/// <summary>Correcao por cima: retangulo branco com texto. No PDF digital o texto antigo continua por baixo (a tela avisa).</summary>
public sealed record CorretivoSobre(int Pagina, double X, double Y, double Largura, double Altura, string Texto) : ItemSobre(Pagina, X, Y, Largura, Altura)
{
    public double Tamanho { get; init; } = 11;
}

public sealed record CarimboSobre(int Pagina, double X, double Y, double Largura, double Altura, CarimboIdentificacao Carimbo) : ItemSobre(Pagina, X, Y, Largura, Altura);

/// <summary>Mudanca num campo de formulario do arquivo de origem: valor novo e/ou lugar novo (na pagina como aparece na edicao).</summary>
public sealed record CampoAlterado(string Arquivo, string Nome)
{
    public string? Valor { get; init; }
    public bool? Marcado { get; init; }

    /// <summary>Retangulo novo (pontos, pagina como aparece, com o giro da edicao); nulo mantem o lugar.</summary>
    public RetanguloPdf? Lugar { get; init; }

    /// <summary>Giro da edicao da pagina onde o campo esta (para converter o lugar).</summary>
    public int GiroDaPagina { get; init; }
}

public enum TipoCampo
{
    Texto,
    Caixa,
    Opcao,
    Escolha,
}

/// <summary>Campo de formulario achado no PDF: nome completo, tipo, valor, opcoes e lugar (pagina como aparece no PDF).</summary>
public sealed record CampoFormulario(string Nome, TipoCampo Tipo, string Valor, bool Marcado, int Pagina, RetanguloPdf Lugar, IReadOnlyList<string> Opcoes);

/// <summary>Tudo o que a pessoa fez: paginas na ordem nova, itens por cima e campos alterados.</summary>
public sealed record EdicaoPdf(IReadOnlyList<PaginaEdicao> Paginas)
{
    public IReadOnlyList<ItemSobre> Itens { get; init; } = [];
    public IReadOnlyList<CampoAlterado> Campos { get; init; } = [];
}

/// <summary>Grava a edicao num PDF novo, com tudo fixo na pagina (achatado). Nunca sobrescreve nem altera a origem.</summary>
public static class EditorPdf
{
    /// <summary>Use como pagina de um item para repeti-lo em todas as paginas, no mesmo lugar.</summary>
    public const int TodasAsPaginas = -1;

    public static int Gravar(EdicaoPdf edicao, string saida, CancellationToken cancelamento = default)
    {
        if (edicao.Paginas.Count == 0)
        {
            throw new PdfInvalidoException("O PDF editado ficou sem páginas. Deixe pelo menos uma.");
        }

        FontesPdf.Garantir();
        return FerramentasPdf.Publicar(saida, parcial =>
        {
            var origens = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string arquivo in edicao.Paginas.Where(p => p.Arquivo is not null).Select(p => p.Arquivo!).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    cancelamento.ThrowIfCancellationRequested();
                    origens[arquivo] = Preparar(arquivo, edicao.Campos.Where(c => string.Equals(c.Arquivo, arquivo, StringComparison.OrdinalIgnoreCase)).ToList());
                }

                using var doc = new PdfDocument();
                doc.Info.Creator = "Arquivos SPOBRAS";
                foreach (var p in edicao.Paginas)
                {
                    cancelamento.ThrowIfCancellationRequested();
                    if (p.Arquivo is null)
                    {
                        var branca = doc.AddPage();
                        branca.Width = XUnit.FromPoint(p.LarguraBranca);
                        branca.Height = XUnit.FromPoint(p.AlturaBranca);
                        branca.Rotate = Normalizar(p.Giro);
                        continue;
                    }

                    var origem = origens[p.Arquivo];
                    if (p.Pagina < 0 || p.Pagina >= origem.PageCount)
                    {
                        throw new PdfInvalidoException($"\"{Path.GetFileName(p.Arquivo)}\" não tem a página {p.Pagina + 1}.");
                    }

                    var nova = doc.AddPage(origem.Pages[p.Pagina]);
                    nova.Rotate = Normalizar(nova.Rotate + p.Giro);
                    // O que tinha aparencia ja foi fixado na pagina; o resto (links, notas sem desenho) nao sai no papel.
                    nova.Elements.Remove("/Annots");
                }

                // Pagina -1: o item vai em todas as paginas, no mesmo lugar (carimbo "em todas as paginas").
                int totalDePaginas = doc.PageCount;
                var itens = edicao.Itens.SelectMany(i => i.Pagina == TodasAsPaginas
                    ? Enumerable.Range(0, totalDePaginas).Select(n => i with { Pagina = n })
                    : [i]);
                foreach (var grupo in itens.GroupBy(i => i.Pagina))
                {
                    cancelamento.ThrowIfCancellationRequested();
                    if (grupo.Key < 0 || grupo.Key >= doc.PageCount)
                    {
                        continue;
                    }

                    var pagina = doc.Pages[grupo.Key];
                    var geo = Geometria.De(pagina);
                    using var g = XGraphics.FromPdfPage(pagina, XGraphicsPdfPageOptions.Append);
                    g.MultiplyTransform(geo.Matriz(pagina));
                    foreach (var item in grupo)
                    {
                        Desenhar(g, item);
                    }
                }

                int total = doc.PageCount;
                doc.Save(parcial);
                return total;
            }
            finally
            {
                foreach (var o in origens.Values)
                {
                    o.Dispose();
                }
            }
        });
    }

    /// <summary>Le o arquivo, aplica os campos alterados, fixa campos e anotacoes (PDFium) e abre para importar paginas.</summary>
    private static PdfDocument Preparar(string arquivo, List<CampoAlterado> campos)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(arquivo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfInvalidoException($"Não foi possível abrir \"{Path.GetFileName(arquivo)}\": {ex.Message}");
        }

        string nome = Path.GetFileName(arquivo);
        if (campos.Count > 0)
        {
            bytes = FormulariosPdf.Aplicar(bytes, nome, campos);
        }

        bytes = DocumentoVisualizado.Achatar(bytes, nome);
        try
        {
            return PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        }
        catch (Exception ex) when (ex is PdfReaderException or InvalidOperationException or FormatException or ArgumentException or NotSupportedException)
        {
            throw new PdfInvalidoException($"\"{nome}\" não pôde ser aberto para edição: {ex.Message}");
        }
    }

    internal static int Normalizar(int giro) => ((giro % 360) + 360) % 360 / 90 * 90;

    private static XColor Cor(string hex, int alfa = 255)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int v))
        {
            v = 0;
        }

        return XColor.FromArgb(alfa, (v >> 16) & 255, (v >> 8) & 255, v & 255);
    }

    private static void Desenhar(XGraphics g, ItemSobre item)
    {
        var area = new XRect(item.X, item.Y, Math.Max(1, item.Largura), Math.Max(1, item.Altura));
        switch (item)
        {
            case TextoSobre t:
                Escrever(g, t.Texto, area, t.Tamanho, t.Negrito, Cor(t.Cor), t.Alinhamento);
                break;
            case CorretivoSobre c:
                g.DrawRectangle(XBrushes.White, area);
                Escrever(g, c.Texto, new XRect(area.X + 1, area.Y + 1, area.Width - 2, area.Height - 2), c.Tamanho, false, XColors.Black, AlinhamentoTexto.Esquerda);
                break;
            case MarcaSobre m:
                Marca(g, m, area);
                break;
            case FormaSobre f:
                Forma(g, f, area);
                break;
            case ImagemSobre i:
                byte[] dados = Fotos.Preparar(i.Caminho, 2400, 90); // ja vira a foto pelo EXIF e reduz o peso
                using (var img = XImage.FromStream(new MemoryStream(dados)))
                {
                    g.DrawImage(img, area);
                }

                break;
            case CarimboSobre c:
                c.Carimbo.Desenhar(g, area);
                break;
        }
    }

    private static void Escrever(XGraphics g, string texto, XRect area, double tamanho, bool negrito, XColor cor, AlinhamentoTexto alinhamento)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return;
        }

        var fonte = new XFont(FontesPdf.Familia, Math.Clamp(tamanho, 4, 144), negrito ? XFontStyleEx.Bold : XFontStyleEx.Regular);
        var formatador = new XTextFormatter(g)
        {
            Alignment = alinhamento switch
            {
                AlinhamentoTexto.Centro => XParagraphAlignment.Center,
                AlinhamentoTexto.Direita => XParagraphAlignment.Right,
                _ => XParagraphAlignment.Left,
            },
        };
        // O formatador corta o que passa da altura; a caixa cresce com o texto na tela, entao aqui sobra folga.
        formatador.DrawString(texto.Replace("\r\n", "\n"), fonte, new XSolidBrush(cor), new XRect(area.X, area.Y, area.Width, Math.Max(area.Height, 2000)), XStringFormats.TopLeft);
    }

    private static void Marca(XGraphics g, MarcaSobre m, XRect a)
    {
        var caneta = new XPen(Cor(m.Cor), Math.Max(1, Math.Min(a.Width, a.Height) * 0.12)) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
        switch (m.Tipo)
        {
            case TipoMarca.Certo:
                g.DrawLines(caneta, [new XPoint(a.X + a.Width * 0.12, a.Y + a.Height * 0.55), new XPoint(a.X + a.Width * 0.4, a.Y + a.Height * 0.85), new XPoint(a.X + a.Width * 0.9, a.Y + a.Height * 0.15)]);
                break;
            case TipoMarca.Errado:
                g.DrawLine(caneta, a.X + a.Width * 0.15, a.Y + a.Height * 0.15, a.X + a.Width * 0.85, a.Y + a.Height * 0.85);
                g.DrawLine(caneta, a.X + a.Width * 0.85, a.Y + a.Height * 0.15, a.X + a.Width * 0.15, a.Y + a.Height * 0.85);
                break;
            default:
                double d = Math.Min(a.Width, a.Height) * 0.6;
                g.DrawEllipse(new XSolidBrush(Cor(m.Cor)), a.X + (a.Width - d) / 2, a.Y + (a.Height - d) / 2, d, d);
                break;
        }
    }

    private static void Forma(XGraphics g, FormaSobre f, XRect a)
    {
        var caneta = new XPen(Cor(f.Cor), Math.Max(0.3, f.Espessura)) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
        var pontos = f.Pontos.Select(p => new XPoint(p.X, p.Y)).ToArray();
        switch (f.Tipo)
        {
            case TipoForma.Retangulo:
                g.DrawRectangle(caneta, a);
                break;
            case TipoForma.Elipse:
                g.DrawEllipse(caneta, a);
                break;
            case TipoForma.Realce:
                g.DrawRectangle(new XSolidBrush(Cor(f.Cor, 90)), a);
                break;
            case TipoForma.Livre when pontos.Length >= 2:
                g.DrawLines(caneta, pontos);
                break;
            case TipoForma.Linha or TipoForma.Seta:
                var (inicio, fim) = pontos.Length >= 2 ? (pontos[0], pontos[^1]) : (new XPoint(a.Left, a.Top), new XPoint(a.Right, a.Bottom));
                g.DrawLine(caneta, inicio, fim);
                if (f.Tipo == TipoForma.Seta)
                {
                    double ang = Math.Atan2(fim.Y - inicio.Y, fim.X - inicio.X), ponta = Math.Max(6, f.Espessura * 4);
                    g.DrawPolygon(new XSolidBrush(Cor(f.Cor)),
                    [
                        fim,
                        new XPoint(fim.X - ponta * Math.Cos(ang - 0.45), fim.Y - ponta * Math.Sin(ang - 0.45)),
                        new XPoint(fim.X - ponta * Math.Cos(ang + 0.45), fim.Y - ponta * Math.Sin(ang + 0.45)),
                    ], XFillMode.Winding);
                }

                break;
        }
    }
}

/// <summary>
/// Converte a pagina como aparece (origem no alto a esquerda, ja girada) para o espaco do PDF. O PDFsharp desenha
/// sem considerar o giro (/Rotate) nem a caixa deslocada (/MediaBox e /CropBox fora do zero): a conta e feita aqui.
/// </summary>
internal readonly record struct Geometria(double Bx, double By, double Bw, double Bh, int Giro)
{
    public double Largura => Giro % 180 == 0 ? Bw : Bh;
    public double Altura => Giro % 180 == 0 ? Bh : Bw;

    public static Geometria De(PdfPage pagina)
    {
        var midia = Caixa(pagina, "/MediaBox") ?? new PdfRectangle(new XPoint(0, 0), new XPoint(pagina.Width.Point, pagina.Height.Point));
        var corte = Caixa(pagina, "/CropBox") ?? midia;
        double x1 = Math.Max(Math.Min(midia.X1, midia.X2), Math.Min(corte.X1, corte.X2));
        double y1 = Math.Max(Math.Min(midia.Y1, midia.Y2), Math.Min(corte.Y1, corte.Y2));
        double x2 = Math.Min(Math.Max(midia.X1, midia.X2), Math.Max(corte.X1, corte.X2));
        double y2 = Math.Min(Math.Max(midia.Y1, midia.Y2), Math.Max(corte.Y1, corte.Y2));
        if (x2 <= x1 || y2 <= y1)
        {
            (x1, y1, x2, y2) = (midia.X1, midia.Y1, midia.X2, midia.Y2);
        }

        return new Geometria(x1, y1, x2 - x1, y2 - y1, EditorPdf.Normalizar(pagina.Rotate));
    }

    private static PdfRectangle? Caixa(PdfPage pagina, string chave)
    {
        try
        {
            var r = pagina.Elements.GetRectangle(chave);
            return r.IsZero ? null : r;
        }
        catch (Exception ex) when (ex is InvalidCastException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Ponto da pagina como aparece para o espaco do PDF (origem embaixo a esquerda).</summary>
    public (double X, double Y) ParaPdf(double x, double y)
    {
        var (ux, uy) = Giro switch
        {
            90 => (y, Bh - x),
            180 => (Bw - x, Bh - y),
            270 => (Bw - y, x),
            _ => (x, y),
        };
        return (Bx + ux, By + Bh - uy);
    }

    /// <summary>Ponto do PDF para a pagina como aparece.</summary>
    public (double X, double Y) DoPdf(double px, double py)
    {
        double ux = px - Bx, uy = By + Bh - py;
        return Giro switch
        {
            90 => (Bh - uy, ux),
            180 => (Bw - ux, Bh - uy),
            270 => (uy, Bw - ux),
            _ => (ux, uy),
        };
    }

    /// <summary>Matriz que leva a pagina como aparece para o sistema do XGraphics do PDFsharp nessa pagina.</summary>
    public XMatrix Matriz(PdfPage pagina)
    {
        // XGraphics do PDFsharp: x = x do PDF; y = altura da pagina menos y do PDF (sem giro nem deslocamento).
        double h = pagina.Height.Point;
        var eu = this;
        (double X, double Y) G(double x, double y)
        {
            var (px, py) = eu.ParaPdf(x, y);
            return (px, h - py);
        }

        var o = G(0, 0);
        var ex = G(1, 0);
        var ey = G(0, 1);
        return new XMatrix(ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X, o.Y);
    }
}
