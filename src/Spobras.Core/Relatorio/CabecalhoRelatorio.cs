using System.Globalization;

namespace Spobras.Core.Relatorio;

/// <summary>
/// Uma linha da grade de dados do cabecalho. Larga: um rotulo e um valor ocupando a linha inteira. Dupla: dois
/// pares lado a lado (Contrato e Lote, Contratada e Data da OS...). As linhas ja vem quebradas na largura certa.
/// </summary>
public sealed record CampoCabecalho(
    string Rotulo,
    string Valor,
    IReadOnlyList<string> LinhasDoRotulo,
    IReadOnlyList<string> LinhasDoValor,
    double Altura,
    string? Rotulo2 = null,
    string? Valor2 = null,
    IReadOnlyList<string>? LinhasDoRotulo2 = null,
    IReadOnlyList<string>? LinhasDoValor2 = null,
    IReadOnlyList<LinhaDoCampo>? Ricas = null)
{
    public bool Dupla => Rotulo2 is not null;

    /// <summary>Valor com formatacao (a descricao geral): linhas com topicos, negrito e italico.</summary>
    public bool Rico => Ricas is { Count: > 0 };
}

/// <summary>
/// Uma linha da descricao formatada no cabecalho: o texto ja quebrado, o recuo (topicos), o marcador (so na
/// primeira linha do item) e a distancia do topo do valor ate a linha (pontos).
/// </summary>
public sealed record LinhaDoCampo(LinhaRica Linha, double Recuo, string Marcador, double Topo, int Bloco);

/// <summary>Cabecalho de todas as paginas: a faixa de cima e as linhas de campos (so os preenchidos).</summary>
public sealed record CabecalhoMontado(
    IReadOnlyList<CampoCabecalho> Campos,
    string DataPorExtenso,
    string Rodape)
{
    public double AlturaDosCampos => Campos.Sum(c => c.Altura);

    /// <summary>Altura do cabecalho (faixa de cima e campos), igual em todas as paginas.</summary>
    public double Altura => GradeRelatorio.AlturaDoTopo + AlturaDosCampos;

    /// <summary>Y (na folha) do primeiro campo.</summary>
    public static double TopoDosCampos => GradeRelatorio.MargemDeCima + GradeRelatorio.AlturaDoTopo;

    /// <summary>Onde as fotos comecam (o cabecalho e o mesmo em todas as paginas).</summary>
    public double TopoDasFotos => GradeRelatorio.MargemDeCima + Altura + GradeRelatorio.RespiroAntesDasFotos;
}

/// <summary>Textos e medidas do cabecalho do relatorio. Campo vazio nao gera rotulo nem espaco.</summary>
public static class CabecalhoRelatorio
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Data(DateOnly? data) => data?.ToString("dd/MM/yyyy", PtBr) ?? "";

    /// <summary>"17 de novembro de 2026".</summary>
    public static string PorExtenso(DateOnly? data) => data?.ToString("d 'de' MMMM 'de' yyyy", PtBr) ?? "";

    /// <summary>Com periodo, "07/12/2026 a 11/12/2026"; com data unica, "11/12/2026"; sem data, vazio.</summary>
    public static string TextoDaData(DadosRelatorio d) => (d.Inicio, d.Data) switch
    {
        ({ } a, { } b) => $"{Data(a)} a {Data(b)}",
        ({ } a, null) => Data(a),
        (null, { } b) => Data(b),
        _ => "",
    };

    /// <summary>Abaixo do titulo: "Período: 07/12/2026 a 11/12/2026" ou a data por extenso.</summary>
    public static string LinhaDaData(DadosRelatorio d) => d.Inicio is not null ? $"Período: {TextoDaData(d)}" : PorExtenso(d.Data);

    /// <summary>Titulo da faixa de cima do modelo.</summary>
    public static string Titulo(TipoRelatorio tipo) => tipo == TipoRelatorio.Simplificado ? "RELATÓRIO SIMPLIFICADO" : "RELATÓRIO FOTOGRÁFICO";

    /// <summary>Recuo dos topicos e espaco entre os blocos da descricao formatada.</summary>
    public const double RecuoDaLista = 4 * GradeRelatorio.Mm, EntreBlocos = 0.8 * GradeRelatorio.Mm;

    /// <summary>
    /// Blocos da descricao geral: o texto formatado (<see cref="DadosRelatorio.Observacoes"/>) ou, sem ele, a
    /// descricao simples, uma linha por paragrafo.
    /// </summary>
    public static IReadOnlyList<BlocoRico> BlocosDaDescricao(DadosRelatorio d)
    {
        var blocos = TextoRico.Ler(d.Observacoes);
        return blocos.Count > 0 ? blocos : TextoRico.Ler(TextoRico.DeTextoSimples(d.Descricao));
    }

    /// <summary>Caracteres da descricao geral (o que conta para o limite do modelo).</summary>
    public static int CaracteresDaDescricao(DadosRelatorio d) => BlocosDaDescricao(d).Sum(b => b.Texto.Length);

    private static double LarguraDoTextoDoRotulo => GradeRelatorio.LarguraDoRotulo - 2 * 2 * GradeRelatorio.Mm;

    private static double LarguraDoTextoDoValor(bool dupla) =>
        (dupla ? GradeRelatorio.Largura / 2 : GradeRelatorio.Largura) - GradeRelatorio.LarguraDoRotulo - 2 * GradeRelatorio.RecuoDoCampo;

    public static IReadOnlyList<string> LinhasDoRotulo(string rotulo) =>
        TextoMedido.Quebrar(rotulo, LarguraDoTextoDoRotulo, GradeRelatorio.LetraDoRotulo, negrito: true);

    public static IReadOnlyList<string> LinhasDoValor(string valor, bool dupla) =>
        TextoMedido.Quebrar(valor, LarguraDoTextoDoValor(dupla), GradeRelatorio.LetraDoValor, negrito: true);

    private static double AlturaDe(int linhasDoRotulo, int linhasDoValor)
    {
        double texto = Math.Max(linhasDoRotulo * GradeRelatorio.LetraDoRotulo, linhasDoValor * GradeRelatorio.LetraDoValor) * GradeRelatorio.AlturaDaLinhaDoCampo;
        return Math.Max(GradeRelatorio.AlturaMinimaDoCampo, texto + 2 * GradeRelatorio.RespiroDoCampo);
    }

    private static CampoCabecalho Larga(string rotulo, string valor)
    {
        var r = LinhasDoRotulo(rotulo);
        var v = LinhasDoValor(valor, dupla: false);
        return new CampoCabecalho(rotulo, valor, r, v, AlturaDe(r.Count, v.Count));
    }

    private static CampoCabecalho Dupla((string Rotulo, string Valor) a, (string Rotulo, string Valor) b)
    {
        var r1 = LinhasDoRotulo(a.Rotulo);
        var v1 = LinhasDoValor(a.Valor, dupla: true);
        var r2 = LinhasDoRotulo(b.Rotulo);
        var v2 = LinhasDoValor(b.Valor, dupla: true);
        return new CampoCabecalho(a.Rotulo, a.Valor, r1, v1, AlturaDe(Math.Max(r1.Count, r2.Count), Math.Max(v1.Count, v2.Count)), b.Rotulo, b.Valor, r2, v2);
    }

    /// <summary>
    /// Campos preenchidos, na ordem do modelo: a escola na linha inteira; Contrato, Lote, Contratada, Data da OS,
    /// Portaria, Fiscal e Processo SEI dois a dois; Objeto e Descricao na linha inteira. Campo vazio nao aparece.
    /// </summary>
    public static IReadOnlyList<CampoCabecalho> Campos(DadosRelatorio d)
    {
        var campos = new List<CampoCabecalho>();
        static string Limpo(string? v) => TextoMedido.Limpar(v);
        if (Limpo(d.Unidade) is { Length: > 0 } unidade)
        {
            campos.Add(Larga("UNIDADE EDUCACIONAL", unidade));
        }

        var pares = new List<(string, string)>();
        void Par(string rotulo, string valor)
        {
            if (valor.Length > 0)
            {
                pares.Add((rotulo, valor));
            }
        }

        Par("CONTRATO", Limpo(d.Contrato));
        Par("LOTE", Limpo(d.Lote));
        Par("CONTRATADA", Limpo(d.Contratada));
        Par("DATA DA OS", Data(d.DataOs));
        Par("PORTARIA", Limpo(d.Portaria));
        Par("FISCAL", Limpo(d.Responsavel));
        Par("PROCESSO SEI", Limpo(d.ProcessoSei));
        for (int i = 0; i < pares.Count; i += 2)
        {
            campos.Add(i + 1 < pares.Count ? Dupla(pares[i], pares[i + 1]) : Larga(pares[i].Item1, pares[i].Item2));
        }

        if (Limpo(d.Objeto) is { Length: > 0 } objeto)
        {
            campos.Add(Larga("OBJETO", objeto));
        }

        if (Descricao(BlocosDaDescricao(d)) is { } descricao)
        {
            campos.Add(descricao);
        }

        return campos;
    }

    /// <summary>A descricao em linhas formatadas, na largura do valor (letra-base de 9 pt, como os outros valores).</summary>
    private static CampoCabecalho? Descricao(IReadOnlyList<BlocoRico> blocos)
    {
        if (blocos.Count == 0)
        {
            return null;
        }

        double largura = LarguraDoTextoDoValor(false);
        var linhas = new List<LinhaDoCampo>();
        double y = 0;
        for (int b = 0; b < blocos.Count; b++)
        {
            var bloco = blocos[b];
            double recuo = bloco.Tipo == TipoDeBloco.Paragrafo ? 0 : RecuoDaLista;
            var quebradas = TextoRico.Quebrar(bloco.Trechos, largura - recuo, GradeRelatorio.LetraDoValor);
            if (quebradas.Count == 0)
            {
                continue;
            }

            if (linhas.Count > 0)
            {
                y += EntreBlocos;
            }

            for (int i = 0; i < quebradas.Count; i++)
            {
                linhas.Add(new LinhaDoCampo(quebradas[i], recuo, i == 0 ? bloco.Marcador : "", y, b));
                y += quebradas[i].Altura;
            }
        }

        if (linhas.Count == 0)
        {
            return null;
        }

        var rotulo = LinhasDoRotulo("DESCRIÇÃO");
        string Plana(LinhaDoCampo l) => (l.Marcador.Length > 0 ? l.Marcador + " " : "") + string.Join(" ", l.Linha.Pedacos.Select(p => p.Texto));
        var planas = linhas.Select(Plana).ToList();
        string valor = string.Join("\n", blocos.Select(x => (x.Marcador.Length > 0 ? x.Marcador + " " : "") + TextoMedido.Limpar(x.Texto)));
        double altura = Math.Max(GradeRelatorio.AlturaMinimaDoCampo,
            Math.Max(y, rotulo.Count * GradeRelatorio.LetraDoRotulo * GradeRelatorio.AlturaDaLinhaDoCampo) + 2 * GradeRelatorio.RespiroDoCampo);
        return new CampoCabecalho("DESCRIÇÃO", valor, rotulo, planas, altura, Ricas: linhas);
    }

    /// <summary>
    /// Texto do rodape, a esquerda: "Escola · 17/11/2026" (o titulo ja esta no alto da pagina), encurtado se preciso.
    /// Sem escola e sem data, fica vazio.
    /// </summary>
    public static string Rodape(DadosRelatorio d)
    {
        string fim = TextoDaData(d);
        string escola = d.Unidade.Trim();
        double largura = GradeRelatorio.Largura * 0.78;
        string Juntar(string e) => string.Join(" · ", new[] { e, fim }.Where(p => p.Length > 0));
        string texto = Juntar(escola);
        while (escola.Length > 0 && TextoMedido.Largura(texto, GradeRelatorio.LetraDoRodape, false) > largura)
        {
            escola = escola[..^1].TrimEnd();
            texto = Juntar(escola + "…");
        }

        return texto;
    }

    public static CabecalhoMontado Montar(DadosRelatorio d)
    {
        // O rodape tambem sai com a fonte do relatorio: so o que ela desenha.
        var limpo = d with { Unidade = TextoMedido.Limpar(d.Unidade) };
        return new(Campos(d), LinhaDaData(d), Rodape(limpo));
    }

    /// <summary>Parte da escola no nome sugerido: com o resto, o nome fica com no maximo 120 caracteres.</summary>
    public const int MaximoDaUnidadeNoNome = 80;

    /// <summary>
    /// "Relatório Fotográfico - Escola - 2026-11-10" ("Relatório Simplificado - ..." no Simplificado), omitindo o que
    /// estiver vazio. Com periodo, vale a data final (a ordem por nome continua a das datas).
    /// </summary>
    public static string NomeSugerido(DadosRelatorio d, TipoRelatorio tipo = TipoRelatorio.Fotografico)
    {
        var partes = new List<string> { tipo == TipoRelatorio.Simplificado ? "Relatório Simplificado" : "Relatório Fotográfico" };
        if (!string.IsNullOrWhiteSpace(d.Unidade))
        {
            // Nome de escola muito longo nao pode estourar o limite de caminho do Windows/Android.
            string unidade = Nomes.NomeArquivo.Corrigir(d.Unidade.Trim());
            partes.Add(unidade.Length <= MaximoDaUnidadeNoNome ? unidade : unidade[..MaximoDaUnidadeNoNome].TrimEnd(' ', '.', '-'));
        }

        if ((d.Data ?? d.Inicio) is { } data)
        {
            partes.Add(data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        return string.Join(" - ", partes);
    }
}
