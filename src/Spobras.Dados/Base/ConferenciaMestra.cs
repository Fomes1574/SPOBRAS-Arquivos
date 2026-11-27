using Spobras.Core.Base;
using Spobras.Core.Planilhas;

namespace Spobras.Dados.Base;

/// <summary>Coluna que existe na planilha, com o primeiro valor preenchido como exemplo.</summary>
public sealed record ColunaDaPlanilha(string Nome, string? Exemplo);

public sealed record EstadoTabelaMestra(TabelaMestra Tabela, string Nome, bool Encontrada, int Linhas, IReadOnlyList<ColunaDaPlanilha> Colunas);

public sealed record EstadoCampoMestra(CampoMestra Campo, string Coluna, bool Encontrada);

/// <summary>Como a planilha bate com o mapeamento: o que existe, o que falta e o que da para escolher.</summary>
public sealed record ConferenciaMapeamento(
    IReadOnlyList<EstadoTabelaMestra> Tabelas, IReadOnlyList<EstadoCampoMestra> Campos, IReadOnlyList<string> TabelasDaPlanilha)
{
    public IReadOnlyList<ConferenciaAbaMestra> Abas { get; init; } = [];

    /// <summary>Tudo o que e obrigatorio para as tabelas nomeadas foi encontrado.</summary>
    public bool Ok => Tabelas.All(t => t.Encontrada) && Campos.All(c => c.Encontrada || !c.Campo.Obrigatorio);

    public IReadOnlyList<EstadoCampoMestra> Faltando => [.. Campos.Where(c => !c.Encontrada && c.Campo.Obrigatorio)];

    public void ValidarMudancasNasAbas(MapeamentoMestra mapa, MapeamentoMestra anterior)
    {
        foreach (var aba in Abas.Where(a => mapa.MudouNaAba(a.Aba, anterior)))
        {
            string? erro = aba.Erro;
            var coluna = aba.Campos.FirstOrDefault(c => !c.Encontrada && mapa.Colunas.ContainsKey(c.Campo.Chave));
            if (erro is null && coluna is not null)
            {
                erro = $"A coluna \"{coluna.Coluna}\" não está disponível para “{coluna.Campo.Rotulo}”.";
            }

            if (erro is not null)
            {
                throw new ImportacaoInvalidaException($"{CamposMestra.NomeDaTabela(aba.Aba)}: {erro}");
            }
        }
    }
}

public sealed record ConferenciaAbaMestra(
    TabelaMestra Aba, string Nome, bool Encontrada, int? LinhaCabecalho, string? Erro,
    IReadOnlyList<string> AbasDaPlanilha, IReadOnlyList<ColunaDaPlanilha> Colunas, IReadOnlyList<EstadoCampoMestra> Campos)
{
    public string Situacao => Erro is { } erro
        ? char.ToUpperInvariant(erro[0]) + erro[1..]
        : $"Cabeçalho na linha {LinhaCabecalho}. Colunas obrigatórias encontradas.";

    public IEnumerable<ColunaDaPlanilha> Opcoes(CampoMestra campo) => Colunas.Where(coluna =>
        !Campos.Any(c => c.Campo != campo && c.Encontrada && c.Coluna == coluna.Nome));
}

public static class ConferenciaMestra
{
    /// <summary>Confere a planilha contra o mapeamento sem importar nada (rapido: so le cabecalhos e algumas linhas).</summary>
    public static ConferenciaMapeamento Conferir(ILeitorPlanilha planilha, MapeamentoMestra mapa)
    {
        var descricoes = planilha.Tabelas();
        var tabelas = new List<EstadoTabelaMestra>();
        var campos = new List<EstadoCampoMestra>();
        foreach (var qual in CamposMestra.TabelasNomeadas)
        {
            string nome = mapa.Tabela(qual);
            var d = descricoes.FirstOrDefault(x => string.Equals(x.Nome, nome, StringComparison.OrdinalIgnoreCase));
            if (d is null)
            {
                tabelas.Add(new EstadoTabelaMestra(qual, nome, false, 0, []));
                campos.AddRange(CamposMestra.Todos.Where(c => c.Tabela == qual).Select(c => new EstadoCampoMestra(c, mapa.Coluna(c), false)));
                continue;
            }

            var t = planilha.LerTabela(d.Nome);
            var colunas = t.Colunas.Select((c, i) => new ColunaDaPlanilha(c, Exemplo(t, i))).ToList();
            tabelas.Add(new EstadoTabelaMestra(qual, d.Nome, true, t.Linhas.Count, colunas));
            campos.AddRange(CamposMestra.Todos.Where(c => c.Tabela == qual)
                .Select(c => new EstadoCampoMestra(c, mapa.Coluna(c), t.Indice(mapa.Coluna(c)) >= 0)));
        }

        return new ConferenciaMapeamento(tabelas, campos, [.. descricoes.Select(x => x.Nome)])
        {
            Abas = [.. CamposMestra.AbasDeObras.Select(aba => ConferirAba(planilha, mapa, aba))],
        };
    }

    private static ConferenciaAbaMestra ConferirAba(ILeitorPlanilha planilha, MapeamentoMestra mapa, TabelaMestra aba)
    {
        var layout = ImportadorLicitacoes.AcharLayout(planilha, aba, mapa);
        var cabecalho = layout.Linha >= 0 ? layout.Grade![layout.Linha] : [];
        string Nome(int i) => ((string)cabecalho[i]!).Trim();
        var colunas = new List<ColunaDaPlanilha>();
        var nomes = new HashSet<string>();
        for (int i = 0; i < cabecalho.Length; i++)
        {
            if (cabecalho[i] is string nome && nomes.Add(ImportadorLicitacoes.Chave(nome)) && !string.IsNullOrWhiteSpace(nome))
            {
                colunas.Add(new ColunaDaPlanilha(Nome(i), Exemplo(layout.Grade!, i, layout.Linha + 1)));
            }
        }

        var campos = CamposMestra.DaAba(aba).Select(c => layout.Indices.TryGetValue(c.Padrao, out int i)
            ? new EstadoCampoMestra(c, Nome(i), true)
            : new EstadoCampoMestra(c, mapa.Coluna(c), false));
        return new(aba, layout.Nome, layout.Grade is not null, layout.Linha < 0 ? null : layout.Linha + 1, layout.Erro,
            planilha.NomesDasAbas(), colunas, [.. campos]);
    }

    private static string? Exemplo(TabelaLida t, int coluna) => Exemplo(t.Linhas, coluna, 0);

    private static string? Exemplo(IReadOnlyList<object?[]> linhas, int coluna, int inicio)
    {
        foreach (var linha in linhas.Skip(inicio).Take(200))
        {
            if (coluna < linha.Length && ImportadorMestra.TextoDeExemplo(linha[coluna]) is { } texto)
            {
                return texto.Length > 40 ? texto[..40] + "…" : texto;
            }
        }

        return null;
    }
}
