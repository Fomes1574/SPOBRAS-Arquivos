using System.IO.Compression;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using SkiaSharp;
using Spobras.Core.Relatorio;
using Spobras.Documentos.Imagens;
using Spobras.Documentos.Relatorio;
using UglyToad.PdfPig;

namespace Spobras.Documentos.Tests;

/// <summary>PDF e Excel do Relatorio Simplificado, do periodo e da descricao em topicos. Dados sinteticos.</summary>
public class RelatorioSimplificadoDocumentosTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-simpl-").FullName;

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

    private string Foto(string nome, int largura = 400, int altura = 300)
    {
        string caminho = Path.Combine(_pasta, nome);
        if (File.Exists(caminho))
        {
            return caminho;
        }

        using var bmp = new SKBitmap(largura, altura);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.SteelBlue);
            using var p = new SKPaint { Color = SKColors.Orange };
            c.DrawRect(0, 0, largura / 2f, altura, p);
        }

        using var dados = bmp.Encode(SKEncodedImageFormat.Jpeg, 85);
        File.WriteAllBytes(caminho, dados.ToArray());
        return caminho;
    }

    private const string Whats = "Serviços executados na semana:\n- Limpeza das calhas do bloco A;\n- Troca de 12 lâmpadas do pátio;\n- Pintura do muro da entrada;";

    private static readonly DadosRelatorio Dados = new()
    {
        Unidade = "EMEF Alfa", Contrato = "001/EX/2024", Lote = "12", Contratada = "Construtora Exemplo Ltda.",
        Objeto = "Manutenção predial", Inicio = new DateOnly(2026, 12, 7), Data = new DateOnly(2026, 12, 11),
        Observacoes = Colagem.Montar(Whats).Html,
    };

    private List<FotoRelatorio> Fotos(int n)
    {
        string caminho = Foto("f.jpg");
        var info = Imagens.Fotos.Ler(caminho);
        return [.. Enumerable.Range(1, n).Select(i => new FotoRelatorio(caminho, info.Largura, info.Altura) { Legenda = $"Serviço {i}" })];
    }

    private static List<string> Linhas(UglyToad.PdfPig.Content.Page pagina) =>
        [.. pagina.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom)).OrderByDescending(g => g.Key)
            .Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)))];

    [Fact]
    public void Pdf_do_simplificado_tem_cabecalho_so_na_primeira_topicos_em_linhas_e_rodape_com_periodo()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(50), new OpcoesRelatorio { Tipo = TipoRelatorio.Simplificado, FotosNaPrimeira = 4, FotosPorPagina = 8 }, Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.Equal(7, plano.Paginas.Count); // 4 + 8 x 5 + 6
        string pdf = Path.Combine(_pasta, "simplificado.pdf");
        GeradorRelatorioPdf.Gerar(plano, pdf);
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(7, doc.NumberOfPages);

        var primeira = Linhas(doc.GetPage(1));
        string tudo1 = string.Join("\n", primeira);
        Assert.Contains("RELATÓRIO SIMPLIFICADO", tudo1);
        Assert.Contains("Período: 07/12/2026 a 11/12/2026", tudo1);
        Assert.DoesNotContain("…", tudo1);
        // Cada topico numa linha propria, com o ";" do fim.
        Assert.Contains(primeira, l => l.EndsWith("Limpeza das calhas do bloco A;", StringComparison.Ordinal));
        Assert.Contains(primeira, l => l.EndsWith("Troca de 12 lâmpadas do pátio;", StringComparison.Ordinal));
        Assert.Contains(primeira, l => l.Contains("Serviços executados na semana:", StringComparison.Ordinal) && !l.Contains("Limpeza", StringComparison.Ordinal));

        for (int p = 2; p <= doc.NumberOfPages; p++)
        {
            string texto = string.Join("\n", Linhas(doc.GetPage(p)));
            Assert.DoesNotContain("RELATÓRIO SIMPLIFICADO", texto);
            Assert.DoesNotContain("DESCRIÇÃO", texto);
            Assert.Contains($"Página {p} de 7", texto);
            Assert.Contains("07/12/2026 a 11/12/2026", texto);
            Assert.Contains("EMEF Alfa", texto);
        }
    }

    [Fact]
    public void Pdf_do_fotografico_mostra_a_descricao_em_linhas_em_todas_as_paginas()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(10), new OpcoesRelatorio { Tipo = TipoRelatorio.Fotografico, FotosPorPagina = 4 }, Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        string pdf = Path.Combine(_pasta, "fotografico.pdf");
        GeradorRelatorioPdf.Gerar(plano, pdf);
        using var doc = PdfDocument.Open(pdf);
        foreach (var pagina in doc.GetPages())
        {
            var linhas = Linhas(pagina);
            Assert.Contains(linhas, l => l.Contains("RELATÓRIO FOTOGRÁFICO", StringComparison.Ordinal));
            Assert.Contains(linhas, l => l.EndsWith("Pintura do muro da entrada;", StringComparison.Ordinal));
            Assert.Contains(linhas, l => l.Contains("Período: 07/12/2026 a 11/12/2026", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Pdf_sem_fotos_na_primeira_pagina_e_campo_vazio_nao_aparece()
    {
        var dados = Dados with { Lote = "", Portaria = "", Responsavel = "" };
        var plano = PaginadorRelatorio.Paginar(Fotos(7), new OpcoesRelatorio { Tipo = TipoRelatorio.Simplificado, FotosNaPrimeira = 0, FotosPorPagina = 6, Assinaturas = true, AssinaturaFiscal = "Fiscal Exemplo" }, dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.Empty(plano.Paginas[0].Fotos);
        string pdf = Path.Combine(_pasta, "sem-fotos-na-primeira.pdf");
        GeradorRelatorioPdf.Gerar(plano, pdf);
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(plano.Paginas.Count, doc.NumberOfPages);
        string primeira = string.Join("\n", Linhas(doc.GetPage(1)));
        Assert.DoesNotContain("LOTE", primeira);
        Assert.DoesNotContain("PORTARIA", primeira);
        Assert.DoesNotContain("Serviço 1", primeira);
        Assert.Contains("Fiscal Exemplo", string.Join("\n", Linhas(doc.GetPage(doc.NumberOfPages))));
    }

    [Fact]
    public void Excel_do_simplificado_e_valido_com_descricao_em_topicos_e_cabecalho_uma_vez()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(20), new OpcoesRelatorio { Tipo = TipoRelatorio.Simplificado, FotosNaPrimeira = 4, FotosPorPagina = 6 }, Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        string xlsx = Path.Combine(_pasta, "simplificado.xlsx");
        GeradorRelatorio.Gerar(plano, xlsx);
        using (var doc = SpreadsheetDocument.Open(xlsx, false))
        {
            Assert.Empty(new OpenXmlValidator().Validate(doc).Select(e => e.Description));
        }

        using var zip = ZipFile.OpenRead(xlsx);
        XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XDocument planilha;
        using (var f = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            planilha = XDocument.Load(f);
        }

        var textos = planilha.Descendants(s + "t").Select(t => t.Value).ToList();
        string todos = string.Join("|", textos);
        Assert.Single(textos, t => t == "RELATÓRIO SIMPLIFICADO");
        Assert.Contains("Período: 07/12/2026 a 11/12/2026", todos);
        string corrido = string.Concat(textos);
        Assert.Contains("Limpeza das calhas do bloco A;\n", corrido); // um topico por linha na mesma celula
        Assert.Contains("Serviços executados na semana:\n", corrido);
        Assert.Equal(plano.Paginas.Count - 1, planilha.Descendants(s + "brk").Count());
    }

    [Fact]
    public void Peso_simplificado_com_200_fotos_e_8_por_pagina()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(200), new OpcoesRelatorio { Tipo = TipoRelatorio.Simplificado, FotosNaPrimeira = 6, FotosPorPagina = 8, Assinaturas = true }, Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.Equal(200, plano.TotalDeFotos);
        string pdf = Path.Combine(_pasta, "peso.pdf");
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        GeradorRelatorioPdf.Gerar(plano, pdf);
        string xlsx = Path.Combine(_pasta, "peso.xlsx");
        GeradorRelatorio.Gerar(plano, xlsx);
        Assert.True(relogio.Elapsed < TimeSpan.FromMinutes(2), $"demorou {relogio.Elapsed}");
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(plano.Paginas.Count, doc.NumberOfPages);
        Assert.True(new FileInfo(pdf).Length < 20_000_000);
    }
}
