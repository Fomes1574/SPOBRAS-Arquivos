namespace Spobras.Core.Relatorio;

public enum Alinhamento
{
    Esquerda,
    Centro,
    Justificado,
}

/// <summary>Uma peca do desenho de uma pagina. Medidas em pontos na folha A4; cores em hexadecimal (RRGGBB).</summary>
public abstract record ElementoDesenho;

/// <summary>Retangulo com fundo e/ou borda (sem cor = sem fundo / sem borda).</summary>
public sealed record RetanguloDesenho(Area Area, string? Fundo, string? Borda, double Espessura) : ElementoDesenho;

public sealed record LinhaDesenho(double X1, double Y1, double X2, double Y2, string Cor, double Espessura) : ElementoDesenho;

/// <summary>
/// Texto ja quebrado em linhas. A primeira linha comeca no alto da area (ou centralizada na altura, com
/// <paramref name="CentroNaAltura"/>); cada linha ocupa <paramref name="AlturaDaLinha"/> pontos.
/// </summary>
public sealed record TextoDesenho(
    Area Area, IReadOnlyList<string> Linhas, double Tamanho, bool Negrito, Alinhamento Alinhamento, string Cor, double AlturaDaLinha,
    bool CentroNaAltura = false, bool Italico = false) : ElementoDesenho;

/// <summary>Foto do relatorio (com o giro escolhido) ou o logo cadastrado.</summary>
public sealed record ImagemDesenho(Area Area, FotoRelatorio? Foto) : ElementoDesenho
{
    public bool Logo => Foto is null;
}

/// <summary>
/// O desenho de cada pagina, montado uma vez so a partir do plano. O PDF, a previa do computador e a do celular
/// desenham exatamente estas pecas, entao o que aparece na tela e o que sai no papel.
/// </summary>
public static class DesenhoRelatorio
{
    public const string Preto = "1D1D1F", Cinza = "444444", CinzaRodape = "555555", Borda = "1D1D1F", BordaClara = "9A9A9A";
    public const string FundoDoQuadro = "F2F2F0", BordaDoQuadro = "D2D2CE", LinhaDoRodape = "B5B5B0", Descricao = "2B2B2E";

    public static IReadOnlyList<ElementoDesenho> Pagina(PlanoRelatorio plano, PaginaRelatorio pagina, bool temLogo)
    {
        var e = new List<ElementoDesenho>();
        double x0 = GradeRelatorio.MargemLateral, y0 = GradeRelatorio.MargemDeCima, largura = GradeRelatorio.Largura;
        var cab = plano.Cabecalho;

        void Texto(Area a, string texto, double tamanho, bool negrito, Alinhamento alinhamento = Alinhamento.Centro, string cor = Preto, double entrelinha = 1.2, bool centroNaAltura = true) =>
            e.Add(new TextoDesenho(a, [texto], tamanho, negrito, alinhamento, cor, tamanho * entrelinha, centroNaAltura));

        if (pagina.DaFicha)
        {
            if (pagina.ContinuacaoDaFicha)
            {
                Curto(e, FichaRelatorio.Titulo, string.Join(" · ", new[] { TextoMedido.Limpar(plano.Dados.Unidade).Trim(), "continuação" }.Where(p => p.Length > 0)), temLogo);
            }

            Ficha(e, pagina.Ficha!, temLogo);
        }
        else if (plano.ComFicha)
        {
            Curto(e, "Relatório fotográfico", CabecalhoCurto.Resto(plano.Dados), temLogo);
            foreach (var f in pagina.FaixasOuVazio)
            {
                Faixa(e, f);
            }
        }
        else if (!(plano.Simplificado && pagina.Numero > 1))
        {
            // ---- Faixa de cima (em todas as paginas; no Simplificado, so na primeira): logo | titulo e data | SAO PAULO OBRAS - SPOBRAS ----
            double alto = GradeRelatorio.AlturaDoTopo, logo = GradeRelatorio.LarguraDoLogo, orgao = GradeRelatorio.LarguraDoOrgao;
            e.Add(new RetanguloDesenho(new Area(x0, y0, largura, alto), null, Borda, 1.2));
            e.Add(new LinhaDesenho(x0 + logo, y0, x0 + logo, y0 + alto, Borda, 1));
            e.Add(new LinhaDesenho(x0 + largura - orgao, y0, x0 + largura - orgao, y0 + alto, Borda, 1));
            if (temLogo)
            {
                e.Add(new ImagemDesenho(new Area(x0 + 3 * GradeRelatorio.Mm, y0 + 3 * GradeRelatorio.Mm, logo - 6 * GradeRelatorio.Mm, alto - 6 * GradeRelatorio.Mm), null));
            }

            double meio = largura - logo - orgao;
            bool comData = cab.DataPorExtenso.Length > 0;
            double altoTitulo = GradeRelatorio.LetraDoTitulo * 1.2, altoData = GradeRelatorio.LetraDaData * 1.3;
            double yTitulo = y0 + (alto - altoTitulo - (comData ? altoData + 1 * GradeRelatorio.Mm : 0)) / 2;
            Texto(new Area(x0 + logo, yTitulo, meio, altoTitulo), CabecalhoRelatorio.Titulo(plano.Opcoes.Tipo), GradeRelatorio.LetraDoTitulo, true);
            if (comData)
            {
                Texto(new Area(x0 + logo, yTitulo + altoTitulo + 1 * GradeRelatorio.Mm, meio, altoData), cab.DataPorExtenso, GradeRelatorio.LetraDaData, false, cor: Cinza);
            }

            double xo = x0 + largura - orgao, a1 = GradeRelatorio.LetraDoOrgao * 1.3, a2 = GradeRelatorio.LetraDoOrgaoForte * 1.3;
            double yo = y0 + (alto - a1 - a2) / 2;
            Texto(new Area(xo, yo, orgao, a1), "SÃO PAULO OBRAS", GradeRelatorio.LetraDoOrgao, false);
            Texto(new Area(xo, yo + a1, orgao, a2), "SPOBRAS", GradeRelatorio.LetraDoOrgaoForte, true);

            // ---- Campos em grade de duas colunas ----
            double y = CabecalhoMontado.TopoDosCampos;
            if (cab.Campos.Count > 0)
            {
                e.Add(new RetanguloDesenho(new Area(x0, y, largura, cab.AlturaDosCampos), null, Borda, 1.2));
            }

            for (int i = 0; i < cab.Campos.Count; i++)
            {
                var campo = cab.Campos[i];
                if (i > 0)
                {
                    e.Add(new LinhaDesenho(x0, y, x0 + largura, y, BordaClara, 0.6));
                }

                if (campo.Rico)
                {
                    ParRico(e, x0, y, largura, campo);
                }
                else
                {
                    Par(e, x0, y, campo.Dupla ? largura / 2 : largura, campo.Altura, campo.LinhasDoRotulo, campo.LinhasDoValor);
                }

                if (campo.Dupla)
                {
                    e.Add(new LinhaDesenho(x0 + largura / 2, y, x0 + largura / 2, y + campo.Altura, BordaClara, 0.6));
                    Par(e, x0 + largura / 2, y, largura / 2, campo.Altura, campo.LinhasDoRotulo2!, campo.LinhasDoValor2!);
                }

                y += campo.Altura;
            }
        }

        // ---- Fotos: quadro cinza claro, foto inteira e centralizada, legenda e descricao ----
        foreach (var f in pagina.Fotos)
        {
            e.Add(new RetanguloDesenho(f.Quadro, FundoDoQuadro, BordaDoQuadro, 0.5));
            e.Add(new ImagemDesenho(f.Imagem, f.Foto));
            if (f.LinhasDaLegenda.Count > 0)
            {
                e.Add(new TextoDesenho(f.Legenda, f.LinhasDaLegenda, GradeRelatorio.LetraDaLegenda, true, Alinhamento.Centro, Preto,
                    GradeRelatorio.LetraDaLegenda * GradeRelatorio.AlturaDaLinhaDaLegenda));
            }

            if (f.LinhasDoItemOuVazio.Count > 0)
            {
                e.Add(new TextoDesenho(f.AreaDoItem, f.LinhasDoItemOuVazio, GradeRelatorio.LetraDaDescricao, false, Alinhamento.Centro, Cinza,
                    GradeRelatorio.LetraDaDescricao * GradeRelatorio.AlturaDaLinhaDaDescricao));
            }

            if (f.LinhasDaDescricao.Count > 0)
            {
                e.Add(new TextoDesenho(f.Descricao, f.LinhasDaDescricao, GradeRelatorio.LetraDaDescricao, false, Alinhamento.Justificado, Descricao,
                    GradeRelatorio.LetraDaDescricao * GradeRelatorio.AlturaDaLinhaDaDescricao));
            }
        }

        // ---- Assinaturas ----
        if (pagina.Assinaturas is { } assinaturas)
        {
            var a = assinaturas.Espaco;
            double recuo = GradeRelatorio.RecuoDasAssinaturas, meia = (a.Largura - 2 * recuo - GradeRelatorio.EspacoEntreAssinaturas) / 2;
            double aNome = GradeRelatorio.LetraDoNome * 1.3, aCargo = GradeRelatorio.LetraDoCargo * 1.3;
            double yLinha = a.Base - aNome - aCargo - 1.4 * GradeRelatorio.Mm;
            void Assinatura(double x, string nome, string cargo)
            {
                nome = TextoMedido.Limpar(nome);
                e.Add(new LinhaDesenho(x, yLinha, x + meia, yLinha, Preto, 0.8));
                double y = yLinha + 1.4 * GradeRelatorio.Mm;
                if (nome.Trim().Length > 0)
                {
                    e.Add(new TextoDesenho(new Area(x, y, meia, aNome), [Encurtar(nome.Trim(), meia, GradeRelatorio.LetraDoNome, true)], GradeRelatorio.LetraDoNome, true, Alinhamento.Centro, Preto, aNome));
                    y += aNome;
                }

                e.Add(new TextoDesenho(new Area(x, y, meia, aCargo), [cargo], GradeRelatorio.LetraDoCargo, false, Alinhamento.Centro, Cinza, aCargo));
            }

            Assinatura(a.X + recuo, plano.Opcoes.AssinaturaFiscal, "Fiscalização SPOBRAS");
            Assinatura(a.X + recuo + meia + GradeRelatorio.EspacoEntreAssinaturas, plano.Opcoes.AssinaturaContratada, "Contratada");
        }

        // ---- Rodape: escola e data a esquerda, "Pagina X de Y" a direita ----
        double yRodape = GradeRelatorio.FimDoConteudo + GradeRelatorio.EspacoAntesDoRodape;
        e.Add(new LinhaDesenho(x0, yRodape, x0 + largura, yRodape, LinhaDoRodape, 0.6));
        var areaRodape = new Area(x0, yRodape + GradeRelatorio.RespiroDoRodape, largura, GradeRelatorio.LetraDoRodape * 1.2);
        e.Add(new TextoDesenho(areaRodape, [cab.Rodape], GradeRelatorio.LetraDoRodape, false, Alinhamento.Esquerda, CinzaRodape, GradeRelatorio.LetraDoRodape * 1.2));
        string numero = $"Página {pagina.Numero} de {plano.Paginas.Count}";
        double lNumero = TextoMedido.Largura(numero, GradeRelatorio.LetraDoRodape, false) + 1;
        e.Add(new TextoDesenho(areaRodape with { X = x0 + largura - lNumero, Largura = lNumero }, [numero], GradeRelatorio.LetraDoRodape, false, Alinhamento.Esquerda, CinzaRodape, GradeRelatorio.LetraDoRodape * 1.2));
        return e;
    }

    /// <summary>Cabecalho de uma linha: logo pequeno, titulo e, a direita, escola, contrato e data.</summary>
    private static void Curto(List<ElementoDesenho> e, string titulo, string resto, bool temLogo)
    {
        double x0 = GradeRelatorio.MargemLateral, y0 = GradeRelatorio.MargemDeCima, largura = GradeRelatorio.Largura, alto = CabecalhoCurto.Altura;
        double x = x0;
        if (temLogo)
        {
            e.Add(new ImagemDesenho(new Area(x0, y0, CabecalhoCurto.LarguraDoLogo, alto - 1.5 * GradeRelatorio.Mm), null));
            x += CabecalhoCurto.LarguraDoLogo + 2.5 * GradeRelatorio.Mm;
        }

        double lt = CabecalhoCurto.LetraDoTitulo, lr = CabecalhoCurto.LetraDoResto;
        double lTitulo = TextoMedido.Largura(titulo, lt, true) + 1;
        double area = alto - 1.5 * GradeRelatorio.Mm;
        e.Add(new TextoDesenho(new Area(x, y0, lTitulo, area), [titulo], lt, true, Alinhamento.Esquerda, Preto, lt * 1.2, CentroNaAltura: true));
        double livre = x0 + largura - (x + lTitulo + 4 * GradeRelatorio.Mm);
        if (resto.Length > 0 && livre > 20)
        {
            string r = Encurtar(TextoMedido.Limpar(resto), livre, lr, false);
            double lResto = TextoMedido.Largura(r, lr, false) + 1;
            e.Add(new TextoDesenho(new Area(x0 + largura - lResto, y0, lResto, area), [r], lr, false, Alinhamento.Esquerda, Cinza, lr * 1.2, CentroNaAltura: true));
        }

        e.Add(new LinhaDesenho(x0, y0 + alto, x0 + largura, y0 + alto, Preto, 1.2));
    }

    /// <summary>Faixa de item: fundo claro, barra escura a esquerda, nome em negrito, local e descricao.</summary>
    private static void Faixa(List<ElementoDesenho> e, FaixaNaPagina f)
    {
        var a = f.Espaco;
        double mm = GradeRelatorio.Mm, lt = 10.5, ld = GradeRelatorio.LetraDaDescricao;
        e.Add(new RetanguloDesenho(a, FundoDoQuadro, null, 0));
        e.Add(new RetanguloDesenho(new Area(a.X, a.Y, 2.4, a.Altura), Preto, null, 0));
        string nome = f.Continuacao ? f.Nome + " (continuação)" : f.Nome;
        double xTexto = a.X + 3 * mm, larguraTexto = a.Largura - 6 * mm;
        nome = Encurtar(nome, larguraTexto, lt, true);
        double lNome = TextoMedido.Largura(nome, lt, true) + 1;
        double y = a.Y + 1.4 * mm;
        e.Add(new TextoDesenho(new Area(xTexto, y, lNome, lt * 1.25), [nome], lt, true, Alinhamento.Esquerda, Preto, lt * 1.25));
        double livre = larguraTexto - lNome - 2.5 * mm;
        if (f.Local.Length > 0 && livre > 20)
        {
            string local = Encurtar(f.Local, livre, ld, false);
            // Mesma linha de base do nome.
            double yLocal = y + 0.95 * lt - 0.95 * ld;
            e.Add(new TextoDesenho(new Area(xTexto + lNome + 2.5 * mm, yLocal, TextoMedido.Largura(local, ld, false) + 1, ld * 1.3), [local], ld, false, Alinhamento.Esquerda, Cinza, ld * 1.3));
        }

        if (f.LinhasDaDescricao.Count > 0)
        {
            e.Add(new TextoDesenho(new Area(xTexto, y + lt * 1.25 + 0.8 * mm, larguraTexto, f.LinhasDaDescricao.Count * ld * GradeRelatorio.AlturaDaLinhaDaDescricao),
                f.LinhasDaDescricao, ld, false, Alinhamento.Esquerda, Descricao, ld * GradeRelatorio.AlturaDaLinhaDaDescricao));
        }
    }

    /// <summary>A ficha da obra e da vistoria, peca por peca.</summary>
    private static void Ficha(List<ElementoDesenho> e, IReadOnlyList<BlocoDaFicha> blocos, bool temLogo)
    {
        double x0 = GradeRelatorio.MargemLateral, largura = GradeRelatorio.Largura, mm = GradeRelatorio.Mm;
        void Linhas(double x, double y, double w, IReadOnlyList<string> linhas, double tamanho, bool negrito, string cor, double entre = 1.25, Alinhamento al = Alinhamento.Esquerda)
        {
            if (linhas.Count > 0)
            {
                e.Add(new TextoDesenho(new Area(x, y, w, linhas.Count * tamanho * entre), linhas, tamanho, negrito, al, cor, tamanho * entre));
            }
        }

        foreach (var bloco in blocos)
        {
            switch (bloco)
            {
                case TituloDaFicha t:
                    e.Add(new TextoDesenho(new Area(x0, t.Y, largura - t.Logo.Largura - 4 * mm, t.Altura), [t.Titulo], FichaRelatorio.LetraDoTitulo, true,
                        Alinhamento.Esquerda, Preto, FichaRelatorio.LetraDoTitulo * 1.2, CentroNaAltura: true));
                    if (temLogo)
                    {
                        e.Add(new ImagemDesenho(t.Logo, null));
                    }

                    break;
                case EscolaDaFicha esc:
                    e.Add(new LinhaDesenho(x0, esc.Y, x0 + largura, esc.Y, Preto, 1.6));
                    Linhas(x0, esc.Y + 2 * mm, largura, esc.Linhas, FichaRelatorio.LetraDaEscola, true, Preto, FichaRelatorio.EntrelinhaDaEscola);
                    e.Add(new LinhaDesenho(x0, esc.Base, x0 + largura, esc.Base, Preto, 0.8));
                    break;
                case DadosDaFicha d:
                    foreach (var c in d.Celulas)
                    {
                        var a = c.Area;
                        Linhas(a.X, a.Y + 1.2 * mm, a.Largura, [c.Rotulo], FichaRelatorio.LetraDoRotulo, true, Cinza);
                        Linhas(a.X, a.Y + 1.2 * mm + FichaRelatorio.LetraDoRotulo * 1.25, a.Largura, c.LinhasDoValor, FichaRelatorio.LetraDoValor, true, Preto);
                        e.Add(new LinhaDesenho(a.X, a.Base, a.Direita, a.Base, BordaClara, 0.6));
                    }

                    if (d.Abertura is { } ab)
                    {
                        e.Add(new RetanguloDesenho(ab.Quadro, FundoDoQuadro, BordaDoQuadro, 0.5));
                        e.Add(new ImagemDesenho(ab.Imagem, ab.Foto));
                        Linhas(ab.AreaDaLegenda.X, ab.AreaDaLegenda.Y, ab.AreaDaLegenda.Largura, ab.LinhasDaLegenda, GradeRelatorio.LetraDaDescricao, false, Cinza);
                    }

                    break;
                case SecaoDaFicha sec:
                    Linhas(x0, sec.Y, largura, [sec.Titulo], FichaRelatorio.LetraDaSecao, true, Preto);
                    double yl = sec.Y + FichaRelatorio.LetraDaSecao * 1.25 + 1.5;
                    e.Add(new LinhaDesenho(x0, yl, x0 + largura, yl, Preto, 0.8));
                    break;
                case LinhaDaFicha l:
                    {
                        double maior = l.Linha.Pedacos.Max(p => p.Tamanho);
                        double baseDaLinha = l.Y + (l.Altura - maior * TextoRico.EntreLinhas) + 0.95 * maior;
                        if (l.Marcador.Length > 0)
                        {
                            double tm = TextoRico.LetraNormal;
                            e.Add(new TextoDesenho(new Area(x0 + 1 * mm, baseDaLinha - 0.95 * tm, l.Recuo, tm * 1.3), [l.Marcador], tm, false, Alinhamento.Esquerda, Preto, tm * 1.3));
                        }

                        foreach (var p in l.Linha.Pedacos)
                        {
                            double w = TextoMedido.Largura(p.Texto, p.Tamanho, p.Negrito) + 1;
                            e.Add(new TextoDesenho(new Area(x0 + l.Recuo + p.X, baseDaLinha - 0.95 * p.Tamanho, w, p.Tamanho * 1.3), [p.Texto], p.Tamanho, p.Negrito,
                                Alinhamento.Esquerda, Preto, p.Tamanho * 1.3, Italico: p.Italico));
                        }

                        break;
                    }

                case CabecalhoDosItens cab:
                    {
                        double y = cab.Y + 0.6 * mm;
                        var k = cab.Colunas;
                        var colunas = new List<(string, (double, double))> { ("Nº", k.Numero), ("ITEM", k.Item) };
                        if (k.ComLocal)
                        {
                            colunas.Add(("LOCAL", k.Local));
                        }

                        if (k.ComPeriodo)
                        {
                            colunas.Add(("PERÍODO", k.Periodo));
                        }

                        foreach (var (rotulo, (x, w)) in colunas)
                        {
                            Linhas(x0 + x, y, w, [rotulo], FichaRelatorio.LetraDoRotulo, true, Cinza);
                        }

                        e.Add(new LinhaDesenho(x0, cab.Base, x0 + largura, cab.Base, Preto, 0.8));
                        break;
                    }

                case ItemDaFicha it:
                    {
                        double y = it.Y + 1.2 * mm, lt = FichaRelatorio.LetraDaTabela;
                        var k = it.Colunas;
                        Linhas(x0 + k.Numero.X, y, k.Numero.Largura, [it.Numero.ToString(System.Globalization.CultureInfo.InvariantCulture)], lt, false, Preto);
                        Linhas(x0 + k.Item.X, y, k.Item.Largura, it.LinhasDoNome, lt, true, Preto);
                        if (k.ComLocal)
                        {
                            Linhas(x0 + k.Local.X, y, k.Local.Largura, it.LinhasDoLocal, lt, false, Preto);
                        }

                        if (k.ComPeriodo)
                        {
                            Linhas(x0 + k.Periodo.X, y, k.Periodo.Largura, it.LinhasDoPeriodo, lt, false, Preto);
                        }

                        Linhas(x0 + k.Item.X, y + it.AlturaDaLinhaDeCima + 0.6 * mm, largura - k.Item.X, it.LinhasDaDescricao, lt, false, Descricao);
                        e.Add(new LinhaDesenho(x0, it.Base, x0 + largura, it.Base, BordaClara, 0.6));
                        break;
                    }
            }
        }
    }

    private static void Par(List<ElementoDesenho> e, double x, double y, double largura, double altura, IReadOnlyList<string> rotulo, IReadOnlyList<string> valor)
    {
        double lRotulo = GradeRelatorio.LarguraDoRotulo;
        // Rotulo e valor separados por uma linha fina, sem fundo (como no cabecalho de antes).
        e.Add(new LinhaDesenho(x + lRotulo, y, x + lRotulo, y + altura, BordaClara, 0.6));
        double aRotulo = GradeRelatorio.LetraDoRotulo * GradeRelatorio.AlturaDaLinhaDoCampo, aValor = GradeRelatorio.LetraDoValor * GradeRelatorio.AlturaDaLinhaDoCampo;
        e.Add(new TextoDesenho(new Area(x + 2 * GradeRelatorio.Mm, y, lRotulo - 4 * GradeRelatorio.Mm, altura), rotulo, GradeRelatorio.LetraDoRotulo, true, Alinhamento.Esquerda, Preto, aRotulo, CentroNaAltura: true));
        e.Add(new TextoDesenho(new Area(x + lRotulo + GradeRelatorio.RecuoDoCampo, y, largura - lRotulo - 2 * GradeRelatorio.RecuoDoCampo, altura), valor, GradeRelatorio.LetraDoValor, false, Alinhamento.Esquerda, Preto, aValor, CentroNaAltura: true));
    }

    /// <summary>A descricao geral no cabecalho: rotulo como os outros e o texto formatado (topicos, negrito, italico).</summary>
    private static void ParRico(List<ElementoDesenho> e, double x, double y, double largura, CampoCabecalho campo)
    {
        double lRotulo = GradeRelatorio.LarguraDoRotulo, mm = GradeRelatorio.Mm;
        e.Add(new LinhaDesenho(x + lRotulo, y, x + lRotulo, y + campo.Altura, BordaClara, 0.6));
        double aRotulo = GradeRelatorio.LetraDoRotulo * GradeRelatorio.AlturaDaLinhaDoCampo;
        e.Add(new TextoDesenho(new Area(x + 2 * mm, y, lRotulo - 4 * mm, campo.Altura), campo.LinhasDoRotulo, GradeRelatorio.LetraDoRotulo, true, Alinhamento.Esquerda, Preto, aRotulo, CentroNaAltura: true));
        double xValor = x + lRotulo + GradeRelatorio.RecuoDoCampo;
        double alturaDoTexto = campo.Ricas!.Count == 0 ? 0 : campo.Ricas[^1].Topo + campo.Ricas[^1].Linha.Altura;
        double topo = y + Math.Max(GradeRelatorio.RespiroDoCampo, (campo.Altura - alturaDoTexto) / 2);
        foreach (var l in campo.Ricas)
        {
            double maior = l.Linha.Pedacos.Max(p => p.Tamanho);
            double baseDaLinha = topo + l.Topo + (l.Linha.Altura - maior * TextoRico.EntreLinhas) + 0.95 * maior;
            if (l.Marcador.Length > 0)
            {
                double tm = GradeRelatorio.LetraDoValor;
                double lm = TextoMedido.Largura(l.Marcador, tm, false) + 1;
                e.Add(new TextoDesenho(new Area(xValor + 0.6 * mm, baseDaLinha - 0.95 * tm, lm, tm * 1.3), [l.Marcador], tm, false, Alinhamento.Esquerda, Preto, tm * 1.3));
            }

            foreach (var p in l.Linha.Pedacos)
            {
                double w = TextoMedido.Largura(p.Texto, p.Tamanho, p.Negrito) + 1;
                e.Add(new TextoDesenho(new Area(xValor + l.Recuo + p.X, baseDaLinha - 0.95 * p.Tamanho, w, p.Tamanho * 1.3), [p.Texto], p.Tamanho, p.Negrito,
                    Alinhamento.Esquerda, Preto, p.Tamanho * 1.3, Italico: p.Italico));
            }
        }
    }

    /// <summary>Corta o texto com reticencias para caber numa linha.</summary>
    public static string Encurtar(string texto, double largura, double tamanho, bool negrito)
    {
        if (TextoMedido.Largura(texto, tamanho, negrito) <= largura)
        {
            return texto;
        }

        while (texto.Length > 1 && TextoMedido.Largura(texto + "…", tamanho, negrito) > largura)
        {
            texto = texto[..^1];
        }

        return texto.TrimEnd() + "…";
    }
}
