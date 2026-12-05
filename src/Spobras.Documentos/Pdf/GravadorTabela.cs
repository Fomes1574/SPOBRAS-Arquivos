using System.Globalization;
using System.Security;
using System.Text;
using DocumentFormat.OpenXml.Packaging;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Grava a tabela lida do PDF numa planilha parecida com o PDF: mesmas colunas e larguras, alturas de linha,
/// mesclas, negrito, tamanho e cor da letra, fundos, grade e alinhamento. Valores em reais viram numero em
/// formato contabil, datas viram data; codigos, SEI e dotacoes ficam como texto (nao perdem zeros nem digitos).
/// Texto corrido (pagina de oficio, despacho) sai em paragrafos com quebra de linha, negrito so onde havia, e a
/// planilha quebra a pagina onde o PDF quebrava. Sem colunas de pagina e linha, sem logo e sem aba extra.
/// </summary>
/// <summary>Como o PDF vira planilha (escolha na tela PDF para Excel).</summary>
public sealed record OpcoesExcel
{
    /// <summary>Falso (padrao): a pagina como esta, texto em paragrafos e tabelas em colunas. Verdadeiro: so as tabelas.</summary>
    public bool SoTabelas { get; init; }

    /// <summary>Com <see cref="SoTabelas"/>: o texto em volta vai para a aba "Texto" (senao fica de fora).</summary>
    public bool TextoEmAba { get; init; } = true;

    /// <summary>Uma aba por pagina do PDF (senao, tudo numa aba).</summary>
    public bool UmaAbaPorPagina { get; init; }
}

public static class GravadorTabela
{
    public const string NomeDaAba = "Tabela";

    private const int FmtContabil = 164, FmtNumero = 165, FmtData = 166, FmtTexto = 49;

    private sealed record Estilo(bool Negrito, double Fonte, string? Cor, string? Fundo, AlinhamentoCelula? Alinhamento, bool Borda, int Formato, bool Quebra, bool Topo = false);

    public static void Gravar(TabelaLida tabela, string caminho, OpcoesExcel? opcoes = null)
    {
        var abas = Abas(tabela, opcoes ?? new OpcoesExcel());
        if (File.Exists(caminho))
        {
            throw new IOException($"Já existe \"{Path.GetFileName(caminho)}\". Nada foi sobrescrito.");
        }

        string? pasta = Path.GetDirectoryName(caminho);
        if (!string.IsNullOrEmpty(pasta))
        {
            Directory.CreateDirectory(pasta);
        }

        string parcial = caminho + ".spobras-parcial";
        try
        {
            Escrever(abas, parcial);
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

    private sealed record Aba(string Nome, TabelaLida Tabela, IReadOnlyList<ImagemPdf> Imagens);

    /// <summary>Divide a tabela lida nas abas pedidas: tudo numa aba ou uma por pagina; so as tabelas, com ou sem a aba "Texto".</summary>
    private static List<Aba> Abas(TabelaLida tabela, OpcoesExcel opcoes)
    {
        var linhas = tabela.Linhas.ToList();
        var texto = new List<LinhaTabela>();
        if (opcoes.SoTabelas)
        {
            texto = [.. linhas.Where(l => l.DeTexto && !l.Espaco && !l.Vazia)];
            linhas = [.. linhas.Where(l => !l.DeTexto)];
            if (linhas.All(l => l.Vazia))
            {
                throw new PdfInvalidoException("Não há tabela neste PDF, só texto. Use “Página como está” para levar o texto para a planilha.");
            }
        }

        LinhaTabela? cabecalho = tabela.LinhaDoCabecalho is { } c && c < tabela.Linhas.Count ? tabela.Linhas[c] : null;
        TabelaLida Parte(List<LinhaTabela> suas, bool quebrar)
        {
            int indice = cabecalho is null ? -1 : suas.IndexOf(cabecalho);
            var quebras = new List<int>();
            for (int i = 1; quebrar && i < suas.Count; i++)
            {
                if (suas[i].Pagina != suas[i - 1].Pagina)
                {
                    quebras.Add(i);
                }
            }

            return tabela with { Linhas = suas, LinhaDoCabecalho = indice >= 0 ? indice : null, QuebrasDePagina = quebras };
        }

        var abas = new List<Aba>();
        if (opcoes.UmaAbaPorPagina)
        {
            foreach (var grupo in linhas.GroupBy(l => l.Pagina).Where(g => g.Any(l => !l.Vazia)))
            {
                abas.Add(new Aba($"Página {grupo.Key}", Parte([.. grupo], false), [.. tabela.Imagens.Where(i => i.Pagina == grupo.Key)]));
            }
        }
        else
        {
            var parte = opcoes.SoTabelas ? Parte(linhas, true) : tabela;
            abas.Add(new Aba(NomeDaAba, parte, tabela.Imagens));
        }

        if (opcoes.SoTabelas && opcoes.TextoEmAba && texto.Count > 0)
        {
            // Uma coluna larga, um paragrafo por linha, sem formatacao de tabela.
            var linhasDeTexto = texto.Select(l => new LinhaTabela(l.Pagina, Math.Min(409, Math.Max(15, l.Altura)),
                [new CelulaTabela(string.Join(" ", l.Textos.Where(t => t.Length > 0))) { Quebrar = true, Topo = true, Negrito = l.Celulas.Any(x => x?.Negrito == true) }])).ToList();
            abas.Add(new Aba("Texto", tabela with { Larguras = [480], Linhas = linhasDeTexto, LinhaDoCabecalho = null, QuebrasDePagina = [] }, []));
        }

        return abas;
    }

    private static void Escrever(List<Aba> abas, string caminho)
    {
        var estilos = new List<Estilo>();
        int IdDoEstilo(Estilo e)
        {
            int i = estilos.IndexOf(e);
            if (i < 0)
            {
                estilos.Add(e);
                i = estilos.Count - 1;
            }

            return i + 1; // 0 e o estilo padrao
        }

        using var doc = SpreadsheetDocument.Create(caminho, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook);
        var pastaDeTrabalho = doc.AddWorkbookPart();
        var folhas = new StringBuilder();
        var filtros = new StringBuilder();
        for (int n = 0; n < abas.Count; n++)
        {
            var aba = abas[n];
            var planilha = pastaDeTrabalho.AddNewPart<WorksheetPart>();
            string? desenho = aba.Imagens.Count > 0 ? Desenho(planilha, aba) : null;
            Gravar(planilha, Planilha(aba.Tabela, IdDoEstilo, desenho));
            folhas.Append(CultureInfo.InvariantCulture, $"""<sheet name="{Xml(aba.Nome)}" sheetId="{n + 1}" r:id="{pastaDeTrabalho.GetIdOfPart(planilha)}"/>""");
            var t = aba.Tabela;
            if (t.LinhaDoCabecalho is { } cf && t.Linhas.Count > cf + 1)
            {
                filtros.Append(CultureInfo.InvariantCulture,
                    $"""<definedName name="_xlnm._FilterDatabase" localSheetId="{n}" hidden="1">'{Xml(aba.Nome)}'!$A${cf + 1}:${Letras(t.Larguras.Count)}${t.Linhas.Count}</definedName>""");
            }
        }

        var parteDosEstilos = pastaDeTrabalho.AddNewPart<WorkbookStylesPart>();
        Gravar(parteDosEstilos, Estilos(estilos));
        string nomes = filtros.Length > 0 ? $"<definedNames>{filtros}</definedNames>" : "";
        Gravar(pastaDeTrabalho, $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>{folhas}</sheets>{nomes}</workbook>""");
    }

    private const long EmuPorPonto = 12700;

    /// <summary>Largura da coluna em pontos, como gravada (mesma conta da planilha).</summary>
    private static double LarguraEmPontos(double larguraPdf) => (Math.Round(Math.Max(larguraPdf, 12) * 96 / 72) + 6) * 72.0 / 96;

    /// <summary>
    /// Poe as imagens no mesmo lugar do PDF: a linha da planilha que comeca logo acima da imagem na mesma pagina, mais
    /// a distancia que falta; na horizontal, a distancia da margem da tabela. Devolve o id da parte de desenho.
    /// </summary>
    private static string Desenho(WorksheetPart planilha, Aba aba)
    {
        var t = aba.Tabela;
        var parte = planilha.AddNewPart<DrawingsPart>();
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        double larguraDaTabela = t.Larguras.Sum(LarguraEmPontos);
        int id = 1;
        foreach (var imagem in aba.Imagens)
        {
            // Linha de partida.
            int linha = -1;
            double resto = 0;
            for (int i = 0; i < t.Linhas.Count; i++)
            {
                var l = t.Linhas[i];
                if (l.Pagina == imagem.Pagina && l.Topo is { } topo && topo <= imagem.Topo + 0.5)
                {
                    linha = i;
                    resto = imagem.Topo - topo;
                }
            }

            if (linha < 0)
            {
                // Nada acima dela nessa pagina: na primeira linha da pagina (ou depois da ultima de antes).
                linha = t.Linhas.ToList().FindIndex(l => l.Pagina >= imagem.Pagina);
                linha = linha < 0 ? t.Linhas.Count : linha;
                resto = 0;
            }

            while (linha < t.Linhas.Count && resto > Math.Clamp(t.Linhas[linha].Altura, 10, 409))
            {
                resto -= Math.Clamp(t.Linhas[linha].Altura, 10, 409);
                linha++;
            }

            // Coluna de partida (a tabela fica centrada na largura da pagina do PDF).
            double x = Math.Max(0, imagem.Esquerda - Math.Max(0, (imagem.LarguraDaPagina - larguraDaTabela) / 2));
            int coluna = 0;
            while (coluna < t.Larguras.Count - 1 && x > LarguraEmPontos(t.Larguras[coluna]))
            {
                x -= LarguraEmPontos(t.Larguras[coluna]);
                coluna++;
            }

            var figura = parte.AddImagePart(ImagePartType.Png);
            using (var fluxo = new MemoryStream(imagem.Png))
            {
                figura.FeedData(fluxo);
            }

            long cx = (long)(imagem.Largura * EmuPorPonto), cy = (long)(imagem.Altura * EmuPorPonto);
            xml.Append(CultureInfo.InvariantCulture,
                $"""<xdr:oneCellAnchor><xdr:from><xdr:col>{coluna}</xdr:col><xdr:colOff>{(long)(x * EmuPorPonto)}</xdr:colOff><xdr:row>{linha}</xdr:row><xdr:rowOff>{(long)(resto * EmuPorPonto)}</xdr:rowOff></xdr:from><xdr:ext cx="{cx}" cy="{cy}"/>"""
                + $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="{id + 1}" name="Imagem {id}"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr>"""
                + $"""<xdr:blipFill><a:blip r:embed="{parte.GetIdOfPart(figura)}"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>"""
                + $"""<xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>""");
            id++;
        }

        xml.Append("</xdr:wsDr>");
        Gravar(parte, xml.ToString());
        return planilha.GetIdOfPart(parte);
    }

    private static string Planilha(TabelaLida tabela, Func<Estilo, int> IdDoEstilo, string? desenho)
    {
        int colunas = tabela.Larguras.Count;
        var xml = new StringBuilder();
        var mesclas = new List<string>();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        xml.Append("""<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>""");
        int? cab = tabela.LinhaDoCabecalho;
        xml.Append(cab is { } c0
            ? string.Create(CultureInfo.InvariantCulture, $"""<sheetViews><sheetView showGridLines="0" workbookViewId="0"><pane ySplit="{c0 + 1}" topLeftCell="A{c0 + 2}" activePane="bottomLeft" state="frozen"/><selection pane="bottomLeft" activeCell="A{c0 + 2}" sqref="A{c0 + 2}"/></sheetView></sheetViews>""")
            : """<sheetViews><sheetView showGridLines="0" workbookViewId="0"/></sheetViews>""");
        xml.Append("""<sheetFormatPr defaultRowHeight="15"/><cols>""");
        for (int j = 0; j < colunas; j++)
        {
            // Largura do PDF (pontos) em pixels, gravada pela conta do Excel; minimo para caber "R$ 0,00".
            int pixels = (int)Math.Round(Math.Max(tabela.Larguras[j], 12) * 96 / 72) + 6;
            xml.Append(CultureInfo.InvariantCulture, $"""<col min="{j + 1}" max="{j + 1}" width="{Math.Truncate(pixels * 256.0 / 7) / 256:0.########}" customWidth="1"/>""");
        }

        xml.Append("</cols><sheetData>");
        for (int i = 0; i < tabela.Linhas.Count; i++)
        {
            var linha = tabela.Linhas[i];
            int r = i + 1;
            bool varias = linha.Celulas.Any(c => c?.Texto.Contains('\n') == true);
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{r}" ht="{Math.Clamp(linha.Altura, 10, 409):0.##}" customHeight="1">""");
            for (int j = 0; j < colunas; j++)
            {
                var celula = linha.Celulas[j];
                if (celula is null)
                {
                    continue;
                }

                var (valor, formato) = Converter(celula.Texto);
                var estilo = new Estilo(celula.Negrito, celula.Fonte, celula.Cor, celula.Fundo,
                    formato is FmtContabil or FmtNumero ? (formato == FmtContabil ? null : AlinhamentoCelula.Direita) : celula.Alinhamento,
                    celula.Borda, formato, varias || celula.Quebrar, celula.Topo);
                int s = IdDoEstilo(estilo);
                string referencia = Ref(r, j + 1);
                switch (valor)
                {
                    case decimal d:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{referencia}" s="{s}"><v>{d}</v></c>""");
                        break;
                    case DateOnly data:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{referencia}" s="{s}"><v>{data.ToDateTime(TimeOnly.MinValue).ToOADate()}</v></c>""");
                        break;
                    case string { Length: > 0 } t when celula.Trechos is { Count: > 1 } trechos:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{referencia}" s="{s}" t="inlineStr"><is>""");
                        foreach (var trecho in trechos.Where(x => x.Texto.Length > 0))
                        {
                            xml.Append(CultureInfo.InvariantCulture,
                                $"""<r><rPr>{(trecho.Negrito ? "<b/>" : "")}<sz val="{Math.Max(6, celula.Fonte):0.#}"/><color rgb="FF{celula.Cor ?? "000000"}"/><rFont val="Calibri"/><family val="2"/></rPr><t xml:space="preserve">{Xml(trecho.Texto)}</t></r>""");
                        }

                        xml.Append("</is></c>");
                        break;
                    case string { Length: > 0 } t:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{referencia}" s="{s}" t="inlineStr"><is><t xml:space="preserve">{Xml(t)}</t></is></c>""");
                        break;
                    default:
                        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{referencia}" s="{s}"/>""");
                        break;
                }

                // Celulas cobertas pela mescla levam a mesma borda e fundo.
                for (int k = 1; k < celula.Colunas && j + k < colunas; k++)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"""<c r="{Ref(r, j + k + 1)}" s="{IdDoEstilo(estilo with { Formato = FmtTexto })}"/>""");
                }

                if (celula.Colunas > 1)
                {
                    mesclas.Add($"{referencia}:{Ref(r, Math.Min(colunas, j + celula.Colunas))}");
                }
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        if (cab is { } c && tabela.Linhas.Count > c + 1)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<autoFilter ref="A{c + 1}:{Letras(colunas)}{tabela.Linhas.Count}"/>""");
        }

        if (mesclas.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{mesclas.Count}">""");
            foreach (string m in mesclas)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{m}"/>""");
            }

            xml.Append("</mergeCells>");
        }

        xml.Append("""<printOptions horizontalCentered="1"/><pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<pageSetup paperSize="9" orientation="{(tabela.Paisagem ? "landscape" : "portrait")}" fitToWidth="1" fitToHeight="0"/>""");
        var quebras = tabela.QuebrasDePagina.Where(q => q > 0 && q < tabela.Linhas.Count).Distinct().Order().ToList();
        if (quebras.Count > 0)
        {
            // brk id = ultima linha da pagina (a quebra fica embaixo dela).
            xml.Append(CultureInfo.InvariantCulture, $"""<rowBreaks count="{quebras.Count}" manualBreakCount="{quebras.Count}">""");
            foreach (int q in quebras)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<brk id="{q}" max="16383" man="1"/>""");
            }

            xml.Append("</rowBreaks>");
        }

        // Codigos (NE, SEI, codigo da escola) sao texto de proposito: sem o aviso verde de "numero como texto".
        xml.Append(CultureInfo.InvariantCulture, $"""<ignoredErrors><ignoredError sqref="A1:{Letras(Math.Max(1, colunas))}{Math.Max(1, tabela.Linhas.Count)}" numberStoredAsText="1"/></ignoredErrors>""");
        if (desenho is not null)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<drawing r:id="{desenho}"/>""");
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>Valor e formato: "R$ 1.234,56" contabil; "1.234,56" numero; "10/11/2026" data; o resto texto.</summary>
    private static (object Valor, int Formato) Converter(string texto) => TextoPdf.Valor(texto) switch
    {
        decimal d => (d, texto.TrimStart('-').StartsWith("R$", StringComparison.Ordinal) ? FmtContabil : FmtNumero),
        DateOnly data => (data, FmtData),
        var t => (t, FmtTexto),
    };

    private static string Estilos(List<Estilo> estilos)
    {
        var fontes = new List<string> { """<font><sz val="11"/><color rgb="FF000000"/><name val="Calibri"/><family val="2"/></font>""" };
        var fundos = new List<string> { """<fill><patternFill patternType="none"/></fill>""", """<fill><patternFill patternType="gray125"/></fill>""" };
        int Indice(List<string> lista, string item)
        {
            int i = lista.IndexOf(item);
            if (i < 0)
            {
                lista.Add(item);
                i = lista.Count - 1;
            }

            return i;
        }

        var xfs = new StringBuilder("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        foreach (var e in estilos)
        {
            string fonte = string.Create(CultureInfo.InvariantCulture,
                $"""<font>{(e.Negrito ? "<b/>" : "")}<sz val="{Math.Max(6, e.Fonte):0.#}"/><color rgb="FF{e.Cor ?? "000000"}"/><name val="Calibri"/><family val="2"/></font>""");
            int idFonte = Indice(fontes, fonte);
            int idFundo = e.Fundo is null ? 0 : Indice(fundos, $"""<fill><patternFill patternType="solid"><fgColor rgb="FF{e.Fundo}"/><bgColor indexed="64"/></patternFill></fill>""");
            string horizontal = e.Alinhamento switch
            {
                AlinhamentoCelula.Centro => """ horizontal="center" """,
                AlinhamentoCelula.Direita => """ horizontal="right" """,
                AlinhamentoCelula.Esquerda => """ horizontal="left" """,
                _ => " ",
            };
            xfs.Append(CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{e.Formato}" fontId="{idFonte}" fillId="{idFundo}" borderId="{(e.Borda ? 1 : 0)}" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment{horizontal}vertical="{(e.Topo ? "top" : "center")}"{(e.Quebra ? " wrapText=\"1\"" : "")}/></xf>""");
        }

        const string borda = """<border><left style="thin"><color auto="1"/></left><right style="thin"><color auto="1"/></right><top style="thin"><color auto="1"/></top><bottom style="thin"><color auto="1"/></bottom><diagonal/></border>""";
        return """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
               + $"""<numFmts count="3"><numFmt numFmtId="{FmtContabil}" formatCode="_-&quot;R$&quot;\ * #,##0.00_-;\-&quot;R$&quot;\ * #,##0.00_-;_-&quot;R$&quot;\ * &quot;-&quot;??_-;_-@_-"/><numFmt numFmtId="{FmtNumero}" formatCode="#,##0.00"/><numFmt numFmtId="{FmtData}" formatCode="dd/mm/yyyy"/></numFmts>"""
               + $"""<fonts count="{fontes.Count}">{string.Concat(fontes)}</fonts>"""
               + $"""<fills count="{fundos.Count}">{string.Concat(fundos)}</fills>"""
               + $"""<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border>{borda}</borders>"""
               + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
               + $"""<cellXfs count="{estilos.Count + 1}">{xfs}</cellXfs>"""
               + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";
    }

    private static void Gravar(OpenXmlPart parte, string xml)
    {
        using var fluxo = parte.GetStream(FileMode.Create, FileAccess.Write);
        using var escritor = new StreamWriter(fluxo, new UTF8Encoding(false));
        escritor.Write(xml);
    }

    private static string Letras(int coluna)
    {
        string letras = "";
        for (int n = coluna; n > 0; n = (n - 1) / 26)
        {
            letras = (char)('A' + (n - 1) % 26) + letras;
        }

        return letras;
    }

    private static string Ref(int linha, int coluna) => Letras(coluna) + linha.ToString(CultureInfo.InvariantCulture);

    private static string Xml(string texto)
    {
        var limpo = new StringBuilder(texto.Length);
        foreach (char ch in texto)
        {
            if (ch == '\n' || ch == '\t' || (ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF))
            {
                limpo.Append(ch);
            }
        }

        return SecurityElement.Escape(limpo.ToString()) ?? "";
    }
}
