using System.Globalization;
using System.Text.RegularExpressions;
using Spobras.Documentos.Planilhas;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Exceptions;

namespace Spobras.Documentos.Pdf;

/// <summary>Uma linha de texto da pagina, ja dividida em colunas pelos espacos largos.</summary>
public sealed record LinhaPdf(int Pagina, int Numero, IReadOnlyList<string> Colunas);

public sealed record TextoExtraido(int Paginas, IReadOnlyList<LinhaPdf> Linhas, IReadOnlyList<int> PaginasSemTexto, IReadOnlyList<int>? PaginasPorOcr = null)
{
    /// <summary>A tabela gravada na planilha (so no "PDF para Excel").</summary>
    public TabelaLida? Tabela { get; init; }

    public bool SemTextoNenhum => Linhas.Count == 0;
    public IReadOnlyList<int> LidasPorOcr => PaginasPorOcr ?? [];
}

/// <summary>Uma palavra e onde ela esta na pagina (Topo cresce para baixo; unidade qualquer, a mesma na pagina).</summary>
public sealed record PalavraPosicionada(string Texto, double Esquerda, double Direita, double Topo, double Altura)
{
    public double Base => Topo + Altura;

    /// <summary>A palavra esta em negrito (so no PDF com texto; o OCR nao informa).</summary>
    public bool Negrito { get; init; }

    /// <summary>Tamanho da letra em pontos (null = desconhecido, como no OCR).</summary>
    public double? Fonte { get; init; }

    /// <summary>Cor da letra "RRGGBB" (null = preta ou desconhecida).</summary>
    public string? Cor { get; init; }
}

/// <summary>
/// Leitura de texto em imagem (OCR). No app, e o OCR do proprio Windows; nos testes, um falso.
/// </summary>
public interface IOcr
{
    bool Disponivel { get; }

    /// <summary>Idioma usado, para o usuario saber (ex.: "Português (Brasil)").</summary>
    string Idioma { get; }

    /// <summary>Palavras de uma foto ou imagem escaneada.</summary>
    IReadOnlyList<PalavraPosicionada> LerImagem(string imagem);
}

/// <summary>
/// Le o texto de PDFs que TEM texto (gerados por sistema). PDF digitalizado (imagem) nao tem texto: precisa
/// de OCR, que nao faz parte desta versao. O resultado e para conferir, nao uma copia fiel do documento.
/// </summary>
public static partial class TextoPdf
{
    /// <param name="ocr">Para paginas sem texto (digitalizadas): le a imagem. Null = nao le.</param>
    public static TextoExtraido Extrair(string caminho, CancellationToken cancelamento = default, IOcr? ocr = null)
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
            var linhas = new List<LinhaPdf>();
            var semTexto = new List<int>();
            var porOcr = new List<int>();
            DocumentoVisualizado? visual = null;
            try
            {
                foreach (var pagina in doc.GetPages())
                {
                    cancelamento.ThrowIfCancellationRequested();
                    double altura = pagina.Height;
                    var palavras = pagina.GetWords().Where(p => !string.IsNullOrWhiteSpace(p.Text))
                        .Select(w => new PalavraPosicionada(Normalizar(w.Text), w.BoundingBox.Left, w.BoundingBox.Right, altura - w.BoundingBox.Top, w.BoundingBox.Height))
                        .Where(p => p.Texto.Length > 0)
                        .ToList();
                    if (palavras.Count > 0 && LegibilidadePdf.Ilegivel(pagina.Letters.Select(l => l.Value)))
                    {
                        // Texto embaralhado (fonte sem tabela de letras): so o OCR da pagina desenhada le; sem OCR, fica sem texto.
                        palavras = [];
                        if (ocr is { Disponivel: true })
                        {
                            visual ??= DocumentoVisualizado.Abrir(caminho);
                            palavras = LegibilidadePdf.LerPeloDesenho(visual, pagina.Number, ocr);
                            if (palavras.Count > 0)
                            {
                                porOcr.Add(pagina.Number);
                            }
                        }
                    }
                    else if (palavras.Count == 0 && ocr is { Disponivel: true } && ImagemDaPagina(pagina) is { } imagem)
                    {
                        // Pagina escaneada: a foto do scanner esta dentro do PDF. Ela vai para o OCR num arquivo temporario.
                        string temporario = Path.Combine(Path.GetTempPath(), $"spobras-ocr-{Guid.NewGuid():N}{imagem.Extensao}");
                        try
                        {
                            File.WriteAllBytes(temporario, imagem.Dados);
                            palavras = [.. ocr.LerImagem(temporario).Select(p => p with { Texto = Normalizar(p.Texto) }).Where(p => p.Texto.Length > 0)];
                        }
                        finally
                        {
                            File.Delete(temporario);
                        }

                        if (palavras.Count > 0)
                        {
                            porOcr.Add(pagina.Number);
                        }
                    }

                    if (palavras.Count == 0)
                    {
                        semTexto.Add(pagina.Number);
                        continue;
                    }

                    int n = 0;
                    foreach (var colunas in Montar(palavras))
                    {
                        linhas.Add(new LinhaPdf(pagina.Number, ++n, colunas));
                    }
                }

            }
            finally
            {
                visual?.Dispose();
            }

            return new TextoExtraido(doc.NumberOfPages, linhas, semTexto, porOcr);
        }
    }

    /// <summary>A maior imagem da pagina (em pagina escaneada, a propria pagina), como JPEG ou PNG.</summary>
    private static (byte[] Dados, string Extensao)? ImagemDaPagina(Page pagina)
    {
        foreach (var imagem in pagina.GetImages().Where(i => !i.IsImageMask).OrderByDescending(i => (long)i.WidthInSamples * i.HeightInSamples))
        {
            byte[] bruto = imagem.RawMemory.ToArray();
            if (bruto.Length > 3 && bruto[0] == 0xFF && bruto[1] == 0xD8)
            {
                return (bruto, ".jpg");
            }

            if (imagem.TryGetPng(out byte[]? png) && png is not null)
            {
                return (png, ".png");
            }
        }

        return null;
    }

    /// <summary>Palavras na mesma altura formam uma linha (de cima para baixo); espaco largo separa colunas.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Montar(IReadOnlyList<PalavraPosicionada> palavras)
    {
        var linhas = new List<IReadOnlyList<string>>();
        var atual = new List<PalavraPosicionada>();
        double baseAtual = double.NaN;
        foreach (var p in palavras.OrderBy(p => p.Base))
        {
            double tolerancia = Math.Max(2, p.Altura * 0.5);
            if (atual.Count > 0 && Math.Abs(p.Base - baseAtual) > tolerancia)
            {
                linhas.Add(Colunas([.. atual.OrderBy(w => w.Esquerda)]));
                atual = [];
            }

            if (atual.Count == 0)
            {
                baseAtual = p.Base;
            }

            atual.Add(p);
        }

        if (atual.Count > 0)
        {
            linhas.Add(Colunas([.. atual.OrderBy(w => w.Esquerda)]));
        }

        return linhas;
    }

    /// <summary>Espaco maior que cerca de dois caracteres separa colunas; espaco normal junta palavras.</summary>
    private static List<string> Colunas(List<PalavraPosicionada> linha)
    {
        var colunas = new List<string>();
        var texto = new System.Text.StringBuilder();
        PalavraPosicionada? anterior = null;
        foreach (var w in linha)
        {
            if (anterior is not null)
            {
                double larguraLetra = (anterior.Direita - anterior.Esquerda) / Math.Max(1, anterior.Texto.Length);
                double espaco = w.Esquerda - anterior.Direita;
                if (espaco > Math.Max(larguraLetra * 2.2, anterior.Altura * 0.6))
                {
                    colunas.Add(texto.ToString());
                    texto.Clear();
                }
                else
                {
                    texto.Append(' ');
                }
            }

            texto.Append(w.Texto);
            anterior = w;
        }

        colunas.Add(texto.ToString());
        return colunas;
    }

    [GeneratedRegex(@"^-?(R\$\s?)?\d{1,3}(\.\d{3})*,\d{2}$|^-?(R\$\s?)?\d+,\d{2}$")]
    private static partial Regex ValorBr();

    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}$")]
    private static partial Regex DataBr();

    /// <summary>Foto ou imagem escaneada: tudo pelo OCR.</summary>
    private static TextoExtraido DeImagem(string imagem, IOcr? ocr)
    {
        if (ocr is not { Disponivel: true })
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(imagem)}\" é uma imagem e o OCR do Windows não está disponível neste computador.");
        }

        var linhas = Montar(ocr.LerImagem(imagem)).Select((c, i) => new LinhaPdf(1, i + 1, c)).ToList();
        return new TextoExtraido(1, linhas, linhas.Count == 0 ? [1] : [], linhas.Count == 0 ? [] : [1]);
    }

    /// <summary>"1.234,56" vira numero e "10/11/2026" vira data; o resto (inclusive NE, SEI, dotacao) fica texto.</summary>
    public static object Valor(string texto)
    {
        string t = texto.Trim();
        if (ValorBr().IsMatch(t) && decimal.TryParse(t.Replace("R$", "").Trim(), NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out decimal numero))
        {
            return numero;
        }

        if (DataBr().IsMatch(t) && DateOnly.TryParseExact(t, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            return data;
        }

        return t;
    }

    /// <summary>
    /// Texto como uma pessoa digitaria: as ligaduras que o PDF guarda como uma letra so ("ﬁ", "ﬂ", "ﬀ", "ﬃ", "ﬄ",
    /// "ﬅ", "ﬆ") voltam a ser letras separadas, e o hifen invisivel (U+00AD) sai. O resto nao muda.
    /// </summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return "";
        }

        if (!texto.Any(c => c is (>= '\uFB00' and <= '\uFB06') or '\u00AD'))
        {
            return texto;
        }

        var sb = new System.Text.StringBuilder(texto.Length + 4);
        foreach (char c in texto)
        {
            sb.Append(c switch
            {
                '\uFB00' => "ff",
                '\uFB01' => "fi",
                '\uFB02' => "fl",
                '\uFB03' => "ffi",
                '\uFB04' => "ffl",
                '\uFB05' or '\uFB06' => "st",
                '\u00AD' => "",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }

    /// <summary>
    /// Passa o PDF (ou a foto de um documento) para uma planilha o mais parecida possivel com ele: as tabelas com as
    /// colunas, mesclas, negrito, cores e alinhamento do PDF, e o texto corrido em paragrafos (ver <see cref="TabelaPdf"/>).
    /// Devolve as linhas lidas e quais paginas precisaram de OCR ou ficaram sem texto.
    /// </summary>
    public static TextoExtraido ParaExcel(string pdf, string saida, CancellationToken cancelamento = default, IOcr? ocr = null, OpcoesExcel? opcoes = null, AreaPdf? area = null)
    {
        bool imagem = Path.GetExtension(pdf).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff";
        if (imagem && ocr is not { Disponivel: true })
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(pdf)}\" é uma imagem e o OCR do Windows não está disponível neste computador.");
        }

        var tabela = imagem ? TabelaPdf.LerImagem(pdf, ocr!) : TabelaPdf.Ler(pdf, cancelamento, ocr, area);
        if (tabela.Linhas.Count == 0 && tabela.PaginasDeDesenho.Count > 0 && tabela.PaginasSemTexto.Count == 0)
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(pdf)}\" só tem desenho técnico (planta ou prancha), que não vira planilha.");
        }

        if (tabela.Linhas.Count == 0 && tabela.PaginasIlegiveis.Count > 0 && ocr is not { Disponivel: true })
        {
            throw new PdfInvalidoException($"\"{Path.GetFileName(pdf)}\": o texto deste PDF não é legível (a fonte não informa as letras; ao copiar, sai embaralhado). "
                                           + "Só o OCR do Windows consegue ler, e ele não está disponível neste computador.");
        }

        if (tabela.Linhas.Count == 0)
        {
            throw new PdfInvalidoException(ocr is { Disponivel: true }
                ? $"\"{Path.GetFileName(pdf)}\": o OCR não encontrou texto. Confira se a imagem está nítida e na posição certa."
                : $"\"{Path.GetFileName(pdf)}\" não tem texto (parece digitalizado) e o OCR do Windows não está disponível neste computador.");
        }

        if (!imagem)
        {
            // Logo, selo e fotos vao junto, no mesmo lugar (paginas escaneadas ou de desenho, nao). A pagina de texto
            // embaralhado lida pelo OCR nao e escaneada: as imagens dela vao junto.
            var comTexto = Enumerable.Range(1, tabela.Paginas)
                .Except(tabela.PaginasPorOcr.Except(tabela.PaginasIlegiveis)).Except(tabela.PaginasSemTexto).Except(tabela.PaginasDeDesenho)
                .Where(n => area is null || n == area.Pagina).ToHashSet();
            var imagens = ImagensPdf.Ler(pdf, comTexto, cancelamento);
            if (area is not null)
            {
                var a = area.Area;
                imagens = [.. imagens.Where(i => i.Esquerda + i.Largura / 2 >= a.X && i.Esquerda + i.Largura / 2 <= a.X + a.Largura
                                                && i.Topo + i.Altura / 2 >= a.Y && i.Topo + i.Altura / 2 <= a.Y + a.Altura)];
            }

            tabela = tabela with { Imagens = imagens };
        }

        GravadorTabela.Gravar(tabela, saida, opcoes);
        var linhas = tabela.Linhas.Where(l => !l.Espaco).Select((l, i) => new LinhaPdf(l.Pagina, i + 1, [.. l.Textos.Where(t => t.Length > 0)])).ToList();
        return new TextoExtraido(tabela.Paginas, linhas, tabela.PaginasSemTexto, tabela.PaginasPorOcr) { Tabela = tabela };
    }
}
