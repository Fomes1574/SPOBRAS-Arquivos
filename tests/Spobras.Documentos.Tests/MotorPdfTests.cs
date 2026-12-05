using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Spobras.Documentos.Pdf;

namespace Spobras.Documentos.Tests;

/// <summary>Motor de desenho (PDFium): tamanhos, giro, A1 com A4, busca, pagina escaneada, quase em branco e senha.</summary>
public class MotorPdfTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-motor-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Em(string nome) => Path.Combine(_pasta, nome);

    /// <summary>A4 com texto, A1 deitada, A4 girada 90 graus no PDF, A4 quase em branco (so rodape) e A4 vazia.</summary>
    private string Misto()
    {
        FontesPdf.Garantir();
        var fonte = new XFont(FontesPdf.FamiliaDoRelatorio, 12);
        using var doc = new PdfDocument();
        var a4 = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        using (var g = XGraphics.FromPdfPage(a4))
        {
            for (int i = 0; i < 40; i++)
            {
                g.DrawString($"Linha {i + 1} do parecer da EMEF Alfa, contrato 001/EX/2024, com texto de exemplo.", fonte, XBrushes.Black, 50, 60 + i * 18);
            }
        }

        var a1 = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        a1.Width = XUnit.FromPoint(2384);
        a1.Height = XUnit.FromPoint(1684);
        using (var g = XGraphics.FromPdfPage(a1))
        {
            g.DrawRectangle(new XPen(XColors.Black, 2), 40, 40, 2304, 1604);
            g.DrawString("PRANCHA 01", fonte, XBrushes.Black, 2100, 1600);
        }

        var girada = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        girada.Rotate = 90;
        using (var g = XGraphics.FromPdfPage(girada))
        {
            g.DrawString("Página girada", fonte, XBrushes.Black, 50, 60);
        }

        var rodape = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        using (var g = XGraphics.FromPdfPage(rodape))
        {
            g.DrawString("Documento 001/EX/2024 / pg. 4", new XFont(FontesPdf.FamiliaDoRelatorio, 8), XBrushes.Black, 220, 810);
        }

        doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        string caminho = Em("misto.pdf");
        doc.Save(caminho);
        return caminho;
    }

    [Fact]
    public void Mede_e_desenha_paginas_de_tamanhos_e_giros_diferentes()
    {
        using var pdf = DocumentoVisualizado.Abrir(Misto());

        Assert.Equal(5, pdf.Paginas);
        var (w0, h0) = pdf.Tamanho(0);
        Assert.Equal(595, w0, 0);
        Assert.Equal(842, h0, 0);
        Assert.Equal((2384, 1684), (Math.Round(pdf.Tamanho(1).Largura), Math.Round(pdf.Tamanho(1).Altura)));
        Assert.True(pdf.Tamanho(2).Largura > pdf.Tamanho(2).Altura, "a pagina girada no PDF aparece deitada");

        var img = pdf.Desenhar(0, 1);
        Assert.Equal((595, 842), (img.Largura, img.Altura));
        Assert.True(img.Passo >= img.Largura * 4);
        Assert.Contains(img.Pixels, b => b < 100); // tem texto preto
        Assert.Equal(255, img.Pixels[0]); // canto branco

        var girada = pdf.Desenhar(0, 1, giro: 90);
        Assert.Equal((842, 595), (girada.Largura, girada.Altura));
        var deCabeca = pdf.Desenhar(0, 1, giro: 180);
        Assert.Equal((595, 842), (deCabeca.Largura, deCabeca.Altura));

        // Prancha A1 a 800% fica limitada no lado maior (memoria), mantendo a proporcao.
        var grande = pdf.Desenhar(1, 8, ladoMaximo: 4000);
        Assert.Equal(4000, grande.Largura);
        Assert.InRange(grande.Altura, 2820, 2830);
    }

    [Fact]
    public void Busca_acha_o_texto_com_a_posicao_na_pagina()
    {
        using var pdf = DocumentoVisualizado.Abrir(Misto());

        var achados = pdf.Buscar("contrato 001/ex/2024");
        Assert.Equal(40, achados.Count);
        Assert.All(achados, a => Assert.Equal(0, a.Pagina));
        var r = achados[0].Retangulos[0];
        Assert.InRange(r.X, 100, 400);
        Assert.InRange(r.Y, 40, 70); // primeira linha, perto do alto (origem no alto)
        Assert.InRange(r.Altura, 5, 20);
        Assert.True(achados[1].Retangulos[0].Y > r.Y);

        Assert.Single(pdf.Buscar("PRANCHA 01"));
        Assert.Empty(pdf.Buscar("não existe"));
        Assert.Empty(pdf.Buscar("  "));
        Assert.Contains("Linha 1 do parecer", pdf.Texto(0));
    }

    [Fact]
    public void Pagina_quase_em_branco_tem_pouca_tinta_e_pagina_escaneada_nao_tem_texto()
    {
        using var pdf = DocumentoVisualizado.Abrir(Misto());

        Assert.True(pdf.Tinta(0) > PaginasEmBranco.LimiteDeTinta, $"texto: {pdf.Tinta(0):P2}");
        Assert.True(pdf.Tinta(3) < PaginasEmBranco.LimiteDeTinta, $"rodape: {pdf.Tinta(3):P2}");
        Assert.Equal(0, pdf.Tinta(4));
        Assert.Equal([2, 3, 4], PaginasEmBranco.Procurar(pdf)); // a girada so tem uma linha; a prancha com moldura nao entra

        string foto = Em("scan.jpg");
        using (var b = new SkiaSharp.SKBitmap(800, 1100))
        {
            b.Erase(SkiaSharp.SKColors.White);
            using var c = new SkiaSharp.SKCanvas(b);
            using var tinta = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black };
            for (int i = 0; i < 30; i++)
            {
                c.DrawRect(80, 100 + i * 30, 600, 8, tinta);
            }

            using var img = SkiaSharp.SKImage.FromBitmap(b);
            File.WriteAllBytes(foto, img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 80).ToArray());
        }

        FerramentasPdf.FotosEmPdf([foto], Em("scan.pdf"));
        using var scan = DocumentoVisualizado.Abrir(Em("scan.pdf"));
        Assert.Equal(0, scan.Letras(0));
        Assert.Empty(scan.Buscar("qualquer"));
        Assert.True(scan.Tinta(0) > PaginasEmBranco.LimiteDeTinta);
    }

    [Fact]
    public void Pdf_com_senha_ou_que_nao_e_pdf_da_mensagem_clara()
    {
        string protegido = Em("senha.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            doc.SecuritySettings.UserPassword = "segredo";
            doc.SecuritySettings.OwnerPassword = "dono";
            doc.Save(protegido);
        }

        Assert.Contains("senha", Assert.Throws<PdfInvalidoException>(() => DocumentoVisualizado.Abrir(protegido)).Message);

        File.WriteAllText(Em("falso.pdf"), "isto nao e um pdf");
        Assert.Contains("não pôde ser aberto", Assert.Throws<PdfInvalidoException>(() => DocumentoVisualizado.Abrir(Em("falso.pdf"))).Message);
        Assert.Throws<PdfInvalidoException>(() => DocumentoVisualizado.Abrir(Em("nao-existe.pdf")));
    }

    [Fact]
    public async Task Varios_documentos_abertos_ao_mesmo_tempo_em_varias_tarefas_nao_se_atrapalham()
    {
        string caminho = Misto();
        var tarefas = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            using var pdf = DocumentoVisualizado.Abrir(caminho);
            for (int i = 0; i < pdf.Paginas; i++)
            {
                Assert.NotNull(pdf.Desenhar(i, 0.3));
            }

            return pdf.Buscar("Linha 7").Count;
        })).ToArray();

        Assert.All(await Task.WhenAll(tarefas), n => Assert.Equal(1, n));

        var fechado = DocumentoVisualizado.Abrir(caminho);
        fechado.Dispose();
        fechado.Dispose(); // fechar duas vezes nao quebra
        Assert.Throws<ObjectDisposedException>(() => fechado.Desenhar(0, 1));
    }
}
