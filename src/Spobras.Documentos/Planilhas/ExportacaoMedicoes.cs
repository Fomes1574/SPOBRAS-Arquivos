using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Spobras.Core;
using Spobras.Core.Base;
using Spobras.Core.Nomes;

namespace Spobras.Documentos.Planilhas;

/// <summary>
/// Excel do relatorio de medicoes (uma aba, paisagem, ajustada a largura): quadro "Contratos" (como o PDF, com o contrato
/// mesclado) e historico. Valores e datas nativos; totais, saldo e percentuais com formula, para conferencia.
/// Numero da medicao fica como texto ("0003C"). Modelo aprovado: docs/interface/MedicoesPdf.dc.html.
/// </summary>
public static class ExportacaoMedicoes
{
    private const uint Titulo = 1, Subtitulo = 2, Secao = 3, Cabecalho = 4, Texto = 5, Dinheiro = 6, DataCelula = 7, Pct = 8,
        TotalTexto = 9, TotalDinheiro = 10, TotalPct = 11, SemProtocolo = 12, PagoVerde = 13, Vencido = 14, Forte = 15, Apagado = 16,
        Mesclada = 17, MescladaData = 18, MescladaVencido = 19;

    public static string Nome(RelatorioMedicoes relatorio, DateTimeOffset agora) =>
        NomeArquivo.Corrigir($"Relatório de medições - {Relatorio.GeradorMedicoesPdf.Limitar(relatorio.Recorte.Replace('/', '-'))} - {HoraDeBrasilia.De(agora):yyyy-MM-dd}.xlsx");

    public static void Gravar(string caminho, RelatorioMedicoes r, DateTimeOffset? leitura)
    {
        if (r.Vazio)
        {
            throw new InvalidOperationException("Nenhuma obra com esses filtros: nada para exportar.");
        }

        if (File.Exists(caminho))
        {
            throw new IOException($"Já existe \"{Path.GetFileName(caminho)}\". Nada foi sobrescrito.");
        }

        string parcial = caminho + ".spobras-parcial";
        try
        {
            using (var doc = SpreadsheetDocument.Create(parcial, SpreadsheetDocumentType.Workbook))
            {
                var livro = doc.AddWorkbookPart();
                livro.Workbook = new Workbook();
                livro.AddNewPart<WorkbookStylesPart>().Stylesheet = Estilos();
                var parte = livro.AddNewPart<WorksheetPart>();
                parte.Worksheet = Folha(r, leitura);
                livro.Workbook.AppendChild(new Sheets()).Append(new Sheet { Id = livro.GetIdOfPart(parte), SheetId = 1, Name = "Medições" });
            }

            File.Move(parcial, caminho, overwrite: false);
        }
        finally
        {
            if (File.Exists(parcial))
            {
                File.Delete(parcial);
            }
        }
    }

    private sealed class Montagem
    {
        public SheetData Dados { get; } = new();
        public List<string> Mesclas { get; } = [];
        public uint Linha { get; private set; }

        public Row Nova(double? altura = null)
        {
            var linha = new Row { RowIndex = ++Linha };
            if (altura is { } a)
            {
                linha.Height = a;
                linha.CustomHeight = true;
            }

            Dados.Append(linha);
            return linha;
        }
    }

    private static string Ref(int coluna, uint linha) => GravadorXlsx.Coluna(coluna) + linha.ToString(CultureInfo.InvariantCulture);

    private static Cell TextoEm(int coluna, uint linha, string texto, uint estilo) =>
        new(new InlineString(new Text(texto) { Space = SpaceProcessingModeValues.Preserve }))
        { CellReference = Ref(coluna, linha), DataType = CellValues.InlineString, StyleIndex = estilo };

    private static Cell NumeroEm(int coluna, uint linha, decimal? valor, uint estilo) => valor is { } v
        ? new Cell(new CellValue(v.ToString(CultureInfo.InvariantCulture))) { CellReference = Ref(coluna, linha), StyleIndex = estilo }
        : new Cell { CellReference = Ref(coluna, linha), StyleIndex = estilo };

    private static Cell DataEm(int coluna, uint linha, DateOnly? data, uint estilo) => data is { } d
        ? NumeroEm(coluna, linha, (decimal)d.ToDateTime(TimeOnly.MinValue).ToOADate(), estilo)
        : TextoEm(coluna, linha, "", estilo);

    private static Cell FormulaEm(int coluna, uint linha, string formula, uint estilo) =>
        new(new CellFormula(formula)) { CellReference = Ref(coluna, linha), StyleIndex = estilo };

    private static void Faixa(Montagem m, string texto, uint estilo, int colunas, double? altura = null)
    {
        var linha = m.Nova(altura);
        linha.Append(TextoEm(0, linha.RowIndex!, texto, estilo));
        for (int c = 1; c < colunas; c++) linha.Append(TextoEm(c, linha.RowIndex!, "", estilo));
        m.Mesclas.Add($"{Ref(0, linha.RowIndex!)}:{Ref(colunas - 1, linha.RowIndex!)}");
    }

    private static void Titulos(Montagem m, IReadOnlyList<string> titulos)
    {
        var linha = m.Nova(30);
        for (int c = 0; c < titulos.Count; c++) linha.Append(TextoEm(c, linha.RowIndex!, titulos[c], Cabecalho));
    }

    private static Worksheet Folha(RelatorioMedicoes r, DateTimeOffset? leitura)
    {
        const int Largura = 14;
        var m = new Montagem();
        Faixa(m, $"Relatório de medições — {r.Contratada}", Titulo, Largura, 24);
        string posicao = leitura is { } l ? "Base lida em " + HoraDeBrasilia.De(l).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
        Faixa(m, string.Join(" · ", new[] { r.Subtitulo, posicao }.Where(p => p.Length > 0)), Subtitulo, Largura);

        // Contratos: escolas agrupadas por contrato (contrato, portaria e lote mesclados; termino, prazo e status tambem, quando iguais)
        Faixa(m, r.Contratos.Count > 1 ? "Contratos" : "Contrato", Secao, Largura);
        Titulos(m, ["Contrato", "Portaria", "Lote", "Escola", "Valor P0", "Aditado", "adit %", "Valor Total", "Pago", "Saldo a pagar", "Em trâmite",
            "Término", "Prazo", "Status do contrato"]);
        uint primeira = m.Linha + 1;
        var grupos = new List<List<SituacaoObra>>();
        foreach (var s in r.Situacao)
        {
            if (grupos.Count > 0 && string.Equals(grupos[^1][0].Contrato, s.Contrato, StringComparison.OrdinalIgnoreCase)) grupos[^1].Add(s);
            else grupos.Add([s]);
        }

        foreach (var grupo in grupos)
        {
            uint topo = m.Linha + 1;
            bool[] iguais =
            [
                grupo.Select(o => o.Termino).Distinct().Count() == 1,
                grupo.Select(o => o.Prazo).Distinct().Count() == 1,
                grupo.Select(o => o.StatusContrato ?? "").Distinct().Count() == 1,
            ];
            for (int i = 0; i < grupo.Count; i++)
            {
                var o = grupo[i];
                var linha = m.Nova();
                uint n = linha.RowIndex!;
                bool cabeca = i == 0;
                linha.Append(
                    TextoEm(0, n, cabeca ? o.Contrato : "", Mesclada), TextoEm(1, n, cabeca ? o.Portaria : "", Mesclada),
                    TextoEm(2, n, cabeca && o.Lote is { } lote ? OpcaoContratoResumo.NomeLote(lote) : "", Mesclada),
                    TextoEm(3, n, o.Escola, Texto), NumeroEm(4, n, o.Original, Dinheiro), NumeroEm(5, n, o.Aditivo, Dinheiro),
                    FormulaEm(6, n, $"IF(N({Ref(4, n)})=0,\"\",{Ref(5, n)}/{Ref(4, n)})", Pct),
                    NumeroEm(7, n, o.Contratado, Dinheiro), NumeroEm(8, n, o.Pago, Dinheiro),
                    o.Contratado is not null && o.Pago is not null ? FormulaEm(9, n, $"{Ref(7, n)}-{Ref(8, n)}", Dinheiro) : TextoEm(9, n, "", Dinheiro),
                    NumeroEm(10, n, o.Tramite, Dinheiro),
                    iguais[0] && !cabeca ? TextoEm(11, n, "", MescladaData) : DataEm(11, n, o.Termino, iguais[0] ? MescladaData : DataCelula),
                    TextoEm(12, n, iguais[1] && !cabeca ? "" : o.Prazo, o.Vencido ? (iguais[1] ? MescladaVencido : Vencido) : iguais[1] ? Mesclada : Texto),
                    TextoEm(13, n, iguais[2] && !cabeca ? "" : o.StatusContrato ?? "", iguais[2] ? Mesclada : Texto));
            }

            if (grupo.Count > 1)
            {
                uint fim = m.Linha;
                foreach (int c in new[] { 0, 1, 2 }) m.Mesclas.Add($"{Ref(c, topo)}:{Ref(c, fim)}");
                for (int c = 0; c < 3; c++)
                {
                    if (iguais[c]) m.Mesclas.Add($"{Ref(11 + c, topo)}:{Ref(11 + c, fim)}");
                }
            }
        }

        uint ultima = m.Linha;
        string Soma(int c) => $"SUM({Ref(c, primeira)}:{Ref(c, ultima)})";
        if (r.Situacao.Count > 1)
        {
            var linhaTotal = m.Nova();
            uint t = linhaTotal.RowIndex!;
            linhaTotal.Append(TextoEm(0, t, "Total", TotalTexto));
            for (int c = 1; c < 4; c++) linhaTotal.Append(TextoEm(c, t, "", TotalTexto));
            m.Mesclas.Add($"{Ref(0, t)}:{Ref(3, t)}");
            linhaTotal.Append(FormulaEm(4, t, Soma(4), TotalDinheiro), FormulaEm(5, t, Soma(5), TotalDinheiro),
                FormulaEm(6, t, $"IF({Ref(4, t)}=0,\"\",{Ref(5, t)}/{Ref(4, t)})", TotalPct), FormulaEm(7, t, Soma(7), TotalDinheiro),
                FormulaEm(8, t, Soma(8), TotalDinheiro), FormulaEm(9, t, Soma(9), TotalDinheiro), FormulaEm(10, t, Soma(10), TotalDinheiro));
            for (int c = 11; c < Largura; c++) linhaTotal.Append(TextoEm(c, t, "", TotalTexto));
        }

        m.Nova();

        // Historico
        Faixa(m, "Histórico de medições", Secao, Largura);
        Titulos(m, ["Portaria", "Contrato", "Lote", "Escola", "Nº med.", "Início", "Fim", "Protocolo", "Valor da medição", "Valor pago", "Status", "Pagamento"]);
        primeira = m.Linha + 1;
        foreach (var h in r.Historico)
        {
            var linha = m.Nova();
            uint n = linha.RowIndex!;
            linha.Append(
                TextoEm(0, n, h.Portaria, Texto), TextoEm(1, n, h.Contrato, Texto), TextoEm(2, n, h.Lote is { } lote ? OpcaoContratoResumo.NomeLote(lote) : "", Texto),
                TextoEm(3, n, h.Escola, Texto), TextoEm(4, n, h.Numero, Texto), DataEm(5, n, h.Inicio, DataCelula), DataEm(6, n, h.Fim, DataCelula),
                h.Protocolo is { } p ? DataEm(7, n, p, DataCelula) : TextoEm(7, n, Relatorio.GeradorMedicoesPdf.TextoProtocolo(h), h.Paga ? Apagado : SemProtocolo),
                NumeroEm(8, n, h.Valor, Dinheiro), NumeroEm(9, n, h.Pago, Dinheiro), TextoEm(10, n, h.Status, h.Paga ? PagoVerde : Forte),
                DataEm(11, n, h.Pagamento, DataCelula));
        }

        ultima = m.Linha;
        var total = m.Nova();
        uint th = total.RowIndex!;
        total.Append(TextoEm(0, th, "Total", TotalTexto));
        for (int c = 1; c < 8; c++) total.Append(TextoEm(c, th, "", TotalTexto));
        m.Mesclas.Add($"{Ref(0, th)}:{Ref(7, th)}");
        total.Append(r.Historico.Count > 0 ? FormulaEm(8, th, $"SUM({Ref(8, primeira)}:{Ref(8, ultima)})", TotalDinheiro) : NumeroEm(8, th, 0, TotalDinheiro),
            r.Historico.Count > 0 ? FormulaEm(9, th, $"SUM({Ref(9, primeira)}:{Ref(9, ultima)})", TotalDinheiro) : NumeroEm(9, th, 0, TotalDinheiro),
            TextoEm(10, th, "", TotalTexto), TextoEm(11, th, "", TotalTexto));

        double larguraStatus = Math.Max(22, r.Historico.Select(h => h.Status.Length).DefaultIfEmpty(0).Max() * 1.15 + 4);
        double[] larguras = [16, 16, 12, 30, 17, 15, 12, 17, 17, 17, larguraStatus, 13, 17, 22];
        var colunas = new Columns();
        for (int c = 0; c < larguras.Length; c++)
        {
            colunas.Append(new Column { Min = (uint)c + 1, Max = (uint)c + 1, Width = larguras[c], CustomWidth = true });
        }

        var folha = new Worksheet(
            new SheetProperties(new PageSetupProperties { FitToPage = true }),
            new SheetViews(new SheetView { WorkbookViewId = 0, ShowGridLines = false }),
            new SheetFormatProperties { DefaultRowHeight = 16 },
            colunas,
            m.Dados);
        var mesclas = new MergeCells();
        foreach (string faixa in m.Mesclas) mesclas.Append(new MergeCell { Reference = faixa });
        folha.Append(mesclas);
        folha.Append(new PageMargins { Left = 0.4, Right = 0.4, Top = 0.5, Bottom = 0.5, Header = 0.3, Footer = 0.3 });
        folha.Append(new PageSetup { Orientation = OrientationValues.Landscape, PaperSize = 9, FitToWidth = 1, FitToHeight = 0 });
        return folha;
    }

    private static Stylesheet Estilos()
    {
        static Font F(string cor = "FF000000", bool forte = false, double tamanho = 11, bool italico = false)
        {
            var f = new Font();
            if (forte) f.Append(new Bold());
            if (italico) f.Append(new Italic());
            f.Append(new FontSize { Val = tamanho }, new Color { Rgb = cor }, new FontName { Val = "Calibri" });
            return f;
        }

        static Fill Solido(string cor) => new(new PatternFill(new ForegroundColor { Rgb = cor }, new BackgroundColor { Indexed = 64 }) { PatternType = PatternValues.Solid });

        static Border Borda(bool topoForte = false) => new(
            new LeftBorder(new Color { Rgb = "FFD4D4D4" }) { Style = BorderStyleValues.Thin },
            new RightBorder(new Color { Rgb = "FFD4D4D4" }) { Style = BorderStyleValues.Thin },
            topoForte ? new TopBorder(new Color { Rgb = "FF1F4E78" }) { Style = BorderStyleValues.Medium } : new TopBorder(new Color { Rgb = "FFD4D4D4" }) { Style = BorderStyleValues.Thin },
            new BottomBorder(new Color { Rgb = "FFD4D4D4" }) { Style = BorderStyleValues.Thin },
            new DiagonalBorder());

        static CellFormat X(uint fonte, uint fundo, uint borda, uint formato = 0, bool esquerda = false, bool quebra = false) => new(
            new Alignment { Horizontal = esquerda ? HorizontalAlignmentValues.Left : HorizontalAlignmentValues.Center, Vertical = VerticalAlignmentValues.Center, WrapText = quebra })
        {
            FontId = fonte, FillId = fundo, BorderId = borda, NumberFormatId = formato, ApplyFont = true, ApplyFill = true, ApplyBorder = true,
            ApplyAlignment = true, ApplyNumberFormat = formato != 0,
        };

        return new Stylesheet(
            new NumberingFormats(
                new NumberingFormat { NumberFormatId = 164, FormatCode = "dd/mm/yyyy" },
                new NumberingFormat { NumberFormatId = 165, FormatCode = "\"R$\" #,##0.00;\"R$\" -#,##0.00" }) { Count = 2 },
            new Fonts(F(), F("FFFFFFFF", true, 14), F("FF444444"), F(forte: true), F("FFFFFFFF", true), F("FF8A4300", true), F("FF166534", true),
                F("FFA1121F", true), F("FF9CA3AF")) { Count = 9 },
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                Solido("FF17365D"), Solido("FFD9EAF7"), Solido("FF1F4E78"), Solido("FFF4F7FB")) { Count = 6 },
            new Borders(new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder()), Borda(), Borda(true)) { Count = 3 },
            new CellStyleFormats(new CellFormat()) { Count = 1 },
            new CellFormats(
                new CellFormat(),
                X(1, 2, 0), // titulo
                X(2, 0, 0), // subtitulo
                X(3, 3, 0, esquerda: true), // secao
                X(4, 4, 1, quebra: true), // cabecalho
                X(0, 0, 1), // texto
                X(0, 0, 1, 165), // dinheiro
                X(0, 0, 1, 164), // data
                X(0, 0, 1, 10), // percentual
                X(3, 3, 2), // total texto
                X(3, 3, 2, 165), // total dinheiro
                X(3, 3, 2, 10), // total percentual
                X(5, 0, 1), // sem protocolo
                X(6, 0, 1), // pago
                X(7, 0, 1), // vencido
                X(3, 0, 1), // forte
                X(8, 0, 1), // protocolo vazio de medicao paga ("—")
                X(0, 5, 1, quebra: true), // celula mesclada do contrato
                X(0, 5, 1, 164), // termino mesclado
                X(7, 5, 1, quebra: true)) // prazo vencido mesclado
            { Count = 20 });
    }
}
