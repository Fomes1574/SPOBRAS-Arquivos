using SkiaSharp;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// PDF cujo texto aparece certo na tela, mas sai embaralhado ao copiar: a fonte nao diz qual letra e cada desenho
/// (fonte Type 3 ou com codificacao propria, sem tabela de letras). Nenhum leitor de texto resolve; a saida e
/// desenhar a pagina e ler pelo OCR, como numa pagina escaneada.
/// </summary>
public static class LegibilidadePdf
{
    private const int MinimoDeCaracteres = 40;
    private const double LimiteDeEstranhos = 0.08;
    private const double Escala = 4; // 288 dpi: letra pequena nitida para o OCR (A4 fica com 2380 x 3368)

    /// <summary>
    /// Texto embaralhado: muitos simbolos que quase nao aparecem em documento (! " # &amp; * + &lt; = &gt; ? @ [ \ ] ^ _ ` { | } ~),
    /// caractere de controle ou de uso privado. Num documento comum eles passam pouco de 1%; no embaralhado, de 15%.
    /// </summary>
    public static bool Ilegivel(IEnumerable<string> textos)
    {
        int total = 0, estranhos = 0;
        foreach (string texto in textos)
        {
            foreach (char c in texto)
            {
                if (char.IsWhiteSpace(c))
                {
                    continue;
                }

                total++;
                if (Estranho(c))
                {
                    estranhos++;
                }
            }
        }

        return total >= MinimoDeCaracteres && estranhos >= total * LimiteDeEstranhos;
    }

    private static bool Estranho(char c) =>
        "!\"#&*+<=>?@[\\]^_`{|}~".Contains(c) || char.IsControl(c) || c is >= '' and <= '' || c == '�';

    /// <summary>
    /// Desenha a pagina (1 = primeira), passa pelo OCR e devolve as palavras em pontos, com o topo medido do alto da pagina.
    /// </summary>
    public static List<PalavraPosicionada> LerPeloDesenho(DocumentoVisualizado visual, int pagina, IOcr ocr)
    {
        var desenho = visual.Desenhar(pagina - 1, Escala);
        string temporario = Path.Combine(Path.GetTempPath(), $"spobras-ocr-{Guid.NewGuid():N}.png");
        try
        {
            using (var bitmap = new SKBitmap(new SKImageInfo(desenho.Largura, desenho.Altura, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                var destino = bitmap.GetPixelSpan();
                for (int linha = 0; linha < desenho.Altura; linha++)
                {
                    desenho.Pixels.AsSpan(linha * desenho.Passo, desenho.Largura * 4).CopyTo(destino.Slice(linha * bitmap.RowBytes, desenho.Largura * 4));
                }

                using var imagem = SKImage.FromBitmap(bitmap);
                using var dados = imagem.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(temporario, dados.ToArray());
            }

            double e = visual.Tamanho(pagina - 1).Largura / desenho.Largura;
            return [.. ocr.LerImagem(temporario)
                .Select(p => p with { Texto = TextoPdf.Normalizar(p.Texto), Esquerda = p.Esquerda * e, Direita = p.Direita * e, Topo = p.Topo * e, Altura = p.Altura * e })
                .Where(p => !string.IsNullOrWhiteSpace(p.Texto))];
        }
        finally
        {
            File.Delete(temporario);
        }
    }
}
