using Spobras.Core.Base;
using Spobras.Core.Planilhas;

namespace Spobras.Dados.Base;

/// <summary>Uma base prevista lida: null em Obras quer dizer "a aba nao foi lida" (os dados anteriores ficam).</summary>
public sealed record PrevistasLidas(IReadOnlyList<ObraPrevista>? Obras, IReadOnlyList<string> Avisos);

/// <summary>
/// Le as abas "Em licitação" e "A Licitar" da mestra. Nao sao tabelas nomeadas: o cabecalho e achado pelo nome das
/// colunas (sem acento, caixa e espacos nas pontas), nas primeiras 30 linhas. Aba ou coluna que falta so gera aviso daquela
/// base; a leitura das obras em andamento nunca e impedida por elas (docs/ARQUITETURA.md, secao 13.3).
/// </summary>
public static class ImportadorLicitacoes
{
    public const string AbaEmLicitacao = "Em licitação";
    public const string AbaALicitar = "A Licitar";

    internal sealed record Layout(string Nome, IReadOnlyList<object?[]>? Grade, int Linha, IReadOnlyDictionary<string, int> Indices, string? Erro);

    public static PrevistasLidas Ler(ILeitorPlanilha planilha, BaseDeObras qual, MapeamentoMestra? mapa = null)
    {
        var tabela = CamposMestra.AbaDaBase(qual);
        string base_ = BasesDeObras.Nome(qual);
        var layout = AcharLayout(planilha, tabela, mapa ?? MapeamentoMestra.Padrao);
        if (layout.Erro is { } erro)
        {
            return new(null, [$"{base_}: {erro} As obras {base_.ToLowerInvariant()} anteriores foram mantidas."]);
        }

        var grade = layout.Grade!;
        var indices = layout.Indices;
        bool licitacao = qual == BaseDeObras.EmLicitacao;
        string colunaValor = licitacao ? "Valor do Contrato com ADM" : "Valor do Contrato";
        string colunaConferencia = licitacao ? "Recursos para" : "Valor com ADM";
        var avisos = new List<string>();
        var obras = new List<ObraPrevista>();
        string? Valor(object?[] l, string campo) => indices.TryGetValue(campo, out int i) && i < l.Length ? ImportadorMestra.Texto(l[i]) : null;
        // Numero da celula; valor escrito como texto ("R$ 1.000,00") tambem vale.
        decimal? Reais(object?[] l, string campo) => indices.TryGetValue(campo, out int i) && i < l.Length
            ? ImportadorMestra.Reais(l[i]) ?? (l[i] is string t && Normalizacao.LerReais(t) is { } v ? Math.Round(v, 2, MidpointRounding.AwayFromZero) : null)
            : null;
        long id = qual == BaseDeObras.EmLicitacao ? 1_000_000 : 2_000_000;

        for (int r = layout.Linha + 1; r < grade.Count; r++)
        {
            var l = grade[r];
            string? nome = Valor(l, "Nome da Obra");
            if (nome is null)
            {
                continue;
            }

            if (Chave(nome) is "total" or "totais")
            {
                continue;
            }

            decimal? valor = Reais(l, colunaValor), com10 = Reais(l, colunaConferencia);
            int linha = r + 1;
            if (valor is null && Valor(l, colunaValor) is { } textoValor)
            {
                avisos.Add($"{base_}, linha {linha}: o valor \"{textoValor}\" não é um número; a obra entrou sem valor.");
            }

            // Conferencia da regra dos 10%: a coluna com os 10% deve ser o valor x 1,1 (formula da aba). Nunca e usada como valor da obra.
            if (valor is { } v && com10 is { } c && Math.Abs(c - Math.Round(v * 1.1m, 2, MidpointRounding.AwayFromZero)) > 0.05m)
            {
                avisos.Add($"{base_}, linha {linha}: o valor com os 10% ({Formato(c)}) não confere com o valor da obra ({Formato(v)}) × 1,1. O app usa o valor da obra.");
            }

            obras.Add(new ObraPrevista
            {
                Id = id + linha,
                Base = qual,
                Linha = linha,
                Nome = nome,
                Portaria = Valor(l, "Portaria"),
                ContratoReceita = Valor(l, "Contrato Receita"),
                Dotacao = Valor(l, "Dotação"),
                Lote = Valor(l, "Lote"),
                Modalidade = Valor(l, "Modalidade"),
                Empresa = Valor(l, "Empresa"),
                Status = Valor(l, "Status"),
                Processo = Valor(l, "Processo"),
                ValorObra = valor,
                ValorComRemuneracao = com10,
            });
        }

        if (obras.Count == 0)
        {
            avisos.Add($"{base_}: a aba \"{layout.Nome}\" não tem nenhuma obra.");
        }

        return new(obras, avisos);
    }

    internal static Layout AcharLayout(ILeitorPlanilha planilha, TabelaMestra tabela, MapeamentoMestra mapa)
    {
        string esperada = mapa.Tabela(tabela);
        string? aba = planilha.NomesDasAbas().FirstOrDefault(a => Chave(a) == Chave(esperada));
        if (aba is null)
        {
            return new(esperada, null, -1, new Dictionary<string, int>(), $"a aba \"{esperada}\" não foi encontrada na planilha.");
        }

        var grade = planilha.LerAba(aba);
        var campos = CamposMestra.DaAba(tabela);
        int melhorLinha = -1, melhorPontuacao = 0;
        var melhoresIndices = new Dictionary<string, int>();
        for (int r = 0; r < Math.Min(grade.Count, 30); r++)
        {
            var textos = grade[r].Select(v => v is string s ? Chave(s) : "").ToArray();
            var indices = new Dictionary<string, int>();
            var usadas = new HashSet<int>();
            foreach (var campo in campos)
            {
                string nome = Chave(mapa.Coluna(campo));
                bool prefixo = campo.Padrao == "Recursos para" && !mapa.Colunas.ContainsKey(campo.Chave);
                int i = Array.FindIndex(textos, t => t == nome);
                if (i < 0 && prefixo)
                {
                    i = Array.FindIndex(textos, t => t.StartsWith(nome + " ", StringComparison.Ordinal));
                }

                if (i >= 0 && usadas.Add(i))
                {
                    indices.Add(campo.Padrao, i);
                }
            }

            int obrigatorias = campos.Count(c => c.Obrigatorio && indices.ContainsKey(c.Padrao));
            if (obrigatorias == campos.Count(c => c.Obrigatorio))
            {
                melhorLinha = r;
                melhoresIndices = indices;
                break;
            }

            // Mostra as colunas do melhor cabecalho parcial para corrigir nomes, sem importar essa aba.
            int pontuacao = indices.Count * campos.Count + obrigatorias;
            if (pontuacao > melhorPontuacao)
            {
                melhorLinha = r;
                melhorPontuacao = pontuacao;
                melhoresIndices = indices;
            }
        }

        string? erro = null;
        var outra = tabela == TabelaMestra.EmLicitacao ? TabelaMestra.ALicitar : TabelaMestra.EmLicitacao;
        if (Chave(aba) == Chave(mapa.Tabela(outra)) && mapa.Tabelas.ContainsKey(tabela.ToString()))
        {
            erro = "escolha uma aba diferente para cada base.";
        }
        else if (melhorLinha < 0)
        {
            erro = $"não foi possível identificar o cabeçalho na aba \"{aba}\" pelas colunas conhecidas.";
        }
        else
        {
            var faltam = campos.Where(c => c.Obrigatorio && !melhoresIndices.ContainsKey(c.Padrao)).Select(c => $"\"{mapa.Coluna(c)}\"").ToArray();
            if (faltam.Length > 0)
            {
                erro = $"na aba \"{aba}\", {(faltam.Length == 1 ? "não foi encontrada a coluna" : "não foram encontradas as colunas")} {string.Join(", ", faltam)}.";
            }
        }

        return new(aba, grade, melhorLinha, melhoresIndices, erro);
    }

    /// <summary>Sem acento, minusculo, espacos repetidos e das pontas tirados.</summary>
    internal static string Chave(string texto) =>
        string.Join(' ', Normalizacao.Busca(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string Formato(decimal v) => v.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
}
