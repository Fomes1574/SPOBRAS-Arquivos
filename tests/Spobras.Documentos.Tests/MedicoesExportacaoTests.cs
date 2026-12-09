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
                     "Relatório de medições", "IDENTIFICAÇÃO", "EXECUÇÃO FINANCEIRA", "CONTRATO", "MEDIÇÕES",
                     "VALOR TOTAL", "SALDO A PAGAR", "% PAGO", "EM TRÂMITE", "Valor P0", "Aditado", "adit %", "Saldo a pagar", "Em trâmite",
                     "1.570.929,90", "31,07%", "883.474,50", "708.004,50", "175.470,00", "99.470,00", "Análise fiscal", "0003C",
                     "010/EX/2024", "Portaria 3", "Lote 12", "Página 1 de 1", "08/12/2026",
                 })
        {
            Assert.Contains(esperado, texto);
        }

        foreach (string fora in new[] { "RESUMO POR CONTRATO", "PAGAMENTO EFETUADO", "MEDIDO", "Medido", "Sem protocolo", "Subtotal" })
        {
            Assert.DoesNotContain(fora, texto);
        }
    }

    [Fact]
    public void Pdf_por_escola_e_da_contratada_inteira()
    {
        string escola = Texto(Pdf(Relatorio(new() { Contratada = MedicoesFicticias.Contratada, Escola = ["EMEF Alfa"] }), "escola.pdf"));
        Assert.Contains("CONTRATO", escola);
        Assert.Contains("631.974,50", escola);
        Assert.DoesNotContain("EMEI Beta", escola);

        string tudo = Texto(Pdf(Relatorio(), "contratada.pdf"));
        Assert.Contains("CONTRATOS", tudo);
        Assert.Contains("3 e 4", tudo); // portarias da identificacao num campo so
        Assert.Contains("Vencido há 38 dias", tudo);
        Assert.Contains("2.177.969,22", tudo);
        Assert.Contains("216.470,00", tudo);
        Assert.Contains("1.077.434,50", tudo);
        Assert.Contains("—", tudo); // medicao antiga paga sem protocolo
        Assert.DoesNotContain("RESUMO POR CONTRATO", tudo);
    }

    [Fact]
    public void Status_mais_comprido_da_base_cabe_inteiro_na_coluna()
    {
        var medicoes = MedicoesFicticias.Medicoes
            .Select(m => m.Contrato == "027/EX/2024" && m.Numero == "3" ? m with { Status = "CADASTRADO PARA FATURAMENTO" } : m).ToArray();
        string pdf = Pdf(Relatorio(medicoes: medicoes), "status.pdf");
        string texto = Texto(pdf);
        Assert.Contains("CADASTRADO PARA FATURAMENTO", texto);
        Assert.DoesNotContain("…", texto);
    }

    [Fact]
    public void Contrato_com_muitas_escolas_quebra_pagina_sem_perder_o_total()
    {
        var obras = Enumerable.Range(1, 45).Select(i => MedicoesFicticias.Obra(i, "010/EX/2024", $"EMEF Escola {i:00}", "3", "LOTE 12", 100_000m, 0m,
            10_000m, new(2025, 1, 1), new(2027, 1, 1), "VIGENTE")).ToArray();
        string pdf = Pdf(Relatorio(obras: obras, medicoes: []), "muitas-escolas.pdf");
        using var doc = PdfDocument.Open(pdf);
        Assert.True(doc.NumberOfPages >= 2);
        string texto = Texto(pdf);
        Assert.Contains("EMEF Escola 45", texto);
        Assert.Contains("4.500.000,00", texto);
        Assert.DoesNotContain("CONTINUAÇÃO", texto.ToUpperInvariant());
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
        Assert.Contains("MEDIÇÕES", ultima); // so o titulo da secao, sem "(continuação)"
        Assert.DoesNotContain("CONTINUAÇÃO", ultima);
        Assert.Contains("Total", ultima);
        Assert.Contains("70.000,00", ultima);
        Assert.Contains($"Página {doc.NumberOfPages} de {doc.NumberOfPages}", ultima);
        Assert.DoesNotContain("Total", string.Join(" ", doc.GetPage(2).GetWords().Select(w => w.Text)).Replace("Total pago", ""));

        // Nome longo sai inteiro (quebra em linhas, nunca reticencias) e nada passa da margem direita.
        string texto = Texto(pdf);
        Assert.DoesNotContain("…", texto);
        Assert.All(longo.Split(' '), palavra => Assert.Contains(palavra, texto));
        Assert.All(doc.GetPages().SelectMany(p => p.Letters), l => Assert.True(l.BoundingBox.Right <= 841.89 - 29));
    }

    [Fact]
    public void Varios_contratos_com_nomes_longos_saem_inteiros_e_sem_dados_de_contrato_na_identificacao()
    {
        string[] nomes =
        [
            "EMEF - Professora Exemplo de Nome Comprido da Silveira Bueno, Profª", "EMEI - Sebastião Exemplo Sanches Martines, Prof",
            "EMEF - Marechal Exemplo Mascarenhas de Moraes",
        ];
        var obras = nomes.Select((n, i) => MedicoesFicticias.Obra(i + 1, $"0{i + 3}0/EX/2026", n, "3", "LOTE 12", 2_000_000m, 0m, 5_000m,
            new(2026, 5, 1), new(2027, 2, 7), "VIGENTE")).ToArray();
        string pdf = Pdf(Relatorio(obras: obras, medicoes: []), "nomes-longos.pdf");
        string texto = Texto(pdf);
        Assert.DoesNotContain("…", texto);
        Assert.All(nomes.SelectMany(n => n.Split(' ')), palavra => Assert.Contains(palavra, texto));
        // contrato, portaria e lote um embaixo do outro, nada lado a lado
        Assert.Contains("Portaria 3", texto);
        Assert.Contains("Lote 12", texto);
        Assert.DoesNotContain("Portaria 3 ·", texto);
        Assert.DoesNotContain("STATUS DO CONTRATO", texto); // 3 contratos: o status fica so na tabela
        Assert.DoesNotContain("TÉRMINO", texto);
        Assert.Contains("VIGENTE", texto); // status na tabela
        using var doc = PdfDocument.Open(pdf);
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
        var mesclas = folha.Descendants<MergeCell>().Select(m => m.Reference!.Value).ToList();

        // Contratos: escolas agrupadas, contrato mesclado, termino mesclado quando igual
        Assert.Equal("Contratos", TextoDe("A3"));
        Assert.Equal(["Contrato", "Portaria", "Lote", "Escola", "Valor P0", "Aditado", "adit %", "Valor Total", "Pago", "Saldo a pagar", "Em trâmite",
            "Término", "Prazo", "Status do contrato"], "ABCDEFGHIJKLMN".Select(c => TextoDe($"{c}4")));
        Assert.Equal("010/EX/2024", TextoDe("A5"));
        Assert.Equal("3", TextoDe("B5"));
        Assert.Equal("", TextoDe("A6"));
        Assert.Contains("A5:A6", mesclas);
        Assert.Contains("L5:L6", mesclas);
        Assert.Equal("H5-I5", celulas["J5"].CellFormula!.Text); // saldo a pagar calculado
        Assert.Equal("99470", TextoDe("K5"));
        Assert.Equal("Vencido há 38 dias", TextoDe("M7"));
        Assert.Equal("Total", TextoDe("A8"));
        Assert.Equal("SUM(J5:J7)", celulas["J8"].CellFormula!.Text);
        Assert.Equal("SUM(K5:K7)", celulas["K8"].CellFormula!.Text);

        // Historico
        Assert.Equal("Medições", TextoDe("A10"));
        Assert.Equal("Valor da medição", TextoDe("I11"));
        Assert.Equal("0003C", TextoDe("E18"));
        Assert.Equal(CellValues.InlineString, celulas["E18"].DataType!.Value);
        Assert.Equal("Análise fiscal", TextoDe("H17"));
        Assert.Equal("—", TextoDe("H20")); // paga sem protocolo
        Assert.Equal("152554.50", TextoDe("I16"));
        Assert.Equal("Pago", TextoDe("K12"));
        Assert.Equal("SUM(I12:I22)", celulas["I23"].CellFormula!.Text);
        Assert.Equal("SUM(J12:J22)", celulas["J23"].CellFormula!.Text);

        var setup = folha.Descendants<PageSetup>().Single();
        Assert.Equal(OrientationValues.Landscape, setup.Orientation!.Value);
        Assert.Equal(1u, setup.FitToWidth!.Value);
    }
}
