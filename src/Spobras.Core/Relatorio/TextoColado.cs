using System.Text;
using System.Text.RegularExpressions;

namespace Spobras.Core.Relatorio;

/// <summary>
/// O que o editor faz com um texto colado. <see cref="Linhas"/> e o texto como veio (um paragrafo por linha);
/// <see cref="Blocos"/> e o que entra no editor: se <see cref="ViraLista"/>, titulo e topicos. O primeiro Desfazer
/// troca os blocos pelas linhas como vieram; o segundo desfaz a colagem.
/// </summary>
public sealed record TextoColado(IReadOnlyList<BlocoRico> Blocos, IReadOnlyList<BlocoRico> Linhas, bool ViraLista)
{
    public string Html => TextoRico.Html(Blocos);
    public string HtmlComoVeio => TextoRico.Html(Linhas);
}

/// <summary>
/// Colagem no editor da descricao (PC e celular usam a mesma regra). Cada linha colada e um bloco, nunca linhas
/// juntas num paragrafo so. Mensagem com pelo menos duas linhas comecando com marcador ("- ", "• ", "* ", "1. ",
/// "1) "...) vira lista: o marcador sai, o ";" do fim da linha fica, e a primeira linha sem marcador que termina com
/// ":" (ou que nao tem ";" quando os itens tem) vira titulo em negrito. Linhas vazias e espacos repetidos saem.
/// </summary>
public static partial class Colagem
{
    [GeneratedRegex(@"^(?:[-–—•*·▪●◦‣]|\d{1,3}[.)])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Marcador();

    [GeneratedRegex(@"^\d{1,3}[.)]\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Numero();

    /// <summary>Linhas do texto colado, sem as vazias, com quebras de qualquer sistema e sem caracteres invisiveis.</summary>
    public static IReadOnlyList<string> Linhas(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return [];
        }

        var sb = new StringBuilder(texto.Length);
        for (int i = 0; i < texto.Length; i++)
        {
            char c = texto[i];
            switch (c)
            {
                case '\r':
                    if (i + 1 < texto.Length && texto[i + 1] == '\n')
                    {
                        i++;
                    }

                    sb.Append('\n');
                    break;
                case '\u2028' or '\u2029' or '\u0085' or '\v' or '\f':
                    sb.Append('\n');
                    break;
                case '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' or '\u200E' or '\u200F' or '\u00AD':
                    break; // invisiveis (e o hifen opcional) nao entram
                case '\t' or '\u00A0' or '\u2007' or '\u202F':
                    sb.Append(' ');
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return [.. sb.ToString().Split('\n').Select(Espacos).Where(l => l.Length > 0)];
    }

    private static string Espacos(string linha)
    {
        var sb = new StringBuilder(linha.Length);
        bool espaco = false;
        foreach (char c in linha.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                espaco = true;
                continue;
            }

            if (espaco)
            {
                sb.Append(' ');
                espaco = false;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    public static bool TemMarcador(string linha) => Marcador().IsMatch(linha);

    /// <summary>Monta os blocos de um texto colado (regras no resumo da classe).</summary>
    public static TextoColado Montar(string? texto)
    {
        var linhas = Linhas(texto);
        var comoVeio = linhas.Select(l => new BlocoRico(TipoDeBloco.Paragrafo, 0, [new TrechoRico(l)])).ToList();
        int marcadas = linhas.Count(TemMarcador);
        if (marcadas < 2)
        {
            return new TextoColado(comoVeio, comoVeio, false);
        }

        // Os itens terminam com ";"? Entao a linha solta sem ";" e um titulo.
        bool itensComPontoEVirgula = linhas.Where(TemMarcador).Count(l => l.EndsWith(';')) * 2 >= marcadas;
        var blocos = new List<BlocoRico>();
        int numero = 0;
        for (int i = 0; i < linhas.Count; i++)
        {
            string l = linhas[i];
            if (TemMarcador(l))
            {
                bool numerado = Numero().IsMatch(l);
                string resto = Marcador().Replace(l, "", 1).Trim();
                if (resto.Length == 0)
                {
                    continue;
                }

                numero = numerado ? numero + 1 : 0;
                blocos.Add(new BlocoRico(numerado ? TipoDeBloco.Numerado : TipoDeBloco.Topico, numerado ? numero : 0, [new TrechoRico(resto)]));
                continue;
            }

            numero = 0;
            bool titulo = l.EndsWith(':') || (i + 1 < linhas.Count && TemMarcador(linhas[i + 1]) && itensComPontoEVirgula && !l.EndsWith(';'));
            blocos.Add(new BlocoRico(TipoDeBloco.Paragrafo, 0, [new TrechoRico(l, Negrito: titulo)]));
        }

        return new TextoColado(blocos, comoVeio, true);
    }
}
