using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Spobras.Core.Base;
using Spobras.Documentos.Planilhas;
using Spobras.Documentos.Relatorio;
using Spobras.Testes;
using UglyToad.PdfPig;

namespace Spobras.Documentos.Tests;

/// <summary>PDF (A4 paisagem) e Excel do relatorio de medicoes, com dados ficticios.</summary>
public sealed class MedicoesExportacaoTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("spobras-medicoes-").FullName;
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 7, 40, 0, TimeSpan.FromHours(-3));
    public void Dispose() => Directory.Delete(_dir, true);

    private static RelatorioMedicoes Relatorio(FiltroMedicoes? filtro = null, ObraLida[]? obras = null, MedicaoLida[]? medicoes = null) =>
        RelatorioMedicoes.Montar(obras ?? MedicoesFicticias.Obras, medicoes ?? MedicoesFicticias.Medicoes,
            filtro ?? new FiltroMedicoes { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);

    private string Pdf(RelatorioMedicoes r, string nome)
    {
        string arquivo = Path.Combine(_dir, nome);
        GeradorMedicoesPdf.Gerar(arquivo, r, Agora, Agora);
        if (Environment.GetEnvironmentVariable("SPOBRAS_MEDICOES_TESTE") is { } destino) File.Copy(arquivo, Path.Combine(destino, nome), true);
        return arquivo;
    }

    private static string Texto(string pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return string.Join("\n", doc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public void Pdf_por_contrato_cabe_em_uma_pagina_paisagem_com_totais()
    {
        string pdf = Pdf(Relatorio(new() { Contratada = MedicoesFicticias.Contratada, Contrato = ["010/EX/2024"] }), "contrato.pdf");
        using (var doc = PdfDocument.Open(pdf))
        {
            Assert.Equal(1, doc.NumberOfPages);
            var pagina = doc.GetPage(1);
            Assert.True(pagina.Width > pagina.Height); // paisagem
        }

        string texto = Texto(pdf);
        foreach (string esperado in new[]
                 {
                     "Relatório de medições", "IDENTIFICAÇÃO", "EXECUÇÃO FINANCEIRA", "SITUAÇÃO POR ESCOLA", "HISTÓRICO DE MEDIÇÕES",
                     "1.478.134,40", "35,14%", "883.474,50", "708.004,50", "175.470,00", "Sem protocolo", "0003C", "Página 1 de 1", "08/12/2026",
                 })
        {
            Assert.Contains(esperado, texto);
        }

        Assert.DoesNotContain("RESUMO POR CONTRATO", texto); // um contrato so: o resumo repetiria o total
        Assert.DoesNotContain("PAGAMENTO EFETUADO", texto);
    }

    [Fact]
    public void Pdf_por_escola_e_da_contratada_inteira()
    {
        string escola = Texto(Pdf(Relatorio(new() { Contratada = MedicoesFicticias.Contratada, Escola = ["EMEF Alfa"] }), "escola.pdf"));
        Assert.Contains("SITUAÇÃO CONTRATUAL", escola);
        Assert.Contains("631.974,50", escola);
        Assert.DoesNotContain("EMEI Beta", escola);

        string tudo = Texto(Pdf(Relatorio(), "contratada.pdf"));
        Assert.Contains("RESUMO POR CONTRATO", tudo);
        Assert.Contains("Vencido há 38 dias", tudo);
        Assert.Contains("2.086.133,72", tudo);
        Assert.Contains("1.077.434,50", tudo);
    }

    [Fact]
    public void Muitas_medicoes_e_nomes_longos_quebram_pagina_com_cabecalho_repetido()
    {
        string longo = "EMEF Professora Exemplo de Nome Muito Comprido da Silva Sauro Junior";
        var obras = new[] { MedicoesFicticias.Obra(1, "010/EX/2024", longo, "3", "LOTE 12", 1_000_000m, 0m, 500_000m, new(2025, 1, 1), new(2027, 1, 1), "VIGENTE") };
        var medicoes = Enumerable.Range(1, 70).Select(i => MedicoesFicticias.M("010/EX/2024", longo, i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            new(2025, 1, 1), new(2025, 1, 31), new(2025, 2, 1), 1_000m, 1_000m, "PAGAMENTO EFETUADO", new(2025, 3, 1))).ToArray();
        string pdf = Pdf(Relatorio(obras: obras, medicoes: medicoes), "longo.pdf");

        using var doc = PdfDocument.Open(pdf);
        Assert.True(doc.NumberOfPages >= 3);
        var ultima = string.Join(" ", doc.GetPage(doc.NumberOfPages).GetWords().Select(w => w.Text));
        Assert.Contains("(CONTINUAÇÃO)", ultima);
        Assert.Contains("Total", ultima);
        Assert.Contains("70.000,00", ultima);
        Assert.Contains($"Página {doc.NumberOfPages} de {doc.NumberOfPages}", ultima);
        Assert.DoesNotContain("Total", string.Join(" ", doc.GetPage(2).GetWords().Select(w => w.Text)).Replace("Total pago", ""));

        // Nada passa da margem direita (nomes longos sao cortados com reticencias).
        Assert.All(doc.GetPages().SelectMany(p => p.Letters), l => Assert.True(l.BoundingBox.Right <= 841.89 - 29));
    }

    [Fact]
    public void Sem_obras_nao_gera_nada()
    {
        string arquivo = Path.Combine(_dir, "vazio.pdf");
        Assert.Throws<InvalidOperationException>(() => GeradorMedicoesPdf.Gerar(arquivo, Relatorio(new() { Contratada = "Ninguém" }), Agora, Agora));
        Assert.False(File.Exists(arquivo));
    }

    [Fact]
    public void Nome_do_arquivo_pelo_recorte()
    {
        var contrato = Relatorio(new() { Contratada = MedicoesFicticias.Contratada, Contrato = ["010/EX/2024"] });
        Assert.Equal("Relatório de medições - Contrato 010-EX-2024 - 2026-12-08.pdf", GeradorMedicoesPdf.Nome(contrato, Agora));
        Assert.Equal("Relatório de medições - Construtora Alfa Ltda - 2026-12-08.xlsx", ExportacaoMedicoes.Nome(Relatorio(), Agora));
    }

    [Fact]
    public void Excel_tem_valores_nativos_formulas_de_soma_e_numero_como_texto()
    {
        string arquivo = Path.Combine(_dir, "medicoes.xlsx");
        ExportacaoMedicoes.Gravar(arquivo, Relatorio(), Agora);
        if (Environment.GetEnvironmentVariable("SPOBRAS_MEDICOES_TESTE") is { } destino) File.Copy(arquivo, Path.Combine(destino, "medicoes.xlsx"), true);
        Assert.Throws<IOException>(() => ExportacaoMedicoes.Gravar(arquivo, Relatorio(), Agora)); // nunca sobrescreve

        using var doc = SpreadsheetDocument.Open(arquivo, false);
        var folha = doc.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        var celulas = folha.Descendants<Cell>().ToDictionary(c => c.CellReference!.Value!);
        string TextoDe(string r) => celulas[r].InlineString?.InnerText ?? celulas[r].CellValue?.Text ?? "";

        Assert.Equal("Relatório de medições — Construtora Alfa Ltda", TextoDe("A1"));
        Assert.Equal("Histórico de medições", TextoDe("A3"));
        Assert.Equal("Valor da medição", TextoDe("I4"));
        Assert.Equal("0003C", TextoDe("E11"));
        Assert.Equal(CellValues.InlineString, celulas["E11"].DataType!.Value);
        Assert.Equal("Sem protocolo", TextoDe("H10"));
        Assert.Equal("152554.50", TextoDe("I9"));
        Assert.Equal("Pago", TextoDe("K5"));
        Assert.Equal("SUM(I5:I15)", celulas["I16"].CellFormula!.Text);
        Assert.Equal("SUM(J5:J15)", celulas["J16"].CellFormula!.Text);

        Assert.Equal("Situação contratual", TextoDe("A18"));
        Assert.Equal("G20-H20", celulas["I20"].CellFormula!.Text); // saldo calculado
        Assert.Equal("Vencido há 38 dias", TextoDe("M22"));
        Assert.Equal("SUM(I20:I22)", celulas["I23"].CellFormula!.Text);
        Assert.Equal("Resumo por contrato", TextoDe("A25"));
        Assert.Equal("Total", TextoDe("A29"));

        var setup = folha.Descendants<PageSetup>().Single();
        Assert.Equal(OrientationValues.Landscape, setup.Orientation!.Value);
        Assert.Equal(1u, setup.FitToWidth!.Value);
    }
}
