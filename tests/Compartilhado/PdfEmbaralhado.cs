using System.Globalization;
using System.Text;

namespace Spobras.Testes;

/// <summary>
/// PDF sintetico com texto que aparece certo na tela, mas sai embaralhado ao copiar: fonte Type 3 sem tabela de letras,
/// com os codigos dados na ordem em que as letras aparecem (a partir do "!"), como em notas geradas por certos sistemas.
/// Cada desenho da fonte escreve a letra de verdade em Helvetica, para o PDFium e o OCR verem o texto certo.
/// </summary>
public static class PdfEmbaralhado
{
    /// <summary>Um formulario de uma pagina A4 (rotulo, valor e coluna da direita), com dados ficticios.</summary>
    public static readonly (double X, double Y, double Tamanho, string Texto)[] Formulario =
    [
        (180, 60, 14, "NOTA DE RESERVA SINTETICA"),
        (60, 120, 11, "Unidade:"), (160, 120, 11, "EMEF Alfa"), (420, 120, 11, "SEC"),
        (60, 140, 11, "Contrato:"), (160, 140, 11, "001/EX/2024"), (420, 140, 11, "OBRAS"),
        (60, 160, 11, "Valor:"), (160, 160, 11, "R$ 1.234,56"),
        (60, 180, 11, "Historico:"), (160, 180, 11, "Manutencao geral da escola"),
    ];

    /// <summary>Larguras da Helvetica (em milesimos da letra), para o texto desenhado ter o espacamento normal.</summary>
    private static readonly Dictionary<char, int> Larguras = new()
    {
        [' '] = 278, ['A'] = 667, ['B'] = 667, ['C'] = 722, ['D'] = 722, ['E'] = 667, ['F'] = 611, ['G'] = 778, ['H'] = 722, ['I'] = 278,
        ['J'] = 500, ['K'] = 667, ['L'] = 556, ['M'] = 833, ['N'] = 722, ['O'] = 778, ['P'] = 667, ['Q'] = 778, ['R'] = 722, ['S'] = 667,
        ['T'] = 611, ['U'] = 722, ['V'] = 667, ['W'] = 944, ['X'] = 667, ['Y'] = 667, ['Z'] = 611,
        ['a'] = 556, ['b'] = 556, ['c'] = 500, ['d'] = 556, ['e'] = 556, ['f'] = 278, ['g'] = 556, ['h'] = 556, ['i'] = 222, ['j'] = 222,
        ['k'] = 500, ['l'] = 222, ['m'] = 833, ['n'] = 556, ['o'] = 556, ['p'] = 556, ['q'] = 556, ['r'] = 333, ['s'] = 500, ['t'] = 278,
        ['u'] = 556, ['v'] = 500, ['w'] = 722, ['x'] = 500, ['y'] = 500, ['z'] = 500,
        ['.'] = 278, [','] = 278, [':'] = 278, ['/'] = 278, ['-'] = 333, ['('] = 333, [')'] = 333, ['$'] = 556,
    };

    /// <summary>Grava o PDF (uma pagina por chamada de linhas; Y medido do alto da pagina) e devolve o caminho.</summary>
    public static string Gravar(string caminho, params (double X, double Y, double Tamanho, string Texto)[][] paginas)
    {
        if (paginas.Length == 0)
        {
            paginas = [Formulario];
        }

        // Codigos na ordem de aparicao, a partir de 33 ("!").
        var codigos = new Dictionary<char, int>();
        foreach (var (_, _, _, texto) in paginas.SelectMany(p => p))
        {
            foreach (char c in texto)
            {
                if (!codigos.ContainsKey(c))
                {
                    codigos[c] = 33 + codigos.Count;
                }
            }
        }

        var objetos = new List<string>();
        int Novo(string conteudo)
        {
            objetos.Add(conteudo);
            return objetos.Count;
        }

        static string Fluxo(string conteudo) => $"<< /Length {Encoding.Latin1.GetByteCount(conteudo)} >>\nstream\n{conteudo}\nendstream";
        static string Escapar(char c) => c is '(' or ')' or '\\' ? "\\" + c : c.ToString();
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        int catalogo = Novo(""), raiz = Novo(""), helvetica = Novo("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var procs = new StringBuilder();
        var diferencas = new StringBuilder();
        int primeiro = codigos.Values.Min(), ultimo = codigos.Values.Max();
        var larguras = new int[ultimo - primeiro + 1];
        foreach (var (c, codigo) in codigos.OrderBy(k => k.Value))
        {
            int largura = Larguras.TryGetValue(c, out int l) ? l : 556;
            larguras[codigo - primeiro] = largura;
            string desenho = c == ' ' ? $"{largura} 0 d0" : $"{largura} 0 d0 BT /F1 1000 Tf 0 0 Td ({Escapar(c)}) Tj ET";
            int proc = Novo(Fluxo(desenho));
            procs.Append($"/g{codigo} {proc} 0 R ");
            diferencas.Append($"{codigo} /g{codigo} ");
        }

        int tipo3 = Novo($"<< /Type /Font /Subtype /Type3 /FontBBox [0 -250 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0] "
                         + $"/CharProcs << {procs}>> /Encoding << /Type /Encoding /Differences [{diferencas}] >> "
                         + $"/FirstChar {primeiro} /LastChar {ultimo} /Widths [{string.Join(' ', larguras)}] "
                         + $"/Resources << /Font << /F1 {helvetica} 0 R >> >> >>");

        var filhos = new List<int>();
        foreach (var linhas in paginas)
        {
            var conteudo = new StringBuilder();
            foreach (var (x, y, tamanho, texto) in linhas)
            {
                string codificado = string.Concat(texto.Select(c => (char)codigos[c]).Select(Escapar));
                conteudo.Append($"BT /F3 {N(tamanho)} Tf {N(x)} {N(842 - y)} Td ({codificado}) Tj ET\n");
            }

            int fluxo = Novo(Fluxo(conteudo.ToString()));
            filhos.Add(Novo($"<< /Type /Page /Parent {raiz} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F3 {tipo3} 0 R >> >> /Contents {fluxo} 0 R >>"));
        }

        objetos[catalogo - 1] = $"<< /Type /Catalog /Pages {raiz} 0 R >>";
        objetos[raiz - 1] = $"<< /Type /Pages /Kids [{string.Join(' ', filhos.Select(f => $"{f} 0 R"))}] /Count {filhos.Count} >>";

        var saida = new StringBuilder("%PDF-1.4\n");
        var posicoes = new List<int>();
        foreach (var (o, i) in objetos.Select((o, i) => (o, i)))
        {
            posicoes.Add(Encoding.Latin1.GetByteCount(saida.ToString()));
            saida.Append($"{i + 1} 0 obj\n{o}\nendobj\n");
        }

        int xref = Encoding.Latin1.GetByteCount(saida.ToString());
        saida.Append($"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
        foreach (int p in posicoes)
        {
            saida.Append($"{p:D10} 00000 n \n");
        }

        saida.Append($"trailer\n<< /Size {objetos.Count + 1} /Root {catalogo} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllBytes(caminho, Encoding.Latin1.GetBytes(saida.ToString()));
        return caminho;
    }
}
