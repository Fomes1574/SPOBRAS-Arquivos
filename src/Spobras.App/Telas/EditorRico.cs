using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Spobras.Core.Relatorio;

namespace Spobras.App.Telas;

/// <summary>
/// Ponte entre o editor do relatorio (RichTextBox) e o texto com formatacao basica guardado no rascunho (HTML
/// restrito de <see cref="TextoRico"/>): paragrafos, topicos, lista numerada, negrito, italico e tres tamanhos.
/// Qualquer outra coisa colada (cor, fonte, tabela) fica de fora.
/// </summary>
internal static class EditorRico
{
    public const double Normal = 15, Menor = 13, Maior = 17.5;

    private static double Tamanho(int t) => t < 0 ? Menor : t > 0 ? Maior : Normal;

    private static int Tamanho(double fonte) => fonte < 14 ? -1 : fonte > 16.25 ? 1 : 0;

    public static FlowDocument Documento(string? html)
    {
        var doc = new FlowDocument { FontSize = Normal, PagePadding = new Thickness(0), FontFamily = new FontFamily("Segoe UI") };
        List? lista = null;
        TipoDeBloco? tipo = null;
        foreach (var bloco in TextoRico.Ler(html))
        {
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var t in bloco.Trechos)
            {
                p.Inlines.Add(new Run(t.Texto)
                {
                    FontWeight = t.Negrito ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = t.Italico ? FontStyles.Italic : FontStyles.Normal,
                    FontSize = Tamanho(t.Tamanho),
                });
            }

            if (bloco.Tipo == TipoDeBloco.Paragrafo)
            {
                lista = null;
                tipo = null;
                doc.Blocks.Add(p);
                continue;
            }

            if (lista is null || tipo != bloco.Tipo || (bloco.Tipo == TipoDeBloco.Numerado && bloco.Numero == 1))
            {
                lista = new List { MarkerStyle = bloco.Tipo == TipoDeBloco.Numerado ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 6) };
                doc.Blocks.Add(lista);
                tipo = bloco.Tipo;
            }

            lista.ListItems.Add(new ListItem(p));
        }

        return doc;
    }

    public static string Html(FlowDocument doc)
    {
        var blocos = new List<BlocoRico>();

        // Lista dentro de lista (Tab no editor) vira itens da mesma lista: o papel tem um nivel so.
        void LerLista(List l)
        {
            var t = l.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin
                or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman ? TipoDeBloco.Numerado : TipoDeBloco.Topico;
            int n = 0;
            foreach (var item in l.ListItems)
            {
                foreach (var dentro in item.Blocks)
                {
                    if (dentro is Paragraph p)
                    {
                        blocos.Add(new BlocoRico(t, t == TipoDeBloco.Numerado ? ++n : 0, Trechos(p.Inlines)));
                    }
                    else if (dentro is List sub)
                    {
                        LerLista(sub);
                    }
                }
            }
        }

        void Ler(BlockCollection colecao)
        {
            foreach (var b in colecao)
            {
                switch (b)
                {
                    case Paragraph p:
                        blocos.Add(new BlocoRico(TipoDeBloco.Paragrafo, 0, Trechos(p.Inlines)));
                        break;
                    case List l:
                        LerLista(l);
                        break;
                    case Section s:
                        Ler(s.Blocks);
                        break;
                }
            }
        }

        Ler(doc.Blocks);
        return TextoRico.Html(blocos.Where(b => b.Trechos.Any(t => t.Texto.Trim().Length > 0)));
    }

    private static List<TrechoRico> Trechos(InlineCollection inlines)
    {
        var trechos = new List<TrechoRico>();
        void Ler(InlineCollection colecao)
        {
            foreach (var inline in colecao)
            {
                switch (inline)
                {
                    case Run r when r.Text.Length > 0:
                        trechos.Add(new TrechoRico(r.Text, r.FontWeight.ToOpenTypeWeight() >= 600, r.FontStyle == FontStyles.Italic || r.FontStyle == FontStyles.Oblique, Tamanho(r.FontSize)));
                        break;
                    case LineBreak:
                        trechos.Add(new TrechoRico(" "));
                        break;
                    case Span s:
                        Ler(s.Inlines);
                        break;
                }
            }
        }

        Ler(inlines);
        return trechos;
    }
}
