using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Spobras.Documentos.Pdf;
using Spobras.Documentos.Planilhas;

namespace Spobras.Documentos.Tests;

/// <summary>
/// "PDF para Excel" com texto corrido (oficio, despacho), tabela sem grade no meio do texto, listas, hifen no fim
/// da linha, assinaturas lado a lado, desenho tecnico, valor escrito por cima do traco da grade e OCR. Tudo com
/// PDFs sinteticos montados aqui.
/// </summary>
public class PdfParaExcelTextoTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-pdftexto-").FullName;

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("SPOBRAS_SAIDA_VISUAL") is { Length: > 0 } saida)
        {
            Directory.CreateDirectory(saida);
            foreach (string f in Directory.GetFiles(_pasta, "*.pdf").Concat(Directory.GetFiles(_pasta, "*.xlsx")))
            {
                File.Copy(f, Path.Combine(saida, Path.GetFileName(f)), overwrite: true);
            }
        }

        Directory.Delete(_pasta, recursive: true);
    }

    private string Em(string nome) => Path.Combine(_pasta, nome);

    // ---------------- Montagem dos PDFs ----------------

    private sealed record Pedaco(string Texto, bool Negrito = false);

    private const double Esquerda = 60, Largura = 475, Centro = 297.5;

    private static XFont Fonte(double tamanho, bool negrito = false) =>
        new(FontesPdf.FamiliaDoRelatorio, tamanho, negrito ? XFontStyleEx.Bold : XFontStyleEx.Regular);

    /// <summary>Escreve um paragrafo quebrando as linhas na largura (como um editor de texto) e devolve o y seguinte.</summary>
    private static double Paragrafo(XGraphics g, double y, double tamanho, IEnumerable<Pedaco> pedacos, double recuo = 0, double x = Esquerda, double largura = Largura)
    {
        double passo = tamanho * 1.3;
        var palavras = pedacos.SelectMany(p => p.Texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => new Pedaco(t, p.Negrito))).ToList();
        double espaco = g.MeasureString("a b", Fonte(tamanho)).Width - g.MeasureString("ab", Fonte(tamanho)).Width;
        double cx = x + recuo;
        bool vazia = true;
        for (int i = 0; i < palavras.Count; i++)
        {
            var p = palavras[i];
            var fonte = Fonte(tamanho, p.Negrito);
            double w = g.MeasureString(p.Texto, fonte).Width;
            if (!vazia && cx + w > x + largura)
            {
                int hifen = p.Texto.IndexOf('-');
                if (hifen > 0 && cx + g.MeasureString(p.Texto[..(hifen + 1)], fonte).Width <= x + largura)
                {
                    g.DrawString(p.Texto[..(hifen + 1)], fonte, XBrushes.Black, cx, y);
                    palavras.Insert(i + 1, p with { Texto = p.Texto[(hifen + 1)..] });
                    y += passo;
                    cx = x;
                    vazia = true;
                    continue;
                }

                y += passo;
                cx = x;
            }

            g.DrawString(p.Texto, fonte, XBrushes.Black, cx, y);
            cx += w + espaco;
            vazia = false;
        }

        return y + passo;
    }

    private static void Centralizado(XGraphics g, double y, string texto, double tamanho, bool negrito = false, XBrush? cor = null)
    {
        var fonte = Fonte(tamanho, negrito);
        g.DrawString(texto, fonte, cor ?? XBrushes.Black, Centro - g.MeasureString(texto, fonte).Width / 2, y);
    }

    private const string Primeiro =
        "Encaminhamos para conhecimento o relatório da vistoria realizada na unidade escolar, com a descrição dos serviços executados no período e as pendências ainda abertas junto à contratada, conforme o cronograma aprovado.";

    private const string Terceiro =
        "Não havendo outras providências a tomar neste momento, retornamos o processo e informamos que a documentação fiscal se encontra em ordem. Observa-se que os prazos foram cumpridos pela contratada até a presente data, sem registro de ocorrências.";

    private string Oficio(string nome)
    {
        FontesPdf.Garantir();
        using var doc = new PdfDocument();
        var p = doc.AddPage();
        using (var g = XGraphics.FromPdfPage(p))
        {
            Centralizado(g, 60, "PREFEITURA EXEMPLO", 11, negrito: true);
            Centralizado(g, 75, "Secretaria de Teste", 11, negrito: true);
            Centralizado(g, 89, "Rua Alfa, 100 - Centro", 9);
            Centralizado(g, 104, "Ofício nº 001/EX/2024", 10, negrito: true);
            g.DrawString("São Paulo, 10 de novembro de 2026.", Fonte(10), XBrushes.Black, Esquerda, 130);
            g.DrawString("Ao Senhor Fulano Exemplo", Fonte(10, true), XBrushes.Black, Esquerda, 165);
            double y = Paragrafo(g, 200, 10, [new(Primeiro)], recuo: 30);
            y = Paragrafo(g, y + 8, 10, [new("O contrato"), new("001/EX/2024", true), new("da EMEF Alfa foi conferido pela fiscalização, que não encontrou divergência entre o que foi medido e o que foi executado nas salas e na cobertura.")]);
            y = Paragrafo(g, y + 8, 10, [new(Terceiro)]);
            g.DrawString("Itens conferidos:", Fonte(10), XBrushes.Black, Esquerda, y + 8);
            y += 8 + 13;
            foreach (string item in new[] { "1. Cobertura metálica.", "2. Pintura das salas.", "• Calhas limpas." })
            {
                g.DrawString(item, Fonte(10), XBrushes.Black, Esquerda + 10, y);
                y += 13;
            }

            y += 40;
            foreach (var (texto, negrito) in new[] { ("Fulano Exemplo", true), ("Engenheiro Civil", false), ("CREA 0000000", false) })
            {
                g.DrawString(texto, Fonte(10, negrito), XBrushes.Black, 300, y);
                y += 13;
            }

            g.DrawString("Ofício 001/EX/2024", Fonte(8), XBrushes.Gray, Esquerda, 800);
            g.DrawString("pág. 1", Fonte(8), XBrushes.Gray, 505, 800);
        }

        // Pagina 2: so o rodape, com um vao no meio (nao pode virar duas colunas).
        var p2 = doc.AddPage();
        using (var g = XGraphics.FromPdfPage(p2))
        {
            g.DrawString("Ofício 001/EX/2024", Fonte(8), XBrushes.Gray, Esquerda, 800);
            g.DrawString("pág. 2", Fonte(8), XBrushes.Gray, 505, 800);
        }

        string caminho = Em(nome);
        doc.Save(caminho);
        return caminho;
    }

    private static List<LinhaTabela> SemEspaco(TabelaLida t) => [.. t.Linhas.Where(l => !l.Espaco)];

    private static string Texto(LinhaTabela l) => string.Join(" | ", l.Textos.Where(x => x.Length > 0));

    // ---------------- Testes ----------------

    [Fact]
    public void Oficio_vira_paragrafos_com_negrito_alinhamento_e_quebra_de_pagina()
    {
        string pdf = Oficio("oficio.pdf");
        string saida = Em("oficio.xlsx");

        var lido = TextoPdf.ParaExcel(pdf, saida);
        var t = lido.Tabela!;

        Assert.Single(t.Larguras); // texto corrido: uma coluna so, com a largura do texto
        Assert.Equal([1, 2], t.PaginasDeTexto);
        var linhas = SemEspaco(t);
        Assert.Equal(
        [
            "PREFEITURA EXEMPLO", "Secretaria de Teste", "Rua Alfa, 100 - Centro", "Ofício nº 001/EX/2024",
            "São Paulo, 10 de novembro de 2026.", "Ao Senhor Fulano Exemplo",
            Primeiro,
            "O contrato 001/EX/2024 da EMEF Alfa foi conferido pela fiscalização, que não encontrou divergência entre o que foi medido e o que foi executado nas salas e na cobertura.",
            Terceiro,
            "Itens conferidos:", "1. Cobertura metálica.", "2. Pintura das salas.", "• Calhas limpas.",
            "Fulano Exemplo", "Engenheiro Civil", "CREA 0000000",
            "Ofício 001/EX/2024 pág. 1", "Ofício 001/EX/2024 pág. 2",
        ], linhas.Select(Texto));

        // Cabecalho em negrito e centralizado; data e assinatura a esquerda (a assinatura comeca junto da linha de cima).
        foreach (int i in new[] { 0, 1, 3 })
        {
            Assert.True(linhas[i].Celulas[0]!.Negrito, linhas[i].Celulas[0]!.Texto);
            Assert.Equal(AlinhamentoCelula.Centro, linhas[i].Celulas[0]!.Alinhamento);
        }

        Assert.Equal(AlinhamentoCelula.Centro, linhas[2].Celulas[0]!.Alinhamento);
        Assert.False(linhas[2].Celulas[0]!.Negrito);
        Assert.Equal(AlinhamentoCelula.Esquerda, linhas[4].Celulas[0]!.Alinhamento);
        Assert.Equal(AlinhamentoCelula.Esquerda, linhas[14].Celulas[0]!.Alinhamento);
        Assert.Equal(AlinhamentoCelula.Esquerda, linhas[15].Celulas[0]!.Alinhamento);

        // Paragrafos: quebram linha na celula, encostados no alto, e o negrito so onde estava.
        var paragrafo = linhas[6].Celulas[0]!;
        Assert.True(paragrafo.Quebrar && paragrafo.Topo);
        Assert.True(linhas[6].Altura >= 3 * 10 * 1.2, $"altura {linhas[6].Altura}");
        var misto = linhas[7].Celulas[0]!;
        Assert.NotNull(misto.Trechos);
        Assert.Equal("001/EX/2024", Assert.Single(misto.Trechos!, x => x.Negrito).Texto);
        Assert.False(misto.Negrito);

        // Pagina nova no PDF, pagina nova na planilha; e espacos maiores viram linha em branco.
        int primeiraDaPagina2 = t.Linhas.ToList().FindIndex(l => l.Pagina == 2);
        Assert.Contains(primeiraDaPagina2, t.QuebrasDePagina);
        Assert.Contains(t.Linhas, l => l.Espaco);
        Assert.DoesNotContain(t.Linhas, l => l.Altura > 409);

        // A planilha abre sem reparo, com quebra de linha, quebra de pagina e o negrito no meio do texto.
        using (var doc = SpreadsheetDocument.Open(saida, false))
        {
            Assert.Empty(new OpenXmlValidator().Validate(doc).Select(e => e.Description));
        }

        XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XDocument planilha, estilos;
        using (var zip = ZipFile.OpenRead(saida))
        {
            using (var f = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
            {
                planilha = XDocument.Load(f);
            }

            using (var f = zip.GetEntry("xl/styles.xml")!.Open())
            {
                estilos = XDocument.Load(f);
            }
        }

        Assert.Equal(t.QuebrasDePagina.Count, planilha.Descendants(s + "rowBreaks").Single().Elements(s + "brk").Count());
        Assert.Contains(planilha.Descendants(s + "r"), r => r.Element(s + "rPr")?.Element(s + "b") is not null && r.Element(s + "t")!.Value == "001/EX/2024");
        Assert.Contains(estilos.Descendants(s + "alignment"), a => (string?)a.Attribute("wrapText") == "1" && (string?)a.Attribute("vertical") == "top");

        using var leitor = new LeitorXlsx(saida);
        var grade = leitor.LerAba(GravadorTabela.NomeDaAba);
        Assert.Contains(grade, l => Equals(l.FirstOrDefault(), Primeiro));
        Assert.Contains(grade, l => l.FirstOrDefault() is string x && x.StartsWith("O contrato 001/EX/2024 da EMEF Alfa", StringComparison.Ordinal));
    }

    [Fact]
    public void Tabela_sem_grade_no_meio_do_texto_continua_tabela_e_o_texto_em_volta_vira_paragrafo()
    {
        FontesPdf.Garantir();
        string pdf = Em("relacao.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage();
            var g = XGraphics.FromPdfPage(p);
            Centralizado(g, 60, "Relação de pagamentos", 12, negrito: true);
            double y = Paragrafo(g, 90, 10, [new("Segue a relação dos pagamentos do mês, com as unidades atendidas e os valores que já foram liquidados pela área financeira, para conferência da fiscalização.")]);
            y += 10;
            void Linha(string a, string b, string c, bool negrito = false)
            {
                var f = Fonte(10, negrito);
                g.DrawString(a, f, XBrushes.Black, Esquerda, y);
                g.DrawString(b, f, XBrushes.Black, 280, y);
                g.DrawString(c, f, XBrushes.Black, new XRect(400, y - 10, 135, 12), XStringFormats.BottomRight);
                y += 14;
            }

            Linha("Unidade", "Data", "Valor", negrito: true);
            Linha("EMEF Alfa", "10/11/2026", "R$ 1.234,56");
            Linha("CEI Beta do", "11/11/2026", "R$ 35.000,00");
            g.DrawString("Jardim Paulista", Fonte(10), XBrushes.Black, Esquerda, y); // nome que quebrou na coluna
            y += 14;
            Linha("EMEI Gama", "12/11/2026", "R$ 10,00");
            Paragrafo(g, y + 20, 9, [new("Valores sujeitos a conferência.")]);
            g.Dispose();
            doc.Save(pdf);
        }

        string saida = Em("relacao.xlsx");
        var t = TextoPdf.ParaExcel(pdf, saida).Tabela!;

        Assert.Equal(3, t.Larguras.Count);
        Assert.Empty(t.PaginasDeTexto);
        var linhas = SemEspaco(t);
        Assert.Equal("Relação de pagamentos", Texto(linhas[0]));
        Assert.True(linhas[0].DeTexto);
        Assert.StartsWith("Segue a relação dos pagamentos do mês", Texto(linhas[1]));
        Assert.EndsWith("para conferência da fiscalização.", Texto(linhas[1])); // as duas linhas num paragrafo so
        Assert.Equal(["Unidade", "Data", "Valor"], linhas[2].Textos);
        Assert.Equal(["Unidade", "Data", "Valor"], t.Linhas[t.LinhaDoCabecalho!.Value].Textos); // filtro e congelar no cabecalho
        Assert.Equal(["EMEF Alfa", "10/11/2026", "R$ 1.234,56"], linhas[3].Textos);
        Assert.False(linhas[5].DeTexto); // "Jardim Paulista": continua na tabela, na coluna do nome
        Assert.Equal("Jardim Paulista", linhas[5].Celulas[0]!.Texto);
        Assert.True(linhas[^1].DeTexto);
        Assert.Equal("Valores sujeitos a conferência.", Texto(linhas[^1]));

        using var leitor = new LeitorXlsx(saida);
        var grade = leitor.LerAba(GravadorTabela.NomeDaAba).Where(l => l.Any(c => c is not null)).ToList();
        Assert.Contains(grade, l => l.Take(3).SequenceEqual(new object?[] { "EMEF Alfa", new DateTime(2026, 11, 10), 1234.56m }));
    }

    [Fact]
    public void Assinaturas_lado_a_lado_ficam_em_colunas_e_o_paragrafo_acima_continua_inteiro()
    {
        FontesPdf.Garantir();
        string pdf = Em("assinaturas.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage();
            var g = XGraphics.FromPdfPage(p);
            Paragrafo(g, 80, 10, [new(Primeiro)]);
            foreach (var (y, a, b) in new[] { (200.0, "Fulano Exemplo", "Ciclano Exemplo"), (213.0, "Fiscal do contrato", "Gestor do contrato") })
            {
                g.DrawString(a, Fonte(10), XBrushes.Black, 80, y);
                g.DrawString(b, Fonte(10), XBrushes.Black, 340, y);
            }

            g.DrawString("Documento de teste", Fonte(8), XBrushes.Black, Esquerda, 800);
            g.DrawString("1/1", Fonte(8), XBrushes.Black, 520, 800);
            g.Dispose();
            doc.Save(pdf);
        }

        var t = TextoPdf.ParaExcel(pdf, Em("assinaturas.xlsx")).Tabela!;
        var linhas = SemEspaco(t);
        Assert.Equal(2, t.Larguras.Count);
        Assert.Equal(Primeiro, Texto(linhas[0]));
        Assert.Equal(["Fulano Exemplo", "Ciclano Exemplo"], linhas[1].Textos);
        Assert.Equal(["Fiscal do contrato", "Gestor do contrato"], linhas[2].Textos);
        Assert.Equal("Documento de teste | 1/1", Texto(linhas[3])); // rodape: texto a esquerda, numero a direita
    }

    [Fact]
    public void Prancha_de_desenho_fica_de_fora_com_aviso_e_pdf_so_de_desenho_e_explicado()
    {
        FontesPdf.Garantir();
        void Prancha(PdfDocument doc)
        {
            var p = doc.AddPage();
            p.Width = XUnit.FromPoint(1684);
            p.Height = XUnit.FromPoint(1191);
            using var g = XGraphics.FromPdfPage(p);
            var caneta = new XPen(XColors.Black, 0.4);
            for (int i = 0; i <= 150; i++)
            {
                g.DrawLine(caneta, 40 + i * 10.5, 40, 40 + i * 10.5, 1150);
            }

            for (int i = 0; i <= 30; i++)
            {
                g.DrawLine(caneta, 40, 40 + i * 37, 1615, 40 + i * 37);
            }

            foreach (var (x, y, texto) in new[] { (200.0, 300.0, "SALA 01"), (600.0, 500.0, "49,00m²"), (900.0, 700.0, "P1"), (1200.0, 900.0, "CORTE AA") })
            {
                g.DrawString(texto, Fonte(9), XBrushes.Black, x, y);
            }
        }

        string misto = Em("misto.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage();
            using (var g = XGraphics.FromPdfPage(p))
            {
                Paragrafo(g, 80, 10, [new(Primeiro)]);
            }

            Prancha(doc);
            doc.Save(misto);
        }

        var t = TextoPdf.ParaExcel(misto, Em("misto.xlsx")).Tabela!;
        Assert.Equal([2], t.PaginasDeDesenho);
        Assert.Equal(Primeiro, Texto(Assert.Single(SemEspaco(t))));
        Assert.Single(t.Larguras);

        string soDesenho = Em("prancha.pdf");
        using (var doc = new PdfDocument())
        {
            Prancha(doc);
            doc.Save(soDesenho);
        }

        var erro = Assert.Throws<PdfInvalidoException>(() => TextoPdf.ParaExcel(soDesenho, Em("prancha.xlsx")));
        Assert.Contains("desenho técnico", erro.Message);
        Assert.False(File.Exists(Em("prancha.xlsx")));
    }

    [Fact]
    public void Valor_escrito_por_cima_do_traco_da_grade_fica_inteiro_na_celula_onde_comeca()
    {
        FontesPdf.Garantir();
        string pdf = Em("gantt.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage();
            var g = XGraphics.FromPdfPage(p);
            double[] xs = [40, 200, 260, 320, 380, 440];
            double[] ys = [100, 120, 140, 160];
            foreach (double x in xs)
            {
                g.DrawRectangle(XBrushes.Black, x, ys[0], 0.5, ys[^1] - ys[0]);
            }

            foreach (double y in ys)
            {
                g.DrawRectangle(XBrushes.Black, xs[0], y, xs[^1] - xs[0], 0.5);
            }

            var f = Fonte(9);
            g.DrawString("Etapa", f, XBrushes.Black, 44, 114);
            g.DrawString("Jan", f, XBrushes.Black, 204, 114);
            g.DrawString("Fev", f, XBrushes.Black, 264, 114);
            g.DrawString("Mar", f, XBrushes.Black, 324, 114);
            g.DrawString("Abr", f, XBrushes.Black, 384, 114);
            g.DrawString("Fundação", f, XBrushes.Black, 44, 134);
            g.DrawString("R$ 12.345.678,90", f, XBrushes.Black, 225, 134); // atravessa o traco de x = 260
            g.DrawString("Cobertura", f, XBrushes.Black, 44, 154);
            g.DrawString("R$ 1.234.567,89", f, XBrushes.Black, 330, 154);
            g.Dispose();
            doc.Save(pdf);
        }

        var t = TextoPdf.ParaExcel(pdf, Em("gantt.xlsx")).Tabela!;
        var fundacao = t.Linhas.Single(l => l.Textos.Contains("Fundação"));
        Assert.Contains("R$ 12.345.678,90", fundacao.Textos);
        Assert.DoesNotContain(fundacao.Textos, x => x is "78,90" or "R$ 12.345.6");
    }

    private sealed class OcrDeOficio : IOcr
    {
        public bool Disponivel => true;
        public string Idioma => "Português (Brasil)";

        // Um paragrafo escaneado em 3 linhas cheias e um titulo centralizado, em pixels (folha de 1240 px de largura).
        public IReadOnlyList<PalavraPosicionada> LerImagem(string imagem)
        {
            var palavras = new List<PalavraPosicionada> { new("TÍTULO", 560, 680, 100, 34) };
            string[][] linhas =
            [
                ["A", "vistoria", "encontrou", "a", "cobertura", "montada", "e", "as", "calhas", "instaladas,", "com"],
                ["pequenos", "ajustes", "de", "acabamento", "ainda", "pendentes", "na", "área", "externa", "da"],
                ["escola."],
            ];
            for (int i = 0; i < linhas.Length; i++)
            {
                double x = 125, y = 220 + i * 46;
                double sobra = i < 2 ? 1115 - 125 - linhas[i].Sum(p => p.Length * 18.0) : 0;
                double vao = i < 2 ? sobra / (linhas[i].Length - 1) : 14;
                foreach (string palavra in linhas[i])
                {
                    double w = palavra.Length * 18.0;
                    palavras.Add(new PalavraPosicionada(palavra, x, x + w, y, 34));
                    x += w + vao;
                }
            }

            return palavras;
        }
    }

    [Fact]
    public void Pagina_escaneada_lida_pelo_ocr_tambem_vira_paragrafo_em_pontos()
    {
        string f = Em("scan.jpg");
        using (var b = new SkiaSharp.SKBitmap(1240, 1754))
        {
            b.Erase(SkiaSharp.SKColors.White);
            using var img = SkiaSharp.SKImage.FromBitmap(b);
            File.WriteAllBytes(f, img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 80).ToArray());
        }

        string pdf = Em("scan.pdf");
        FerramentasPdf.FotosEmPdf([f], pdf);
        var t = TextoPdf.ParaExcel(pdf, Em("scan.xlsx"), ocr: new OcrDeOficio()).Tabela!;

        var linhas = SemEspaco(t);
        Assert.Equal("TÍTULO", Texto(linhas[0]));
        Assert.Equal(AlinhamentoCelula.Centro, linhas[0].Celulas[0]!.Alinhamento);
        Assert.Equal("A vistoria encontrou a cobertura montada e as calhas instaladas, com pequenos ajustes de acabamento ainda pendentes na área externa da escola.", Texto(linhas[1]));
        Assert.All(t.Linhas, l => Assert.InRange(l.Altura, 1, 120)); // em pontos, e nao em pixels do scanner
        Assert.InRange(t.Larguras[0], 200, 600);
    }

    [Fact]
    public void Ligaduras_e_hifen_invisivel_viram_texto_comum()
    {
        Assert.Equal("firmado", TextoPdf.Normalizar("ﬁrmado"));
        Assert.Equal("fluxo, eficaz, affluente, suffix, first", TextoPdf.Normalizar("ﬂuxo, eﬁcaz, aﬄuente, suﬃx, ﬁrﬆ"));
        Assert.Equal("documentação", TextoPdf.Normalizar("documen­tação"));
        Assert.Equal("Sem mudança — nada a fazer.", TextoPdf.Normalizar("Sem mudança — nada a fazer."));
        Assert.Equal("", TextoPdf.Normalizar(null));
    }

    [Fact]
    public void Muitas_paginas_de_texto_e_paragrafo_enorme_sem_passar_da_altura_maxima_do_excel()
    {
        FontesPdf.Garantir();
        int paginas = Environment.GetEnvironmentVariable("SPOBRAS_ESTRESSE") == "1" ? 200 : 30;
        string pdf = Em("longo.pdf");
        string enorme = string.Join(" ", Enumerable.Repeat("Texto corrido de um parecer muito longo, sem nenhuma quebra de paragrafo no meio.", 60));
        using (var doc = new PdfDocument())
        {
            for (int n = 0; n < paginas; n++)
            {
                var p = doc.AddPage();
                using var g = XGraphics.FromPdfPage(p);
                double y = 60;
                for (int k = 0; k < 6; k++)
                {
                    y = Paragrafo(g, y, 10, [new($"Página {n + 1}, parágrafo {k + 1}: " + Primeiro)]) + 8;
                }
            }

            var ultima = doc.AddPage();
            using (var g = XGraphics.FromPdfPage(ultima))
            {
                Paragrafo(g, 50, 9, [new(enorme)]);
            }

            doc.Save(pdf);
        }

        var relogio = Stopwatch.StartNew();
        var t = TextoPdf.ParaExcel(pdf, Em("longo.xlsx")).Tabela!;
        relogio.Stop();

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(paginas), $"{relogio.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(paginas * 6, SemEspaco(t).Count(l => l.Pagina <= paginas));
        Assert.Equal(paginas, t.QuebrasDePagina.Count);
        Assert.All(t.Linhas, l => Assert.InRange(l.Altura, 1, 409));
        var pedacos = SemEspaco(t).Where(l => l.Pagina == paginas + 1).Select(Texto).ToList();
        Assert.True(pedacos.Count >= 2, "paragrafo enorme dividido em pedacos");
        Assert.Equal(enorme, string.Join(" ", pedacos)); // nada se perde na divisao
    }

    [Fact]
    public void Linha_alta_de_foto_na_grade_nao_passa_da_altura_maxima_do_excel()
    {
        var tabela = new TabelaLida([200], [new LinhaTabela(1, 626, [new CelulaTabela("Foto da cobertura")])], 1, [1], [], [], [], null, false);
        string saida = Em("alta.xlsx");
        GravadorTabela.Gravar(tabela, saida);

        using (var doc = SpreadsheetDocument.Open(saida, false))
        {
            Assert.Empty(new OpenXmlValidator().Validate(doc).Select(e => e.Description));
        }

        XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var zip = ZipFile.OpenRead(saida);
        using var f = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        Assert.Equal("409", (string?)XDocument.Load(f).Descendants(s + "row").Single().Attribute("ht"));
    }
}
