using DocumentFormat.OpenXml.Packaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;
using Spobras.Documentos.Pdf;
using Spobras.Testes;

namespace Spobras.Documentos.Tests;

/// <summary>PDF com texto embaralhado (fonte sem tabela de letras): detectar e ler a pagina desenhada pelo OCR.</summary>
public class PdfIlegivelTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-ilegivel-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Em(string nome) => Path.Combine(_pasta, nome);

    /// <summary>
    /// "OCR" que confere a imagem recebida (a pagina desenhada, com tinta onde ha texto) e devolve o formulario em
    /// pixels da imagem (na escala da imagem recebida).
    /// </summary>
    private sealed class OcrDoDesenho : IOcr
    {
        public bool Disponivel => true;
        public string Idioma => "Português (Brasil)";
        public int Leituras { get; private set; }
        public int LarguraDaImagem { get; private set; }

        public IReadOnlyList<PalavraPosicionada> LerImagem(string imagem)
        {
            Leituras++;
            using var bmp = SKBitmap.Decode(imagem);
            LarguraDaImagem = bmp.Width;
            double f = bmp.Width / 595.0;

            // A fonte Type 3 foi desenhada: ha tinta escura onde fica "EMEF Alfa" (x 160, y 120 em pontos).
            bool tinta = false;
            for (int x = (int)(160 * f); x < (int)(220 * f) && !tinta; x++)
            {
                for (int y = (int)(110 * f); y < (int)(122 * f) && !tinta; y++)
                {
                    tinta = bmp.GetPixel(x, y).Red < 100;
                }
            }

            Assert.True(tinta, "a pagina desenhada nao mostra o texto");
            var palavras = new List<PalavraPosicionada>();
            foreach (var (x, y, tamanho, texto) in PdfEmbaralhado.Formulario)
            {
                double esquerda = x;
                foreach (string palavra in texto.Split(' '))
                {
                    double largura = palavra.Length * tamanho * 0.55;
                    palavras.Add(new PalavraPosicionada(palavra, esquerda * f, (esquerda + largura) * f, (y - tamanho) * f, tamanho * f));
                    esquerda += largura + tamanho * 0.3;
                }
            }

            return palavras;
        }
    }

    [Fact]
    public void Detecta_texto_embaralhado_e_nao_confunde_texto_comum()
    {
        Assert.True(LegibilidadePdf.Ilegivel(["O !\"#$ $% M*N*O)+O.P(QQ RS+QQOTUVTWXUXTYUUUZ[UX/T", "4^_47_`7`5 &'()*)+ 4567789:;9<=;>=?@>:>A=BC9"]));
        Assert.False(LegibilidadePdf.Ilegivel(["A vistoria encontrou a cobertura montada e as calhas instaladas, com pequenos ajustes."]));
        Assert.False(LegibilidadePdf.Ilegivel(["Item", "Valor", "R$ 1.234.567,89", "12.365.4028.2.878", "001/EX/2024", "(Mil e Duzentos Reais)", "10%", "R$ 7,89"]));
        Assert.False(LegibilidadePdf.Ilegivel(["#$%&*"])); // pouco texto: nao decide
    }

    [Fact]
    public void Pdf_embaralhado_vai_para_o_excel_pelo_ocr_da_pagina_desenhada()
    {
        string pdf = PdfEmbaralhado.Gravar(Em("nota.pdf"));
        var ocr = new OcrDoDesenho();
        var lido = TextoPdf.ParaExcel(pdf, Em("nota.xlsx"), ocr: ocr);

        Assert.Equal(1, ocr.Leituras);
        Assert.InRange(ocr.LarguraDaImagem, 595 * 4 - 2, 595 * 4 + 2); // 288 dpi
        Assert.Equal([1], lido.LidasPorOcr);
        Assert.Equal([1], lido.Tabela!.PaginasIlegiveis);
        Assert.Contains(lido.Linhas, l => l.Colunas.Contains("EMEF Alfa"));
        Assert.Contains(lido.Linhas, l => l.Colunas.Contains("R$ 1.234,56"));

        // Rotulo, valor e coluna da direita em colunas separadas (nao tudo numa celula).
        var unidade = lido.Linhas.Single(l => l.Colunas.Contains("EMEF Alfa"));
        Assert.Equal(["Unidade:", "EMEF Alfa", "SEC"], unidade.Colunas);

        using var doc = SpreadsheetDocument.Open(Em("nota.xlsx"), false);
        string tudo = string.Join(" ", doc.WorkbookPart!.SharedStringTablePart?.SharedStringTable!.InnerText ?? "",
            doc.WorkbookPart.WorksheetParts.First().Worksheet!.InnerText);
        Assert.Contains("EMEF Alfa", tudo);
        Assert.DoesNotContain("$%", tudo);
    }

    [Fact]
    public void Sem_ocr_o_pdf_embaralhado_avisa_em_vez_de_gravar_lixo()
    {
        string pdf = PdfEmbaralhado.Gravar(Em("nota.pdf"));
        var erro = Assert.Throws<PdfInvalidoException>(() => TextoPdf.ParaExcel(pdf, Em("nota.xlsx")));
        Assert.Contains("não é legível", erro.Message);
        Assert.False(File.Exists(Em("nota.xlsx")));

        var texto = TextoPdf.Extrair(pdf);
        Assert.True(texto.SemTextoNenhum);
        Assert.Equal([1], texto.PaginasSemTexto);
    }

    [Fact]
    public void Extrair_tambem_le_o_pdf_embaralhado_pelo_ocr()
    {
        string pdf = PdfEmbaralhado.Gravar(Em("nota.pdf"));
        var texto = TextoPdf.Extrair(pdf, ocr: new OcrDoDesenho());
        Assert.Equal([1], texto.LidasPorOcr);
        Assert.Contains(texto.Linhas, l => l.Colunas.Contains("001/EX/2024"));
    }

    [Fact]
    public void Pdf_comum_com_ocr_nao_passa_pelo_ocr()
    {
        FontesPdf.Garantir();
        string pdf = Em("comum.pdf");
        using (var doc = new PdfDocument())
        {
            using var g = XGraphics.FromPdfPage(doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 }));
            var f = new XFont(FontesPdf.Familia, 10);
            g.DrawString("Unidade: EMEF Alfa - Contrato 001/EX/2024 - Valor R$ 1.234,56 (Mil Duzentos e Trinta e Quatro Reais)", f, XBrushes.Black, 40, 100);
            g.DrawString("Item #1 e #2: ajustes <urgentes> conforme o e-mail fiscal@exemplo.gov", f, XBrushes.Black, 40, 120);
            g.Dispose();
            doc.Save(pdf);
        }

        var ocr = new OcrDoDesenho();
        var lido = TextoPdf.ParaExcel(pdf, Em("comum.xlsx"), ocr: ocr);
        Assert.Equal(0, ocr.Leituras);
        Assert.Empty(lido.Tabela!.PaginasIlegiveis);
    }
}
