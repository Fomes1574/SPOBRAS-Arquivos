using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;
using Spobras.Documentos.Pdf;

namespace Spobras.Documentos.Tests;

/// <summary>PDF para Excel: pagina como esta ou so as tabelas, uma aba por pagina, imagens no lugar e area marcada a mao.</summary>
public class PdfParaExcelOpcoesTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-excelopcoes-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Em(string nome) => Path.Combine(_pasta, nome);

    private string Logo()
    {
        string caminho = Em("logo.png");
        using var bmp = new SKBitmap(120, 60);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(200, 30, 30));
            using var pincel = new SKPaint { Color = SKColors.White };
            c.DrawCircle(60, 30, 20, pincel);
        }

        using var arquivo = File.Create(caminho);
        bmp.Encode(arquivo, SKEncodedImageFormat.Png, 100);
        return caminho;
    }

    /// <summary>
    /// Duas paginas. Cada uma: logo no alto a esquerda (40, 40, 80x40), um paragrafo, e uma tabela com grade
    /// (3 colunas x 3 linhas) a partir de y = 300.
    /// </summary>
    private string Oficio()
    {
        FontesPdf.Garantir();
        string logo = Logo();
        var fonte = new XFont(FontesPdf.Familia, 10);
        using var doc = new PdfDocument();
        for (int n = 1; n <= 2; n++)
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using var g = XGraphics.FromPdfPage(p);
            using (var img = XImage.FromFile(logo))
            {
                g.DrawImage(img, 40, 40, 80, 40);
            }

            g.DrawString($"Despacho da pagina {n}: encaminho a medicao para conferencia e providencias.", fonte, XBrushes.Black, 60, 160);
            g.DrawString("Segue a tabela com os valores informados pela fiscalizacao da obra.", fonte, XBrushes.Black, 60, 175);
            double[] xs = [60, 200, 340, 480];
            double[] ys = [300, 320, 340, 360];
            foreach (double x in xs)
            {
                g.DrawLine(XPens.Black, x, ys[0], x, ys[^1]);
            }

            foreach (double y in ys)
            {
                g.DrawLine(XPens.Black, xs[0], y, xs[^1], y);
            }

            string[][] celulas = [["Item", "Escola", "Valor"], [$"{n}.1", "EMEF Alfa", "R$ 1.234,56"], [$"{n}.2", "EMEF Beta", "R$ 7,89"]];
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    g.DrawString(celulas[i][j], fonte, XBrushes.Black, xs[j] + 4, ys[i] + 14);
                }
            }
        }

        string caminho = Em("oficio.pdf");
        doc.Save(caminho);
        return caminho;
    }

    private static List<(string Nome, List<string> Textos, int Imagens)> Abas(string xlsx)
    {
        using var doc = SpreadsheetDocument.Open(xlsx, false);
        var erros = new OpenXmlValidator().Validate(doc).Take(5).Select(e => e.Description).ToList();
        Assert.True(erros.Count == 0, string.Join("\n", erros));
        var wb = doc.WorkbookPart!;
        return [.. wb.Workbook!.Sheets!.Elements<DocumentFormat.OpenXml.Spreadsheet.Sheet>().Select(s =>
        {
            var parte = (WorksheetPart)wb.GetPartById(s.Id!);
            var textos = parte.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(c => c.InnerText).Where(t => t.Length > 0).ToList();
            int imagens = parte.DrawingsPart?.ImageParts.Count() ?? 0;
            return (s.Name!.Value!, textos, imagens);
        })];
    }

    [Fact]
    public void Pagina_como_esta_leva_texto_tabela_e_as_imagens_no_lugar()
    {
        string pdf = Oficio();
        string saida = Em("como-esta.xlsx");
        var lido = TextoPdf.ParaExcel(pdf, saida);

        var abas = Abas(saida);
        var aba = Assert.Single(abas);
        Assert.Equal(GravadorTabela.NomeDaAba, aba.Nome);
        Assert.Contains(aba.Textos, t => t.Contains("Despacho da pagina 1"));
        Assert.Contains(aba.Textos, t => t.Contains("EMEF Alfa"));
        Assert.Equal(2, aba.Imagens);

        // O logo foi recortado no tamanho certo (80 x 40 pontos) e fica antes do despacho.
        var imagem = lido.Tabela!.Imagens[0];
        Assert.Equal(1, imagem.Pagina);
        Assert.InRange(imagem.Esquerda, 39, 41);
        Assert.InRange(imagem.Topo, 39, 41);
        Assert.InRange(imagem.Largura, 79, 81);
        using var png = SKBitmap.Decode(imagem.Png);
        var meio = png.GetPixel(png.Width / 2, png.Height / 2);
        var canto = png.GetPixel(3, 3);
        Assert.True(meio.Red > 230 && meio.Green > 230, $"meio {meio}"); // circulo branco
        Assert.True(canto.Red > 150 && canto.Green < 80, $"canto {canto}"); // fundo vermelho

        using var doc = SpreadsheetDocument.Open(saida, false);
        var parte = doc.WorkbookPart!.WorksheetParts.First();
        var ancora = parte.DrawingsPart!.WorksheetDrawing!.Descendants<DocumentFormat.OpenXml.Drawing.Spreadsheet.OneCellAnchor>().First();
        int linha = int.Parse(ancora.FromMarker!.RowId!.Text);
        var linhas = lido.Tabela.Linhas;
        int doDespacho = linhas.ToList().FindIndex(l => l.Textos.Any(t => t.Contains("Despacho da pagina 1")));
        Assert.True(linha <= doDespacho, $"logo na linha {linha}, despacho na {doDespacho}");
    }

    [Fact]
    public void So_as_tabelas_tira_o_texto_e_leva_para_a_aba_texto_quando_pedido()
    {
        string pdf = Oficio();
        string comAba = Em("so-tabelas.xlsx");
        TextoPdf.ParaExcel(pdf, comAba, opcoes: new OpcoesExcel { SoTabelas = true });
        var abas = Abas(comAba);
        Assert.Equal([GravadorTabela.NomeDaAba, "Texto"], abas.Select(a => a.Nome));
        Assert.DoesNotContain(abas[0].Textos, t => t.Contains("Despacho"));
        Assert.Contains(abas[0].Textos, t => t.Contains("EMEF Beta"));
        Assert.Contains(abas[1].Textos, t => t.Contains("Despacho da pagina 2"));

        string semAba = Em("so-tabelas-sem-texto.xlsx");
        TextoPdf.ParaExcel(pdf, semAba, opcoes: new OpcoesExcel { SoTabelas = true, TextoEmAba = false });
        Assert.Single(Abas(semAba));
    }

    [Fact]
    public void Uma_aba_por_pagina_com_as_imagens_de_cada_pagina()
    {
        string pdf = Oficio();
        string saida = Em("por-pagina.xlsx");
        TextoPdf.ParaExcel(pdf, saida, opcoes: new OpcoesExcel { UmaAbaPorPagina = true });
        var abas = Abas(saida);
        Assert.Equal(["Página 1", "Página 2"], abas.Select(a => a.Nome));
        Assert.Contains(abas[0].Textos, t => t.Contains("1.1"));
        Assert.DoesNotContain(abas[0].Textos, t => t.Contains("2.1"));
        Assert.Contains(abas[1].Textos, t => t.Contains("2.2"));
        Assert.All(abas, a => Assert.Equal(1, a.Imagens));
    }

    [Fact]
    public void Area_marcada_le_so_o_que_esta_dentro()
    {
        string pdf = Oficio();
        string saida = Em("area.xlsx");
        // So a tabela da pagina 2 (de 55,295 ate 485,365).
        var lido = TextoPdf.ParaExcel(pdf, saida, area: new AreaPdf(2, new RetanguloPdf(55, 295, 430, 70)));
        var aba = Assert.Single(Abas(saida));
        Assert.Contains(aba.Textos, t => t.Contains("2.1"));
        Assert.DoesNotContain(aba.Textos, t => t.Contains("Despacho"));
        Assert.DoesNotContain(aba.Textos, t => t.Contains("1.1"));
        Assert.Equal(0, aba.Imagens); // o logo esta fora da area
        Assert.Equal(3, lido.Tabela!.Larguras.Count);
    }

    [Fact]
    public void So_as_tabelas_em_pdf_sem_tabela_avisa()
    {
        FontesPdf.Garantir();
        string pdf = Em("so-texto.pdf");
        using (var doc = new PdfDocument())
        {
            using var g = XGraphics.FromPdfPage(doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 }));
            g.DrawString("Apenas um paragrafo de texto, sem tabela nenhuma.", new XFont(FontesPdf.Familia, 11), XBrushes.Black, 60, 100);
            g.Dispose();
            doc.Save(pdf);
        }

        var erro = Assert.Throws<PdfInvalidoException>(() => TextoPdf.ParaExcel(pdf, Em("x.xlsx"), opcoes: new OpcoesExcel { SoTabelas = true }));
        Assert.Contains("Página como está", erro.Message);
        Assert.False(File.Exists(Em("x.xlsx")));
    }
}
