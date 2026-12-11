using System.Globalization;

namespace Spobras.Core.Relatorio;

/// <summary>Uma peca da ficha, na posicao exata da folha (Y e altura em pontos, desde o alto da folha).</summary>
public abstract record BlocoDaFicha(double Y, double Altura)
{
    public double Base => Y + Altura;
}

/// <summary>"Relatorio de Vistoria" a esquerda e o espaco do logo a direita.</summary>
public sealed record TituloDaFicha(double Y, double Altura, string Titulo, Area Logo) : BlocoDaFicha(Y, Altura);

/// <summary>Nome da escola em destaque, entre duas linhas.</summary>
public sealed record EscolaDaFicha(double Y, double Altura, IReadOnlyList<string> Linhas) : BlocoDaFicha(Y, Altura);

/// <summary>Um dado da obra: rotulo pequeno em cima e o valor embaixo.</summary>
public sealed record CelulaDaFicha(Area Area, string Rotulo, IReadOnlyList<string> LinhasDoValor, int Linha, int Coluna, int Colunas);

/// <summary>Foto de abertura (placa ou fachada) ao lado dos dados, com a legenda embaixo.</summary>
public sealed record AberturaDaFicha(Area Quadro, Area Imagem, FotoRelatorio Foto, Area AreaDaLegenda, IReadOnlyList<string> LinhasDaLegenda);

/// <summary>Os dados da obra em 2 colunas (com foto de abertura) ou 3 (sem foto).</summary>
public sealed record DadosDaFicha(double Y, double Altura, IReadOnlyList<CelulaDaFicha> Celulas, int Colunas, double LarguraDaGrade, AberturaDaFicha? Abertura)
    : BlocoDaFicha(Y, Altura);

/// <summary>Titulo de uma secao ("Objeto do contrato", "Observações da vistoria", "Itens"), com a linha embaixo.</summary>
public sealed record SecaoDaFicha(double Y, double Altura, string Titulo) : BlocoDaFicha(Y, Altura);

/// <summary>
/// Uma linha de texto (do objeto ou das observacoes). <paramref name="Paragrafo"/> junta as linhas do mesmo paragrafo
/// (o Excel escreve o paragrafo numa celula so). O marcador (topico ou numero) sai so na primeira linha.
/// </summary>
public sealed record LinhaDaFicha(double Y, double Altura, LinhaRica Linha, double Recuo, string Marcador, int Paragrafo, BlocoRico Bloco)
    : BlocoDaFicha(Y, Altura);

/// <summary>
/// Colunas da tabela de itens. LOCAL e PERÍODO so existem se algum item tiver o dado; sem elas, o nome do item
/// ganha a largura que sobrou. <c>Inicio</c> e <c>Fim</c> sao as colunas da grade do Excel (0 a 10).
/// </summary>
public sealed record ColunasDosItens(bool ComLocal, bool ComPeriodo)
{
    private const double Mm = GradeRelatorio.Mm;

    public (double X, double Largura) Numero => (0, 5 * Mm);

    public (double X, double Largura) Item => (ComLocal, ComPeriodo) switch
    {
        (true, true) => (6.5 * Mm, 75 * Mm),
        (true, false) => (6.5 * Mm, 100 * Mm),
        (false, true) => (6.5 * Mm, 136.5 * Mm),
        _ => (6.5 * Mm, GradeRelatorio.Largura - 6.5 * Mm),
    };

    public (double X, double Largura) Local => ComPeriodo ? (83 * Mm, 60 * Mm) : (108.5 * Mm, GradeRelatorio.Largura - 108.5 * Mm);

    public (double X, double Largura) Periodo => (145 * Mm, GradeRelatorio.Largura - 145 * Mm);

    public (int Inicio, int Fim) ItemNoExcel => (ComLocal, ComPeriodo) switch
    {
        (true, true) => (1, 4),
        (true, false) => (1, 5),
        (false, true) => (1, 8),
        _ => (1, 10),
    };

    public (int Inicio, int Fim) LocalNoExcel => ComPeriodo ? (5, 8) : (6, 10);

    public (int Inicio, int Fim) PeriodoNoExcel => (9, 10);
}

/// <summary>Cabecalho da tabela de itens (so com as colunas que tem dado).</summary>
public sealed record CabecalhoDosItens(double Y, double Altura, ColunasDosItens Colunas) : BlocoDaFicha(Y, Altura);

/// <summary>Um item na tabela: numero, nome, local, periodo e, embaixo, a descricao.</summary>
public sealed record ItemDaFicha(
    double Y, double Altura, int Numero, IReadOnlyList<string> LinhasDoNome, IReadOnlyList<string> LinhasDoLocal,
    IReadOnlyList<string> LinhasDoPeriodo, IReadOnlyList<string> LinhasDaDescricao, double AlturaDaLinhaDeCima, ItemRelatorio Item,
    ColunasDosItens Colunas)
    : BlocoDaFicha(Y, Altura);

/// <summary>
/// Monta a ficha da obra e da vistoria (primeira pagina do modelo "Ficha da obra + fotos"): titulo, escola em
/// destaque, dados (2 colunas com foto de abertura, 3 sem), objeto do contrato, observacoes formatadas e a tabela
/// de itens. O que estiver vazio nao aparece. Se nao couber, continua na pagina seguinte, abaixo do cabecalho curto.
/// </summary>
public static class FichaRelatorio
{
    public const string Titulo = "Relatório de Vistoria";
    public const string TituloObjeto = "Objeto do contrato", TituloObservacoes = "Observações da vistoria", TituloItens = "Itens";

    private const double Mm = GradeRelatorio.Mm;
    public const double AlturaDoTitulo = 12 * Mm, LetraDoTitulo = 16, LetraDaEscola = 22, EntrelinhaDaEscola = 1.12;
    public const double LetraDoRotulo = GradeRelatorio.LetraDoRotulo, LetraDoValor = 10, LetraDaSecao = 10.5, LetraDaTabela = 9.2;
    public const double LarguraDaFoto = 63 * Mm, AlturaDaFoto = 47 * Mm, EspacoDaFoto = 5 * Mm, EspacoEntreColunas = 4 * Mm;
    public const double RecuoDaLista = 5 * Mm;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private sealed record Unidade(double Altura, double EspacoAntes, bool PrenderComProxima, Func<double, BlocoDaFicha> Criar);

    /// <summary>Linhas da ficha, ja quebradas em paginas. A primeira pagina comeca no alto; as outras, abaixo do cabecalho curto.</summary>
    public static IReadOnlyList<IReadOnlyList<BlocoDaFicha>> Montar(DadosRelatorio d)
    {
        double largura = GradeRelatorio.Largura;
        var unidades = new List<Unidade>();
        static string L(string? v) => TextoMedido.Limpar(v).Trim();

        // ---- Titulo ----
        var areaLogo = new Area(GradeRelatorio.MargemLateral + largura - 34 * Mm, 0, 34 * Mm, AlturaDoTitulo);
        unidades.Add(new Unidade(AlturaDoTitulo, 0, false, y => new TituloDaFicha(y, AlturaDoTitulo, Titulo, areaLogo with { Y = y })));

        // ---- Escola ----
        if (L(d.Unidade) is { Length: > 0 } escola)
        {
            var linhas = TextoMedido.Quebrar(escola, largura, LetraDaEscola, true);
            double alto = 2 * Mm + linhas.Count * LetraDaEscola * EntrelinhaDaEscola + 2.4 * Mm;
            unidades.Add(new Unidade(alto, 2 * Mm, false, y => new EscolaDaFicha(y, alto, linhas)));
        }

        // ---- Dados (com ou sem foto de abertura) ----
        var pares = new List<(string Rotulo, string Valor, bool Larga)>();
        void Par(string rotulo, string? valor, bool larga = false)
        {
            if (L(valor) is { Length: > 0 } v)
            {
                pares.Add((rotulo, v, larga));
            }
        }

        Par("CONTRATO", d.Contrato);
        Par("LOTE", d.Lote);
        Par("CONTRATADA", d.Contratada, larga: true);
        Par("PORTARIA", d.Portaria);
        Par("PROCESSO SEI", d.ProcessoSei);
        Par("DATA DA OS", CabecalhoRelatorio.Data(d.DataOs));
        if (d.Inicio is not null)
        {
            Par("PERÍODO DA VISTORIA", CabecalhoRelatorio.TextoDaData(d));
        }
        else
        {
            Par("DATA DA VISTORIA", CabecalhoRelatorio.Data(d.Data));
        }

        Par("FISCAL", d.Responsavel);
        Par("MODALIDADE", d.Modalidade);
        Par("TÉRMINO PREVISTO", d.TerminoPrevisto);
        Par("SITUAÇÃO", d.Situacao);
        bool comFoto = d.Abertura is not null;
        if (pares.Count > 0 || comFoto)
        {
            int colunas = comFoto ? 2 : 3;
            double grade = comFoto ? largura - LarguraDaFoto - EspacoDaFoto : largura;
            double coluna = (grade - (colunas - 1) * EspacoEntreColunas) / colunas;
            var celulas = new List<(double X, double Y, double Largura, double Altura, string Rotulo, IReadOnlyList<string> Linhas, int Linha, int Coluna, int Span)>();
            int linha = 0, col = 0;
            double yLinha = 0, maiorDaLinha = 0;
            var daLinha = new List<int>();
            void FecharLinha()
            {
                foreach (int i in daLinha)
                {
                    celulas[i] = celulas[i] with { Altura = maiorDaLinha };
                }

                yLinha += maiorDaLinha;
                daLinha.Clear();
                maiorDaLinha = 0;
                linha++;
                col = 0;
            }

            foreach (var (rotulo, valor, larga) in pares)
            {
                int span = larga && colunas == 2 ? colunas : 1;
                if (col + span > colunas)
                {
                    FecharLinha();
                }

                double w = span * coluna + (span - 1) * EspacoEntreColunas;
                var linhas = TextoMedido.Quebrar(valor, w, LetraDoValor, true);
                double altoCelula = 1.2 * Mm + LetraDoRotulo * 1.25 + linhas.Count * LetraDoValor * 1.25 + 1.6 * Mm;
                celulas.Add((col * (coluna + EspacoEntreColunas), yLinha, w, altoCelula, rotulo, linhas, linha, col, span));
                daLinha.Add(celulas.Count - 1);
                maiorDaLinha = Math.Max(maiorDaLinha, altoCelula);
                col += span;
                if (col >= colunas)
                {
                    FecharLinha();
                }
            }

            if (daLinha.Count > 0)
            {
                FecharLinha();
            }

            double altoGrade = yLinha;
            IReadOnlyList<string> legenda = comFoto && L(d.LegendaDaAbertura) is { Length: > 0 } leg ? TextoMedido.Quebrar(leg, LarguraDaFoto, GradeRelatorio.LetraDaDescricao, false) : [];
            double altoFoto = comFoto ? AlturaDaFoto + (legenda.Count > 0 ? 1.2 * Mm + legenda.Count * GradeRelatorio.LetraDaDescricao * 1.25 : 0) : 0;
            double alto = Math.Max(altoGrade, altoFoto);
            int nColunas = colunas;
            unidades.Add(new Unidade(alto, 3.5 * Mm, false, y =>
            {
                double x0 = GradeRelatorio.MargemLateral;
                var prontas = celulas.Select(c => new CelulaDaFicha(new Area(x0 + c.X, y + c.Y, c.Largura, c.Altura), c.Rotulo, c.Linhas, c.Linha, c.Coluna, c.Span)).ToList();
                AberturaDaFicha? abertura = null;
                if (d.Abertura is { } foto)
                {
                    var quadro = new Area(x0 + largura - LarguraDaFoto, y, LarguraDaFoto, AlturaDaFoto);
                    var dentro = new Area(quadro.X + 0.5, quadro.Y + 0.5, quadro.Largura - 1, quadro.Altura - 1);
                    abertura = new AberturaDaFicha(quadro, PaginadorRelatorio.Encaixar(foto.Largura, foto.Altura, dentro), foto,
                        new Area(quadro.X, quadro.Base + 1.2 * Mm, LarguraDaFoto, legenda.Count * GradeRelatorio.LetraDaDescricao * 1.25), legenda);
                }

                return new DadosDaFicha(y, alto, prontas, nColunas, grade, abertura);
            }));
        }

        // ---- Secoes de texto ----
        double AltoDaSecao() => LetraDaSecao * 1.25 + 1.5 + 2 * Mm;
        void Secao(string titulo) => unidades.Add(new Unidade(AltoDaSecao(), 4 * Mm, true, y => new SecaoDaFicha(y, AltoDaSecao(), titulo)));
        int paragrafo = 0;
        void Blocos(IReadOnlyList<BlocoRico> blocos)
        {
            for (int b = 0; b < blocos.Count; b++)
            {
                var bloco = blocos[b];
                double recuo = bloco.Tipo == TipoDeBloco.Paragrafo ? 0 : RecuoDaLista;
                var linhas = TextoRico.Quebrar(bloco.Trechos, largura - recuo);
                int numero = paragrafo++;
                for (int i = 0; i < linhas.Count; i++)
                {
                    var l = linhas[i];
                    string marcador = i == 0 ? bloco.Marcador : "";
                    double antes = i == 0 && b > 0 ? 1.5 * Mm : 0;
                    unidades.Add(new Unidade(l.Altura, antes, false, y => new LinhaDaFicha(y, l.Altura, l, recuo, marcador, numero, bloco)));
                }
            }
        }

        string objeto = L(d.Objeto);
        if (objeto.Length > 0)
        {
            Secao(TituloObjeto);
            Blocos([new BlocoRico(TipoDeBloco.Paragrafo, 0, [new TrechoRico(objeto)])]);
        }

        var observacoes = TextoRico.Ler(d.Observacoes);
        if (observacoes.Count > 0)
        {
            Secao(TituloObservacoes);
            Blocos(observacoes);
        }

        // ---- Tabela de itens ----
        var itens = d.Itens.Where(i => L(i.Nome).Length > 0).ToList();
        if (itens.Count > 0)
        {
            Secao(TituloItens);
            double altoCab = LetraDoRotulo * 1.25 + 2 * Mm;
            unidades[^1] = unidades[^1] with { PrenderComProxima = true };
            // Coluna sem nenhum dado nao aparece (nem o rotulo).
            var cols = new ColunasDosItens(itens.Any(i => L(i.Local).Length > 0), itens.Any(i => Periodo(i).Length > 0));
            unidades.Add(new Unidade(altoCab, 0, true, y => new CabecalhoDosItens(y, altoCab, cols)));
            double lh = LetraDaTabela * 1.25;
            for (int n = 0; n < itens.Count; n++)
            {
                var it = itens[n];
                var nome = TextoMedido.Quebrar(L(it.Nome), cols.Item.Largura, LetraDaTabela, true);
                IReadOnlyList<string> local = L(it.Local) is { Length: > 0 } lo ? TextoMedido.Quebrar(lo, cols.Local.Largura, LetraDaTabela, false) : [];
                IReadOnlyList<string> periodo = Periodo(it) is { Length: > 0 } pe ? TextoMedido.Quebrar(pe, cols.Periodo.Largura, LetraDaTabela, false) : [];
                IReadOnlyList<string> descricao = L(it.Descricao) is { Length: > 0 } de ? TextoMedido.Quebrar(de, largura - cols.Item.X, LetraDaTabela, false) : [];
                double cima = Math.Max(nome.Count, Math.Max(local.Count, Math.Max(periodo.Count, 1))) * lh;
                double alto = 1.2 * Mm + cima + (descricao.Count > 0 ? 0.6 * Mm + descricao.Count * lh : 0) + 1.4 * Mm;
                int numero = n + 1;
                unidades.Add(new Unidade(alto, 0, false, y => new ItemDaFicha(y, alto, numero, nome, local, periodo, descricao, cima, it, cols)));
            }
        }

        // ---- Paginas ----
        var paginas = new List<List<BlocoDaFicha>>();
        var pagina = new List<BlocoDaFicha>();
        double topo = GradeRelatorio.MargemDeCima, fim = GradeRelatorio.FimDoConteudo;
        double y = topo;
        for (int i = 0; i < unidades.Count; i++)
        {
            var u = unidades[i];
            double antes = pagina.Count > 0 ? u.EspacoAntes : 0;
            // Titulo de secao (e cabecalho da tabela) nunca fica sozinho no pe da pagina.
            double junto = u.Altura;
            for (int k = i; k < unidades.Count - 1 && unidades[k].PrenderComProxima; k++)
            {
                junto += unidades[k + 1].EspacoAntes + unidades[k + 1].Altura;
            }

            if (pagina.Count > 0 && y + antes + junto > fim + 0.01)
            {
                paginas.Add(pagina);
                pagina = [];
                y = CabecalhoCurto.TopoDoConteudo;
                antes = 0;
            }

            y += antes;
            pagina.Add(u.Criar(y));
            y += u.Altura;
        }

        if (pagina.Count > 0)
        {
            paginas.Add(pagina);
        }

        return paginas;
    }

    /// <summary>"03/11/2026 a 21/11/2026", "a partir de 03/11/2026", "até 21/11/2026" ou vazio.</summary>
    public static string Periodo(ItemRelatorio i) => (i.Inicio, i.Fim) switch
    {
        ({ } a, { } b) => $"{a.ToString("dd/MM/yyyy", PtBr)} a {b.ToString("dd/MM/yyyy", PtBr)}",
        ({ } a, null) => $"a partir de {a.ToString("dd/MM/yyyy", PtBr)}",
        (null, { } b) => $"até {b.ToString("dd/MM/yyyy", PtBr)}",
        _ => "",
    };
}

/// <summary>
/// Cabecalho de uma linha das paginas de fotos do modelo "Ficha da obra + fotos" (e da continuacao da ficha):
/// logo pequeno, o titulo e, a direita, escola, contrato e data.
/// </summary>
public static class CabecalhoCurto
{
    public const double Altura = 9 * GradeRelatorio.Mm, LarguraDoLogo = 16 * GradeRelatorio.Mm, LetraDoTitulo = 12, LetraDoResto = 9;

    /// <summary>Onde o conteudo comeca abaixo do cabecalho curto.</summary>
    public static double TopoDoConteudo => GradeRelatorio.MargemDeCima + Altura + 4 * GradeRelatorio.Mm;

    /// <summary>"EMEF Alfa · Contrato 001/EX/2024 · 21/11/2026" (ou o periodo; so o que estiver preenchido).</summary>
    public static string Resto(DadosRelatorio d)
    {
        var partes = new List<string>();
        if (TextoMedido.Limpar(d.Unidade).Trim() is { Length: > 0 } u)
        {
            partes.Add(u);
        }

        if (TextoMedido.Limpar(d.Contrato).Trim() is { Length: > 0 } c)
        {
            partes.Add("Contrato " + c);
        }

        if (CabecalhoRelatorio.TextoDaData(d) is { Length: > 0 } data)
        {
            partes.Add(data);
        }

        return string.Join(" · ", partes);
    }
}
