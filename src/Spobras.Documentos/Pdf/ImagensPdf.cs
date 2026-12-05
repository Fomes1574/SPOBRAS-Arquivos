using SkiaSharp;
using UglyToad.PdfPig;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Imagens do PDF (logo, selo, foto) para a planilha: o lugar vem do PDF e a figura e recortada da pagina desenhada
/// pelo PDFium (fica igual ao que se ve, qualquer que seja o formato da imagem dentro do PDF).
/// Pagina escaneada (uma imagem cobrindo quase tudo) fica de fora: o texto dela ja vem pelo OCR.
/// </summary>
public static class ImagensPdf
{
    private const int MaximoPorArquivo = 200;
    private const double MenorLado = 8; // pontos: abaixo disso e enfeite ou traco

    public static IReadOnlyList<ImagemPdf> Ler(string caminho, ISet<int>? soAsPaginas = null, CancellationToken cancelamento = default)
    {
        var lugares = new List<(int Pagina, double X, double Y, double L, double A, double LarguraDaPagina)>();
        try
        {
            using var doc = PdfDocument.Open(caminho);
            foreach (var pagina in doc.GetPages())
            {
                cancelamento.ThrowIfCancellationRequested();
                if ((soAsPaginas is not null && !soAsPaginas.Contains(pagina.Number)) || pagina.Rotation.Value != 0)
                {
                    continue; // pagina girada: o lugar da imagem nao bate com a pagina como aparece
                }

                double areaDaPagina = pagina.Width * pagina.Height;
                foreach (var imagem in pagina.GetImages())
                {
                    var b = imagem.BoundingBox;
                    double l = Math.Min(b.Right, pagina.Width) - Math.Max(b.Left, 0), a = Math.Min(b.Top, pagina.Height) - Math.Max(b.Bottom, 0);
                    if (l < MenorLado || a < MenorLado || l * a > areaDaPagina * 0.6)
                    {
                        continue;
                    }

                    lugares.Add((pagina.Number, Math.Max(b.Left, 0), pagina.Height - Math.Min(b.Top, pagina.Height), l, a, pagina.Width));
                    if (lugares.Count >= MaximoPorArquivo)
                    {
                        break;
                    }
                }

                if (lugares.Count >= MaximoPorArquivo)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return []; // sem imagens; o texto e as tabelas seguem
        }

        if (lugares.Count == 0)
        {
            return [];
        }

        var resultado = new List<ImagemPdf>();
        using var visual = DocumentoVisualizado.Abrir(caminho);
        foreach (var grupo in lugares.GroupBy(l => l.Pagina))
        {
            cancelamento.ThrowIfCancellationRequested();
            // Escala para a figura sair nitida sem pesar: ate 2x, com a pagina inteira no maximo 3000 px.
            var (w, h) = visual.Tamanho(grupo.Key - 1);
            double escala = Math.Min(2, 3000 / Math.Max(w, h));
            var desenho = visual.Desenhar(grupo.Key - 1, escala);
            foreach (var (pagina, x, y, l, a, larguraDaPagina) in grupo)
            {
                if (Recortar(desenho, x * escala, y * escala, l * escala, a * escala) is { } png)
                {
                    resultado.Add(new ImagemPdf(pagina, x, y, l, a, larguraDaPagina, png));
                }
            }
        }

        return resultado;
    }

    private static byte[]? Recortar(PaginaDesenhada pagina, double x, double y, double largura, double altura)
    {
        int x0 = Math.Clamp((int)Math.Floor(x), 0, pagina.Largura - 1), y0 = Math.Clamp((int)Math.Floor(y), 0, pagina.Altura - 1);
        int x1 = Math.Clamp((int)Math.Ceiling(x + largura), x0 + 1, pagina.Largura), y1 = Math.Clamp((int)Math.Ceiling(y + altura), y0 + 1, pagina.Altura);
        int w = x1 - x0, h = y1 - y0;
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        var destino = bitmap.GetPixelSpan();
        for (int linha = 0; linha < h; linha++)
        {
            pagina.Pixels.AsSpan((y0 + linha) * pagina.Passo + x0 * 4, w * 4).CopyTo(destino.Slice(linha * bitmap.RowBytes, w * 4));
        }

        using var imagem = SKImage.FromBitmap(bitmap);
        using var dados = imagem.Encode(SKEncodedImageFormat.Png, 100);
        return dados?.ToArray();
    }
}
