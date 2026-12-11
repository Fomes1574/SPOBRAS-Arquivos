using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Spobras.Core.Relatorio;

public enum TipoDeBloco
{
    Paragrafo,
    Topico,
    Numerado,
}

/// <summary>Um pedaco de texto com a mesma formatacao. Tamanho: -1 (menor), 0 (normal) ou 1 (maior).</summary>
public sealed record TrechoRico(string Texto, bool Negrito = false, bool Italico = false, int Tamanho = 0);

/// <summary>Um paragrafo ou um item de lista (topico ou numerado, com o numero dentro da lista).</summary>
public sealed record BlocoRico(TipoDeBloco Tipo, int Numero, IReadOnlyList<TrechoRico> Trechos)
{
    public string Marcador => Tipo switch { TipoDeBloco.Topico => "•", TipoDeBloco.Numerado => Numero + ".", _ => "" };

    public string Texto => string.Concat(Trechos.Select(t => t.Texto)).Trim();
}

/// <summary>Um pedaco ja posicionado numa linha (X a partir do inicio do texto, em pontos).</summary>
public sealed record PedacoDaLinha(double X, string Texto, bool Negrito, bool Italico, double Tamanho);

/// <summary>Uma linha pronta: os pedacos e a altura (a do maior tamanho da linha).</summary>
public sealed record LinhaRica(IReadOnlyList<PedacoDaLinha> Pedacos, double Altura);

/// <summary>
/// Texto com formatacao basica das observacoes da vistoria: paragrafos, topicos, lista numerada, negrito, italico e
/// letra um pouco menor ou maior. Guardado como um HTML restrito (p, ul, ol, li, b, i e span com as classes
/// t-menor e t-maior), igual no PC e no celular. Qualquer outra marcacao e ignorada (o texto fica).
/// </summary>
public static partial class TextoRico
{
    /// <summary>Tamanhos no papel (pt): menor, normal e maior.</summary>
    public const double LetraMenor = 9.2, LetraNormal = 10, LetraMaior = 11.5, EntreLinhas = 1.3;

    public static double Letra(int tamanho) => tamanho < 0 ? LetraMenor : tamanho > 0 ? LetraMaior : LetraNormal;

    /// <summary>Tamanho do trecho numa letra-base diferente (o cabecalho usa 9 pt): menor e maior na mesma proporcao.</summary>
    public static double Letra(int tamanho, double normal) => Letra(tamanho) * normal / LetraNormal;

    [GeneratedRegex(@"<(/?)([a-zA-Z0-9]+)([^>]*)>|([^<]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Pedacos();

    [GeneratedRegex(@"class\s*=\s*[""']?([^""'>]*)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Classe();

    [GeneratedRegex(@"size\s*=\s*[""']?(\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TamanhoDaFonte();

    /// <summary>Le o HTML restrito. Blocos vazios saem; texto solto vira paragrafo.</summary>
    public static IReadOnlyList<BlocoRico> Ler(string? html)
    {
        var blocos = new List<BlocoRico>();
        if (string.IsNullOrWhiteSpace(html))
        {
            return blocos;
        }

        var trechos = new List<TrechoRico>();
        var tipo = TipoDeBloco.Paragrafo;
        var listas = new Stack<(bool Numerada, int Contador)>();
        int numero = 0;
        int negrito = 0, italico = 0;
        var tamanhos = new Stack<int>();      // tamanho de cada span/font aberto
        var spans = new Stack<bool>();        // se o span/font aberto mudou o tamanho

        void Fechar()
        {
            // Junta trechos vizinhos iguais e tira espacos das pontas do bloco.
            var juntos = new List<TrechoRico>();
            foreach (var t in trechos)
            {
                if (juntos.Count > 0 && juntos[^1] is var u && u.Negrito == t.Negrito && u.Italico == t.Italico && u.Tamanho == t.Tamanho)
                {
                    juntos[^1] = u with { Texto = u.Texto + t.Texto };
                }
                else
                {
                    juntos.Add(t);
                }
            }

            var limpos = new List<TrechoRico>();
            for (int i = 0; i < juntos.Count; i++)
            {
                string texto = Espacos(juntos[i].Texto);
                if (limpos.Count == 0 || limpos[^1].Texto.EndsWith(' '))
                {
                    texto = texto.TrimStart();
                }

                if (texto.Length > 0)
                {
                    limpos.Add(juntos[i] with { Texto = texto });
                }
            }

            if (limpos.Count > 0)
            {
                limpos[^1] = limpos[^1] with { Texto = limpos[^1].Texto.TrimEnd() };
                if (limpos[^1].Texto.Length == 0)
                {
                    limpos.RemoveAt(limpos.Count - 1);
                }
            }

            if (limpos.Count > 0)
            {
                blocos.Add(new BlocoRico(tipo, tipo == TipoDeBloco.Numerado ? numero : 0, limpos));
            }

            trechos.Clear();
        }

        int TamanhoAtual() => tamanhos.Count > 0 ? tamanhos.Peek() : 0;
        int ignorar = 0; // dentro de <script> ou <style> (colagem): nada sai

        foreach (Match m in Pedacos().Matches(html))
        {
            if (!m.Groups[4].Success && m.Groups[2].Value.ToLowerInvariant() is "script" or "style")
            {
                ignorar = Math.Max(0, ignorar + (m.Groups[1].Value == "/" ? -1 : 1));
                continue;
            }

            if (ignorar > 0)
            {
                continue;
            }

            if (m.Groups[4].Success)
            {
                string texto = WebUtility.HtmlDecode(m.Groups[4].Value);
                if (texto.Length > 0)
                {
                    trechos.Add(new TrechoRico(texto, negrito > 0, italico > 0, TamanhoAtual()));
                }

                continue;
            }

            bool fecha = m.Groups[1].Value == "/";
            string tag = m.Groups[2].Value.ToLowerInvariant();
            string atributos = m.Groups[3].Value;
            switch (tag)
            {
                case "p" or "div" or "h1" or "h2" or "h3" or "h4" or "blockquote":
                    Fechar();
                    if (!fecha && listas.Count == 0)
                    {
                        tipo = TipoDeBloco.Paragrafo;
                    }

                    break;
                case "br":
                    Fechar();
                    break;
                case "ul" or "ol":
                    Fechar();
                    if (fecha)
                    {
                        if (listas.Count > 0)
                        {
                            listas.Pop();
                        }

                        tipo = listas.Count > 0 ? (listas.Peek().Numerada ? TipoDeBloco.Numerado : TipoDeBloco.Topico) : TipoDeBloco.Paragrafo;
                    }
                    else
                    {
                        listas.Push((tag == "ol", 0));
                        tipo = tag == "ol" ? TipoDeBloco.Numerado : TipoDeBloco.Topico;
                    }

                    break;
                case "li":
                    Fechar();
                    if (!fecha)
                    {
                        if (listas.Count == 0)
                        {
                            listas.Push((false, 0));
                        }

                        var (numerada, contador) = listas.Pop();
                        listas.Push((numerada, contador + 1));
                        tipo = numerada ? TipoDeBloco.Numerado : TipoDeBloco.Topico;
                        numero = contador + 1;
                    }

                    break;
                case "b" or "strong":
                    negrito = Math.Max(0, negrito + (fecha ? -1 : 1));
                    break;
                case "i" or "em":
                    italico = Math.Max(0, italico + (fecha ? -1 : 1));
                    break;
                case "span" or "font":
                    if (fecha)
                    {
                        if (spans.Count > 0 && spans.Pop())
                        {
                            tamanhos.Pop();
                        }
                    }
                    else
                    {
                        int? t = null;
                        string classe = Classe().Match(atributos) is { Success: true } c ? c.Groups[1].Value : "";
                        if (classe.Contains("t-maior", StringComparison.Ordinal))
                        {
                            t = 1;
                        }
                        else if (classe.Contains("t-menor", StringComparison.Ordinal))
                        {
                            t = -1;
                        }
                        else if (tag == "font" && TamanhoDaFonte().Match(atributos) is { Success: true } f)
                        {
                            int s = f.Groups[1].Value[0] - '0';
                            t = s >= 4 ? 1 : s <= 2 ? -1 : 0;
                        }

                        spans.Push(t is not null);
                        if (t is { } novo)
                        {
                            tamanhos.Push(novo);
                        }
                    }

                    break;
            }
        }

        Fechar();
        return blocos;
    }

    private static string Espacos(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        bool espaco = false;
        foreach (char c in texto)
        {
            if (char.IsWhiteSpace(c) || c == ' ')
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

        if (espaco)
        {
            sb.Append(' ');
        }

        return sb.ToString();
    }

    /// <summary>HTML restrito, normalizado (o que o app guarda no rascunho).</summary>
    public static string Html(IEnumerable<BlocoRico> blocos)
    {
        var sb = new StringBuilder();
        TipoDeBloco? lista = null;
        void FecharLista()
        {
            if (lista is { } l)
            {
                sb.Append(l == TipoDeBloco.Numerado ? "</ol>" : "</ul>");
                lista = null;
            }
        }

        foreach (var b in blocos)
        {
            if (b.Tipo == TipoDeBloco.Paragrafo)
            {
                FecharLista();
                sb.Append("<p>").Append(Trechos(b.Trechos)).Append("</p>");
                continue;
            }

            // Lista numerada que recomeca do 1 abre outra lista.
            if (lista != b.Tipo || (b.Tipo == TipoDeBloco.Numerado && b.Numero == 1))
            {
                FecharLista();
                sb.Append(b.Tipo == TipoDeBloco.Numerado ? "<ol>" : "<ul>");
                lista = b.Tipo;
            }

            sb.Append("<li>").Append(Trechos(b.Trechos)).Append("</li>");
        }

        FecharLista();
        return sb.ToString();
    }

    private static string Trechos(IEnumerable<TrechoRico> trechos)
    {
        var sb = new StringBuilder();
        foreach (var t in trechos)
        {
            string x = t.Texto.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
            if (t.Italico)
            {
                x = "<i>" + x + "</i>";
            }

            if (t.Negrito)
            {
                x = "<b>" + x + "</b>";
            }

            if (t.Tamanho != 0)
            {
                x = $"<span class=\"{(t.Tamanho > 0 ? "t-maior" : "t-menor")}\">{x}</span>";
            }

            sb.Append(x);
        }

        return sb.ToString();
    }

    /// <summary>Le e grava de novo: so as marcacoes aceitas, sem blocos vazios.</summary>
    public static string Normalizar(string? html) => Html(Ler(html));

    /// <summary>Caracteres do texto (sem marcadores nem quebras): e o que conta para o limite da descricao geral.</summary>
    public static int Caracteres(string? html) => Ler(html).Sum(b => b.Texto.Length);

    /// <summary>Texto sem formatacao, numa linha so (nome de arquivo, buscas; o papel usa os blocos).</summary>
    public static string Plano(string? html) =>
        string.Join(" ", Ler(html).Select(b => b.Tipo == TipoDeBloco.Paragrafo ? b.Texto : b.Marcador + " " + b.Texto)).Trim();

    /// <summary>Texto simples (rascunhos antigos, colagens) para o HTML restrito: cada linha vira um paragrafo.</summary>
    public static string DeTextoSimples(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "" : Html((texto ?? "").Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0)
            .Select(l => new BlocoRico(TipoDeBloco.Paragrafo, 0, [new TrechoRico(l.Trim())])));

    /// <summary>
    /// Quebra o bloco em linhas que cabem em <paramref name="largura"/> pontos, por palavra, sem perder a formatacao
    /// de cada trecho. Simbolos que a fonte do relatorio nao tem saem (como nas legendas).
    /// </summary>
    public static IReadOnlyList<LinhaRica> Quebrar(IReadOnlyList<TrechoRico> trechos, double largura, double normal = LetraNormal)
    {
        // Palavras com o estilo; o espaco antes da palavra conta com o estilo dela.
        var palavras = new List<(string Texto, TrechoRico Estilo, bool EspacoAntes)>();
        bool espacoPendente = false;
        foreach (var t in trechos)
        {
            string texto = t.Texto;
            int i = 0;
            while (i < texto.Length)
            {
                if (char.IsWhiteSpace(texto[i]) || texto[i] == ' ')
                {
                    espacoPendente = true;
                    i++;
                    continue;
                }

                int fim = i;
                while (fim < texto.Length && !char.IsWhiteSpace(texto[fim]) && texto[fim] != ' ')
                {
                    fim++;
                }

                // So o que a fonte do relatorio desenha (emoji e outros alfabetos saem).
                string palavra = TextoMedido.Limpar(texto[i..fim]);
                i = fim;
                if (palavra.Length == 0)
                {
                    continue;
                }

                bool colada = !espacoPendente && palavras.Count > 0;
                palavras.Add((palavra, t, !colada && palavras.Count > 0));
                espacoPendente = false;
            }
        }

        var linhas = new List<LinhaRica>();
        var atual = new List<PedacoDaLinha>();
        double x = 0, maior = 0;
        void NovaLinha()
        {
            if (atual.Count > 0)
            {
                linhas.Add(new LinhaRica([.. atual], (maior > 0 ? maior : normal) * EntreLinhas));
            }

            atual.Clear();
            x = 0;
            maior = 0;
        }

        foreach (var (texto, estilo, espacoAntes) in palavras)
        {
            double tam = Letra(estilo.Tamanho, normal);
            double lEspaco = espacoAntes && atual.Count > 0 ? TextoMedido.Largura(" ", tam, estilo.Negrito) : 0;
            double l = TextoMedido.Largura(texto, tam, estilo.Negrito);
            string resto = texto;
            if (atual.Count > 0 && x + lEspaco + l > largura)
            {
                NovaLinha();
                lEspaco = 0;
            }

            // Palavra maior que a linha: parte em pedacos.
            while (l > largura && resto.Length > 1)
            {
                int n = 1;
                while (n < resto.Length && TextoMedido.Largura(resto[..(n + 1)], tam, estilo.Negrito) <= largura - x)
                {
                    n++;
                }

                atual.Add(new PedacoDaLinha(x + lEspaco, resto[..n], estilo.Negrito, estilo.Italico, tam));
                maior = Math.Max(maior, tam);
                NovaLinha();
                lEspaco = 0;
                resto = resto[n..];
                l = TextoMedido.Largura(resto, tam, estilo.Negrito);
            }

            // Palavra colada na anterior (mudou so a formatacao no meio): junta no mesmo pedaco se o estilo for igual.
            if (atual.Count > 0 && lEspaco == 0 && !espacoAntes && atual[^1] is var u && u.Negrito == estilo.Negrito && u.Italico == estilo.Italico && u.Tamanho == tam)
            {
                atual[^1] = u with { Texto = u.Texto + resto };
            }
            else if (atual.Count > 0 && lEspaco > 0 && atual[^1] is var v && v.Negrito == estilo.Negrito && v.Italico == estilo.Italico && v.Tamanho == tam)
            {
                atual[^1] = v with { Texto = v.Texto + " " + resto };
            }
            else
            {
                atual.Add(new PedacoDaLinha(x + lEspaco, resto, estilo.Negrito, estilo.Italico, tam));
            }

            x += lEspaco + l;
            maior = Math.Max(maior, tam);
        }

        NovaLinha();
        return linhas;
    }
}
