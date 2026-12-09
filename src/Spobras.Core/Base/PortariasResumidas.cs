namespace Spobras.Core.Base;

/// <summary>
/// Troca o texto da portaria (como a mestra escreve, "PORTARIA CONJUNTA SME/SIURB Nº 03 (2021)") pela forma resumida da
/// Dotações ("3", "2 (2025)"). Ordem: apelido mantido pelo usuario, texto igual a "Portaria Completa", e por fim numero
/// (e ano, quando a Dotações tem mais de uma portaria com o mesmo numero). Sem resposta da Dotações (ainda nao relida, ou
/// portaria que ela nao tem), fica so o numero lido do texto ("Nº 03 (2021)" vira "3"); o texto completo nunca sai no relatorio.
/// So quando nem o numero da para ler o texto fica como veio.
/// </summary>
public sealed class PortariasResumidas
{
    private readonly IReadOnlyList<PortariaBase> _portarias;
    private readonly IReadOnlyDictionary<string, string> _apelidos;

    public PortariasResumidas(IEnumerable<PortariaBase> portarias, IReadOnlyDictionary<string, string>? apelidos = null)
    {
        _portarias = [.. portarias.Where(p => !string.IsNullOrWhiteSpace(p.Resumida))];
        _apelidos = apelidos ?? new Dictionary<string, string>();
    }

    /// <summary>Sem nenhuma portaria resumida na base (Dotações antiga, sem a coluna): so o numero lido do texto.</summary>
    public bool Vazio => _portarias.Count == 0;

    public string? Resumir(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return texto;
        string limpo = texto.Trim();
        var lida = Normalizacao.Portaria(limpo);
        string soNumero = lida.Numero is { } n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : limpo;
        if (Vazio) return soNumero;

        if (_apelidos.TryGetValue(limpo, out string? rotulo)
            && _portarias.FirstOrDefault(p => Igual(p.Rotulo, rotulo)) is { } apelidada)
        {
            return apelidada.Resumida!.Trim();
        }

        var iguais = _portarias.Where(p => Igual(p.Completa, limpo) || Igual(p.Rotulo, limpo) || Igual(p.Resumida, limpo))
            .Select(p => p.Resumida!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (iguais.Count == 1) return iguais[0];

        if (lida.Numero is not { } numero) return limpo;
        var mesmoNumero = _portarias.Where(p => Numero(p) == numero).ToList();
        var resumidas = mesmoNumero.Select(p => p.Resumida!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (resumidas.Count == 1) return resumidas[0];
        if (lida.Ano is { } ano)
        {
            var doAno = mesmoNumero.Where(p => Ano(p) == ano).Select(p => p.Resumida!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (doAno.Count == 1) return doAno[0];
        }

        return soNumero;
    }

    private static int? Numero(PortariaBase p) => p.Numero ?? (p.Completa is { } c ? Normalizacao.Portaria(c).Numero : null);

    private static int? Ano(PortariaBase p) => p.Ano ?? (p.Completa is { } c ? Normalizacao.Portaria(c).Ano : null);

    private static bool Igual(string? a, string? b) =>
        a is not null && b is not null && Chave(a) == Chave(b);

    private static string Chave(string texto) =>
        string.Join(" ", Normalizacao.Busca(texto).Replace("º", "o").Replace("°", "o").Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
