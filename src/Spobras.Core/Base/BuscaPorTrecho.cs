namespace Spobras.Core.Base;

/// <summary>
/// Busca por trecho em qualquer parte do texto, sem diferenciar maiúscula, minúscula ou acento ("constru" acha
/// "Construtora" e "Gama Construções"). Primeiro os que começam com o trecho, depois os que só contêm; dentro de cada grupo,
/// a ordem original. Trecho vazio devolve tudo.
/// </summary>
public static class BuscaPorTrecho
{
    public static IReadOnlyList<string> Filtrar(IEnumerable<string> itens, string? trecho)
    {
        string busca = string.Join(" ", Normalizacao.Busca(trecho).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var lista = itens.ToList();
        if (busca.Length == 0) return lista;
        var comChave = lista.Select((item, i) => (Item: item, Indice: i, Posicao: Normalizacao.Busca(item).IndexOf(busca, StringComparison.Ordinal)))
            .Where(x => x.Posicao >= 0);
        return [.. comChave.OrderBy(x => x.Posicao == 0 ? 0 : 1).ThenBy(x => x.Indice).Select(x => x.Item)];
    }
}
