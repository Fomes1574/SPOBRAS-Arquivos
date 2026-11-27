namespace Spobras.Core.Relatorio;

/// <summary>
/// Reordenacoes da lista de fotos que o PC e o celular fazem igual. Todas sao estaveis: dentro de cada grupo, a
/// ordem que o usuario ja tinha fica como estava.
/// </summary>
public static class OrdemDasFotos
{
    /// <summary>As marcadas vao juntas para o fim (ou para o inicio), na ordem em que estavam; as outras nao mudam de ordem.</summary>
    public static List<T> Marcadas<T>(IReadOnlyList<T> fotos, Func<int, bool> marcada, bool paraOFim)
    {
        var marcadas = new List<T>();
        var outras = new List<T>();
        for (int i = 0; i < fotos.Count; i++)
        {
            (marcada(i) ? marcadas : outras).Add(fotos[i]);
        }

        return paraOFim ? [.. outras, .. marcadas] : [.. marcadas, .. outras];
    }

    /// <summary>
    /// Deitadas primeiro, em pe no fim. Vale o formato depois do giro (largura e altura ja giradas); foto quadrada
    /// fica com as deitadas.
    /// </summary>
    public static List<T> DeitadasPrimeiro<T>(IReadOnlyList<T> fotos, Func<T, (int Largura, int Altura)> tamanho)
    {
        static bool EmPe((int Largura, int Altura) t) => t.Altura > t.Largura;
        return [.. fotos.Where(f => !EmPe(tamanho(f))), .. fotos.Where(f => EmPe(tamanho(f)))];
    }

    /// <summary>Em pe primeiro, deitadas e quadradas depois (cada grupo na ordem em que ja estava).</summary>
    public static List<T> EmPePrimeiro<T>(IReadOnlyList<T> fotos, Func<T, (int Largura, int Altura)> tamanho)
    {
        static bool EmPe((int Largura, int Altura) t) => t.Altura > t.Largura;
        return [.. fotos.Where(f => EmPe(tamanho(f))), .. fotos.Where(f => !EmPe(tamanho(f)))];
    }

    /// <summary>
    /// Chave do grupo para "ordenar por legenda ou item": o item, quando a foto tem item; senao, a legenda (sem
    /// diferenca de caixa, acento ou espacos). Fotos sem item e sem legenda ficam no mesmo grupo.
    /// </summary>
    public static string ChaveDoGrupo(string? item, string? legenda) =>
        !string.IsNullOrEmpty(item) ? "item:" + item : "legenda:" + Base.Normalizacao.Busca(TextoMedido.Limpar(legenda).Trim());

    /// <summary>Os grupos na ordem em que aparecem pela primeira vez.</summary>
    public static List<string> Grupos<T>(IReadOnlyList<T> fotos, Func<T, string> chave)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        return [.. fotos.Select(chave).Where(vistos.Add)];
    }

    /// <summary>
    /// Ordena pelos grupos na ordem escolhida. Estavel: dentro de cada grupo fica a ordem anterior (por isso as
    /// ordenacoes se combinam). Grupo que nao esta na lista vai para o fim.
    /// </summary>
    public static List<T> PorGrupos<T>(IReadOnlyList<T> fotos, Func<T, string> chave, IReadOnlyList<string> ordem)
    {
        var posicao = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < ordem.Count; i++)
        {
            posicao.TryAdd(ordem[i], i);
        }

        return [.. fotos.Select((f, i) => (f, i)).OrderBy(x => posicao.TryGetValue(chave(x.f), out int p) ? p : int.MaxValue).ThenBy(x => x.i).Select(x => x.f)];
    }

    /// <summary>Quantas fotos mudariam de lugar (0 = a lista ja esta assim, nada a fazer).</summary>
    public static int Mudancas<T>(IReadOnlyList<T> antes, IReadOnlyList<T> depois) where T : class =>
        antes.Where((f, i) => !ReferenceEquals(f, depois[i])).Count();
}
