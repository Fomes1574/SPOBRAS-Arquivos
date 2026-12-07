using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Spobras.Documentos.Pdf;

namespace Spobras.Documentos.Tests;

/// <summary>
/// Formulario (nota, requisicao): rotulo e valor com espaco largo, mas cada secao poe o valor num lugar. Cada trecho
/// vai para a coluna onde comeca, igual em todas as paginas.
/// </summary>
public class PdfFormularioTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-formulario-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Nota(int paginas)
    {
        FontesPdf.Garantir();
        var f = new XFont(FontesPdf.Familia, 9);
        var titulo = new XFont(FontesPdf.Familia, 10, XFontStyleEx.Italic);
        string caminho = Path.Combine(_pasta, "nota.pdf");
        using var doc = new PdfDocument();
        for (int n = 1; n <= paginas; n++)
        {
            using var g = XGraphics.FromPdfPage(doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 }));
            g.DrawString("Identificação da Unidade", titulo, XBrushes.Black, 40, 100);
            g.DrawString("Órgão:", f, XBrushes.Black, 40, 120);
            g.DrawString($"0{n}.00 - Secretaria Alfa", f, XBrushes.Black, 100, 120);
            g.DrawString("SEC", f, XBrushes.Black, 470, 120);
            g.DrawString("Unidade:", f, XBrushes.Black, 40, 134);
            g.DrawString($"0{n}.10 - Gabinete Beta", f, XBrushes.Black, 100, 134);
            g.DrawString("SEC-GAB", f, XBrushes.Black, 470, 134);
            g.DrawString("Identificação da Dotação", titulo, XBrushes.Black, 40, 160);
            g.DrawString("Programática:", f, XBrushes.Black, 40, 180);
            g.DrawString("12.345.6789.1.001", f, XBrushes.Black, 190, 180);
            g.DrawString("-Manutenção de Unidades Escolares", f, XBrushes.Black, 315, 180);
            g.DrawString("Despesa:", f, XBrushes.Black, 40, 194);
            g.DrawString("9.9.99.99.00", f, XBrushes.Black, 190, 194);
            g.DrawString("-Outros Serviços", f, XBrushes.Black, 315, 194);
            g.DrawString("Especificação", titulo, XBrushes.Black, 40, 220);
            g.DrawString("Histórico da Reserva:", f, XBrushes.Black, 40, 240);
            g.DrawString("Manutenção da EMEF Alfa", f, XBrushes.Black, 285, 240);
            g.DrawString("Valor da Reserva:", f, XBrushes.Black, 40, 254);
            g.DrawString($"R$ {n}.234,56", f, XBrushes.Black, 280, 254);
            g.DrawString("(Mil Duzentos e Trinta e Quatro Reais)", f, XBrushes.Black, 415, 254);
        }

        doc.Save(caminho);
        return caminho;
    }

    [Fact]
    public void Rotulo_valor_e_descricao_vao_para_colunas_separadas_e_iguais_em_todas_as_paginas()
    {
        var t = TextoPdf.ParaExcel(Nota(2), Path.Combine(_pasta, "nota.xlsx")).Tabela!;
        LinhaTabela Linha(int pagina, string texto) => t.Linhas.First(l => l.Pagina == pagina && l.Textos.Contains(texto));
        int Coluna(LinhaTabela l, string texto) => l.Celulas.ToList().FindIndex(c => c?.Texto == texto);

        var orgao = Linha(1, "Órgão:");
        Assert.Equal(["Órgão:", "01.00 - Secretaria Alfa", "SEC"], orgao.Textos.Where(x => x.Length > 0));
        var programatica = Linha(1, "Programática:");
        Assert.Equal(["Programática:", "12.345.6789.1.001", "-Manutenção de Unidades Escolares"], programatica.Textos.Where(x => x.Length > 0));
        Assert.Contains(Linha(1, "Valor da Reserva:").Textos, x => x.Contains("1.234,56"));

        // Mesma informacao, mesma coluna: na pagina 2 tambem, e o valor da secao de baixo fica em outra coluna.
        Assert.Equal(Coluna(orgao, "SEC"), Coluna(Linha(2, "Órgão:"), "SEC"));
        Assert.Equal(Coluna(programatica, "12.345.6789.1.001"), Coluna(Linha(2, "Programática:"), "12.345.6789.1.001"));
        Assert.NotEqual(Coluna(orgao, "01.00 - Secretaria Alfa"), Coluna(programatica, "12.345.6789.1.001"));

        // O trecho ocupa as colunas ate o proximo (mescla), sem sobrar celula escondida.
        int inicio = Coluna(orgao, "01.00 - Secretaria Alfa");
        Assert.Equal(Coluna(orgao, "SEC") - inicio, orgao.Celulas[inicio]!.Colunas);
        Assert.Null(orgao.Celulas[inicio + 1]);
    }

    [Fact]
    public void Tabela_alinhada_comum_continua_do_jeito_de_sempre()
    {
        FontesPdf.Garantir();
        string pdf = Path.Combine(_pasta, "tabela.pdf");
        var f = new XFont(FontesPdf.Familia, 10);
        using (var doc = new PdfDocument())
        {
            using var g = XGraphics.FromPdfPage(doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 }));
            string[][] linhas = [["Item", "Escola", "Valor"], ["1", "EMEF Alfa", "R$ 1.234,56"], ["2", "EMEF Beta", "R$ 7,89"], ["3", "EMEI Gama", "R$ 10,00"]];
            for (int i = 0; i < linhas.Length; i++)
            {
                g.DrawString(linhas[i][0], f, XBrushes.Black, 60, 100 + i * 16);
                g.DrawString(linhas[i][1], f, XBrushes.Black, 140, 100 + i * 16);
                g.DrawString(linhas[i][2], f, XBrushes.Black, 360, 100 + i * 16);
            }

            g.Dispose();
            doc.Save(pdf);
        }

        var t = TextoPdf.ParaExcel(pdf, Path.Combine(_pasta, "tabela.xlsx")).Tabela!;
        Assert.Equal(3, t.Larguras.Count);
        Assert.Equal(["2", "EMEF Beta", "R$ 7,89"], t.Linhas.Single(l => l.Textos.Contains("EMEF Beta")).Textos);
    }
}
