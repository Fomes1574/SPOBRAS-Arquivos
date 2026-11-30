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

/// <summary>PDF e Excel do modelo "Ficha da obra + fotos", com itens, faixas e observacoes formatadas. Dados sinteticos.</summary>
public class RelatorioFichaDocumentosTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-ficha-").FullName;

    public void Dispose()
    {
        // Com SPOBRAS_SAIDA_VISUAL definida, guarda os arquivos para conferencia visual.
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

    private string Foto(string nome, int largura, int altura, SKEncodedImageFormat formato = SKEncodedImageFormat.Jpeg)
    {
        using var bmp = new SKBitmap(largura, altura);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.SteelBlue);
            using var p = new SKPaint { Color = SKColors.Orange };
            c.DrawRect(0, 0, largura / 2f, altura, p);
        }

        string caminho = Path.Combine(_pasta, nome);
        using var dados = bmp.Encode(formato, 90);
        File.WriteAllBytes(caminho, dados.ToArray());
        return caminho;
    }

    private static readonly ItemRelatorio Equipamentos = new("Instalação de equipamentos") { Local = "Sala multiuso", Inicio = new DateOnly(2026, 11, 3), Fim = new DateOnly(2026, 11, 21), Descricao = "Fixação dos suportes na laje." };
    private static readonly ItemRelatorio Cobertura = new("Cobertura metálica");

    private (PlanoRelatorio Plano, List<FotoRelatorio> Fotos, DadosRelatorio Dados) Montar(OpcoesRelatorio opcoes, bool comAbertura = true, string? observacoes = null)
    {
        var fotos = Enumerable.Range(1, 9).Select(n =>
        {
            string caminho = Foto($"f{n}.jpg", n % 3 == 0 ? 300 : 400, n % 3 == 0 ? 400 : 300);
            var info = Fotos.Ler(caminho);
            return new FotoRelatorio(caminho, info.Largura, info.Altura) { Legenda = n == 4 ? "" : $"Serviço {n}", Item = n % 3 == 0 ? null : n < 5 ? Equipamentos : Cobertura };
        }).ToList();
        var dados = new DadosRelatorio
        {
            Unidade = "EMEF Alfa", Contrato = "001/EX/2024", Lote = "12", Contratada = "Construtora Exemplo Ltda.", Data = new DateOnly(2026, 11, 21),
            Objeto = "Ampliação: sala multiuso", Itens = [Equipamentos, Cobertura],
            Observacoes = observacoes ?? "<p>Vistoria com o <b>encarregado</b> e <i>fiscal</i>.</p><ul><li>Cobertura montada.</li></ul><ol><li>Conferir as calhas.</li></ol>",
            Abertura = comAbertura ? new FotoRelatorio(Foto("placa.jpg", 400, 300), 400, 300) : null, LegendaDaAbertura = comAbertura ? "Placa da obra" : "",
        };
        return (PaginadorRelatorio.Paginar(fotos, opcoes, dados), fotos, dados);
    }

    [Fact]
    public void Pdf_da_ficha_tem_titulo_escola_observacoes_itens_e_fotos_sem_numero()
    {
        var (plano, _, _) = Montar(new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 4 });
        Assert.True(plano.PodeGerar);
        string pdf = Path.Combine(_pasta, "ficha.pdf");
        GeradorRelatorioPdf.Gerar(plano, pdf, Foto("logo.png", 195, 138, SKEncodedImageFormat.Png));
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(plano.Paginas.Count, doc.NumberOfPages);
        string ficha = string.Join(" ", doc.GetPage(1).GetWords().Select(w => w.Text));
        foreach (string esperado in new[] { "Relatório", "Vistoria", "EMEF", "Alfa", "Observações", "encarregado", "Itens", "multiuso", "Placa", "21/11/2026" })
        {
            Assert.Contains(esperado, ficha);
        }

        Assert.DoesNotContain("UNIDADE EDUCACIONAL", ficha);
        Assert.DoesNotContain("Fotos gerais", ficha);
        Assert.Equal(2, doc.GetPage(1).GetImages().Count()); // logo e placa

        string fotos = string.Join(" ", doc.GetPages().Skip(1).SelectMany(p => p.GetWords()).Select(w => w.Text));
        Assert.Contains("fotográfico", fotos);
        Assert.Contains("Serviço 1", fotos);
        Assert.Contains("Instalação de equipamentos · Sala multiuso", fotos);
        Assert.DoesNotContain("Foto 0", fotos); // sem numero no papel
        Assert.Contains("EMEF Alfa · 21/11/2026", fotos); // rodape
    }

    [Fact]
    public void Excel_da_ficha_e_valido_e_tem_as_mesmas_paginas()
    {
        foreach (bool faixa in new[] { false, true })
        {
            foreach (bool abertura in new[] { true, false })
            {
                var (plano, _, _) = Montar(new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 4, FaixaDeItem = faixa, Modo = ModoLegenda.DescricaoServico }, abertura);
                string xlsx = Path.Combine(_pasta, $"ficha-{faixa}-{abertura}.xlsx");
                GeradorRelatorio.Gerar(plano, xlsx, Foto("logo2.png", 195, 138, SKEncodedImageFormat.Png));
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

                string textos = string.Join("|", planilha.Descendants(s + "t").Select(t => t.Value));
                Assert.Contains("Relatório de Vistoria", textos);
                Assert.Contains("Observações da vistoria", textos);
                Assert.Contains("encarregado", textos);
                Assert.Contains("Relatório fotográfico", textos);
                Assert.DoesNotContain("Foto 0", textos);
                Assert.Equal(abertura, textos.Contains("Placa da obra", StringComparison.Ordinal));
                if (faixa)
                {
                    Assert.Contains("Cobertura metálica", textos);
                    Assert.DoesNotContain("Instalação de equipamentos · Sala multiuso", textos); // com a faixa, o item nao se repete na foto
                }
                else
                {
                    Assert.Contains("Instalação de equipamentos · Sala multiuso", textos);
                }

                Assert.Contains(planilha.Descendants(s + "i"), _ => true); // italico guardado
                int quebras = planilha.Descendants(s + "brk").Count();
                Assert.Equal(plano.Paginas.Count - 1, quebras);
                // As mesclas nunca se cruzam (arquivo que o Excel abre sem reparo).
                var mesclas = planilha.Descendants(s + "mergeCell").Select(m => m.Attribute("ref")!.Value).ToList();
                Assert.Equal(mesclas.Count, mesclas.Distinct().Count());
                var celulas = new HashSet<string>();
                foreach (string mescla in mesclas)
                {
                    foreach (string celula in Celulas(mescla))
                    {
                        Assert.True(celulas.Add(celula), $"mescla {mescla} cruza com outra");
                    }
                }
            }
        }
    }

    [Fact]
    public void Coluna_sem_dado_some_da_tabela_de_itens_no_pdf_e_no_excel()
    {
        var lona = new ItemRelatorio("Lona") { Local = "Externo" }; // sem periodo, como no relatorio real que o usuario mandou
        foreach (var itens in new[] { new[] { lona }, new[] { new ItemRelatorio("Lona") } })
        {
            var (_, fotos, dados) = Montar(new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 4 }, comAbertura: false);
            var plano = PaginadorRelatorio.Paginar([.. fotos.Select(f => f with { Item = null })], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 4 }, dados with { Itens = itens });
            bool comLocal = itens[0].Local.Length > 0;
            string pdf = Path.Combine(_pasta, $"itens-{comLocal}.pdf");
            GeradorRelatorioPdf.Gerar(plano, pdf);
            using (var doc = PdfDocument.Open(pdf))
            {
                string ficha = string.Join(" ", doc.GetPage(1).GetWords().Select(w => w.Text));
                Assert.Contains("Lona", ficha);
                Assert.DoesNotContain("PERÍODO", ficha);
                Assert.Equal(comLocal, ficha.Contains("LOCAL", StringComparison.Ordinal));
            }

            string xlsx = Path.Combine(_pasta, $"itens-{comLocal}.xlsx");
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

            string textos = string.Join("|", planilha.Descendants(s + "t").Select(t => t.Value));
            Assert.Contains("Lona", textos);
            Assert.DoesNotContain("PERÍODO", textos);
            Assert.Equal(comLocal, textos.Contains("LOCAL", StringComparison.Ordinal));
            var celulas = new HashSet<string>();
            foreach (string mescla in planilha.Descendants(s + "mergeCell").Select(m => m.Attribute("ref")!.Value))
            {
                foreach (string celula in Celulas(mescla))
                {
                    Assert.True(celulas.Add(celula), $"mescla {mescla} cruza com outra");
                }
            }
        }
    }

    [Fact]
    public void Ficha_longa_continua_e_gera_nos_dois_formatos()
    {
        string longo = string.Concat(Enumerable.Range(1, 70).Select(i => $"<p>Parágrafo {i}: <b>serviço</b> conferido, <span class=\"t-maior\">sem pendências</span>.</p>"));
        var (plano, _, _) = Montar(new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 6, Assinaturas = true, AssinaturaFiscal = "Fulano" }, observacoes: longo);
        Assert.True(plano.Paginas.Count(p => p.DaFicha) >= 2);
        string pdf = Path.Combine(_pasta, "longa.pdf");
        GeradorRelatorioPdf.Gerar(plano, pdf);
        using (var doc = PdfDocument.Open(pdf))
        {
            Assert.Equal(plano.Paginas.Count, doc.NumberOfPages);
            Assert.Contains("continuação", string.Join(" ", doc.GetPage(2).GetWords().Select(w => w.Text)));
            Assert.Contains("Parágrafo 70", string.Join(" ", doc.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)));
        }

        string xlsx = Path.Combine(_pasta, "longa.xlsx");
        GeradorRelatorio.Gerar(plano, xlsx);
        using var x = SpreadsheetDocument.Open(xlsx, false);
        Assert.Empty(new OpenXmlValidator().Validate(x).Select(e => e.Description));
    }

    private static IEnumerable<string> Celulas(string intervalo)
    {
        var partes = intervalo.Split(':');
        (int Col, int Lin) Ler(string r)
        {
            int col = 0, i = 0;
            while (char.IsLetter(r[i]))
            {
                col = col * 26 + (r[i++] - 'A' + 1);
            }

            return (col, int.Parse(r[i..], System.Globalization.CultureInfo.InvariantCulture));
        }

        var a = Ler(partes[0]);
        var b = Ler(partes[^1]);
        for (int l = a.Lin; l <= b.Lin; l++)
        {
            for (int c = a.Col; c <= b.Col; c++)
            {
                yield return $"{c}:{l}";
            }
        }
    }
}
