using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Spobras.Core.Relatorio;

namespace Spobras.App.Telas;

/// <summary>
/// O editor da descricao com o jeito do Word: colar poe um paragrafo por linha (e, com marcadores, titulo e
/// topicos; o primeiro Ctrl+Z volta ao texto como veio), o botao de topicos liga ou desliga todas as linhas
/// escolhidas, Enter em topico vazio sai da lista, Backspace no comeco do topico tira o marcador, "- " no comeco
/// da linha vira topico ("1. " vira lista numerada) e Ctrl+Shift+L liga os topicos. A lista tem um nivel so,
/// como no papel.
/// </summary>
public static class EditorTopicos
{
    private static readonly Thickness MargemDoParagrafo = new(0, 0, 0, 6), MargemDoItem = new(0, 0, 0, 2), MargemDaLista = new(0, 0, 0, 6);

    public static void Ligar(RichTextBox editor)
    {
        DataObject.AddPastingHandler(editor, (_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string texto)
            {
                texto = e.DataObject.GetData(DataFormats.Text) as string ?? "";
            }

            e.CancelCommand(); // nunca entra cor, fonte, tabela ou imagem colada
            Colar(editor, texto);
        });
        editor.PreviewKeyDown += (_, e) => e.Handled = Tecla(editor, e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        editor.PreviewTextInput += (_, e) => e.Handled = e.Text == " " && Autoformatar(editor);
        // Ctrl+Z: as operacoes do editor (colar, topicos, Enter/Backspace na lista, "- ") tem Desfazer proprio; o resto e o do WPF.
        editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (_, e) => { Desfazer(editor); e.Handled = true; },
            (_, e) => { e.CanExecute = true; e.Handled = true; }));
    }

    // ---------------- Desfazer proprio ----------------
    // O WPF nao desfaz de forma confiavel a troca de blocos feita por codigo. Cada operacao guarda as linhas de antes
    // e de depois (cada paragrafo em XAML); o Desfazer volta as de antes quando o texto esta como a operacao deixou.

    private sealed class Historico
    {
        public List<(List<(TipoDeBloco Tipo, string Xaml)> Antes, string Depois, string Texto)> Passos { get; } = [];
        public int Nivel { get; set; }
    }

    private static readonly ConditionalWeakTable<RichTextBox, Historico> Historicos = new();

    private static List<(TipoDeBloco Tipo, string Xaml)> Foto(RichTextBox editor) =>
        [.. Linhas(editor.Document).Select(l => (l.Tipo, System.Windows.Markup.XamlWriter.Save(l.Paragrafo)))];

    private static string Chave(List<(TipoDeBloco Tipo, string Xaml)> foto) => string.Join("\n", foto.Select(f => (int)f.Tipo + f.Xaml));

    // So os tipos e o texto das linhas: o XAML pode mudar sem o usuario mexer (o WPF normaliza o documento).
    private static string Texto(RichTextBox editor) => string.Join("\n", Linhas(editor.Document).Select(l => (int)l.Tipo + TextoDe(l.Paragrafo)));

    private static T Passo<T>(RichTextBox editor, Func<T> acao)
    {
        var h = Historicos.GetValue(editor, _ => new Historico());
        if (h.Nivel > 0)
        {
            return acao();
        }

        var antes = Foto(editor);
        h.Nivel++;
        try
        {
            var resultado = acao();
            string depois = Chave(Foto(editor));
            if (depois != Chave(antes))
            {
                h.Passos.Add((antes, depois, Texto(editor)));
                if (h.Passos.Count > 100)
                {
                    h.Passos.RemoveAt(0);
                }
            }

            return resultado;
        }
        finally
        {
            h.Nivel--;
        }
    }

    private static void Passo(RichTextBox editor, Action acao) => Passo(editor, () => { acao(); return true; });

    /// <summary>Desfaz a ultima operacao do editor (ou, se o texto mudou depois dela, o Desfazer do WPF).</summary>
    public static bool Desfazer(RichTextBox editor)
    {
        var h = Historicos.GetValue(editor, _ => new Historico());
        string agora = Chave(Foto(editor));
        int i = h.Passos.FindLastIndex(p => p.Depois == agora);
        if (i < 0 && h.Passos.Count > 0 && h.Passos[^1].Texto == Texto(editor))
        {
            i = h.Passos.Count - 1;
        }

        if (i < 0)
        {
            if (!editor.CanUndo)
            {
                return false;
            }

            editor.Undo();
            return true;
        }

        var antes = h.Passos[i].Antes;
        h.Passos.RemoveRange(i, h.Passos.Count - i);
        var linhas = antes.Select(f => new Linha((Paragraph)System.Windows.Markup.XamlReader.Parse(f.Xaml), f.Tipo)).ToList();
        var ultimo = linhas.Count > 0 ? linhas[^1].Paragrafo : null;
        Remontar(editor, linhas, ultimo, ultimo is null ? 0 : TextoDe(ultimo).Length);
        return true;
    }

    /// <summary>Uma linha do editor: o paragrafo e o tipo dele (paragrafo, topico ou numerado).</summary>
    private sealed record Linha(Paragraph Paragrafo, TipoDeBloco Tipo);

    private static List<Linha> Linhas(FlowDocument doc)
    {
        var linhas = new List<Linha>();
        void Ler(BlockCollection blocos, TipoDeBloco? lista)
        {
            foreach (var b in blocos.ToList())
            {
                switch (b)
                {
                    case Paragraph p:
                        linhas.Add(new Linha(p, lista ?? TipoDeBloco.Paragrafo));
                        break;
                    case List l:
                        var tipo = TipoDaLista(l);
                        foreach (var item in l.ListItems.ToList())
                        {
                            Ler(item.Blocks, tipo);
                        }

                        break;
                    case Section s:
                        Ler(s.Blocks, lista);
                        break;
                }
            }
        }

        Ler(doc.Blocks, null);
        return linhas;
    }

    public static TipoDeBloco TipoDaLista(List l) =>
        l.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman
            ? TipoDeBloco.Numerado : TipoDeBloco.Topico;

    /// <summary>Lista nova com a mesma cara do resto do editor.</summary>
    public static List NovaLista(TipoDeBloco tipo) => new()
    {
        MarkerStyle = tipo == TipoDeBloco.Numerado ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
        Margin = MargemDaLista, Padding = new Thickness(22, 0, 0, 0), MarkerOffset = 8,
    };

    /// <summary>Remonta o documento com as linhas na ordem, juntando as de mesmo tipo de lista. Um passo so de Desfazer.</summary>
    private static void Remontar(RichTextBox editor, IReadOnlyList<Linha> linhas, Paragraph? cursorEm = null, int cursor = 0, (Paragraph De, Paragraph Ate)? selecao = null)
    {
        var doc = editor.Document;
        editor.BeginChange();
        try
        {
            foreach (var l in linhas)
            {
                l.Paragrafo.SiblingBlocks?.Remove(l.Paragrafo);
            }

            doc.Blocks.Clear();
            List? lista = null;
            foreach (var l in linhas)
            {
                if (l.Tipo == TipoDeBloco.Paragrafo)
                {
                    lista = null;
                    l.Paragrafo.Margin = MargemDoParagrafo;
                    doc.Blocks.Add(l.Paragrafo);
                    continue;
                }

                if (lista is null || TipoDaLista(lista) != l.Tipo)
                {
                    lista = NovaLista(l.Tipo);
                    doc.Blocks.Add(lista);
                }

                l.Paragrafo.Margin = MargemDoItem;
                lista.ListItems.Add(new ListItem(l.Paragrafo));
            }

            if (doc.Blocks.Count == 0)
            {
                doc.Blocks.Add(new Paragraph { Margin = MargemDoParagrafo });
            }
        }
        finally
        {
            editor.EndChange();
        }

        if (selecao is { } s)
        {
            editor.Selection.Select(s.De.ContentStart, s.Ate.ContentEnd);
        }
        else if (cursorEm is not null)
        {
            editor.CaretPosition = cursor > 0 && cursor >= TextoDe(cursorEm).Length
                ? cursorEm.ContentEnd // o fim da linha (o offset do WPF conta tambem as marcas dos elementos)
                : cursorEm.ContentStart.GetPositionAtOffset(Math.Max(0, cursor)) ?? cursorEm.ContentEnd;
        }
    }

    private static Paragraph? ParagrafoDo(TextPointer ponto) =>
        ponto.Paragraph ?? ponto.GetInsertionPosition(LogicalDirection.Forward)?.Paragraph ?? ponto.GetInsertionPosition(LogicalDirection.Backward)?.Paragraph;

    /// <summary>Paragrafos tocados pela selecao (ou o do cursor).</summary>
    private static List<Paragraph> Escolhidos(RichTextBox editor, List<Linha> linhas)
    {
        var sel = editor.Selection;
        var escolhidos = linhas.Select(l => l.Paragrafo)
            .Where(p => p.ContentEnd.CompareTo(sel.Start) >= 0 && p.ContentStart.CompareTo(sel.End) <= 0).ToList();
        if (escolhidos.Count == 0 && ParagrafoDo(editor.CaretPosition) is { } p1)
        {
            escolhidos.Add(p1);
        }

        return escolhidos;
    }

    /// <summary>
    /// Topicos (ou lista numerada) em todas as linhas escolhidas; se todas ja estao nesse tipo, todas voltam a
    /// paragrafo. Nunca alterna linha por linha, como o ToggleBullets do WPF.
    /// </summary>
    public static void AlternarLista(RichTextBox editor, TipoDeBloco tipo) => Passo(editor, () => AlternarListaSemPasso(editor, tipo));

    private static void AlternarListaSemPasso(RichTextBox editor, TipoDeBloco tipo)
    {
        var linhas = Linhas(editor.Document);
        var escolhidos = Escolhidos(editor, linhas).ToHashSet();
        if (escolhidos.Count == 0)
        {
            return;
        }

        bool todas = linhas.Where(l => escolhidos.Contains(l.Paragrafo)).All(l => l.Tipo == tipo);
        var novo = todas ? TipoDeBloco.Paragrafo : tipo;
        var cursor = Posicao(editor);
        bool comSelecao = !editor.Selection.IsEmpty;
        var ordem = linhas.Where(l => escolhidos.Contains(l.Paragrafo)).Select(l => l.Paragrafo).ToList();
        Remontar(editor, [.. linhas.Select(l => escolhidos.Contains(l.Paragrafo) ? l with { Tipo = novo } : l)], cursor.Paragrafo, cursor.Offset,
            comSelecao ? (ordem[0], ordem[^1]) : null);
    }

    private static (Paragraph? Paragrafo, int Offset) Posicao(RichTextBox editor)
    {
        var p = ParagrafoDo(editor.CaretPosition);
        return (p, p is null ? 0 : p.ContentStart.GetOffsetToPosition(editor.CaretPosition));
    }

    // So o texto digitado: o TextRange de um item de lista traz junto o marcador ("•\t", "1.\t").
    private static string TextoDe(Paragraph p) => string.Concat(p.Inlines.Select(TextoDe));

    private static string TextoDe(Inline i) => i switch
    {
        Run r => r.Text,
        Span s => string.Concat(s.Inlines.Select(TextoDe)),
        LineBreak => "\n",
        _ => "",
    };

    private static Paragraph Paragrafo(IEnumerable<TrechoRico> trechos)
    {
        var p = new Paragraph { Margin = MargemDoParagrafo };
        foreach (var t in trechos)
        {
            p.Inlines.Add(new Run(t.Texto)
            {
                FontWeight = t.Negrito ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = t.Italico ? FontStyles.Italic : FontStyles.Normal,
                FontSize = t.Tamanho < 0 ? EditorRico.Menor : t.Tamanho > 0 ? EditorRico.Maior : EditorRico.Normal,
            });
        }

        return p;
    }

    /// <summary>
    /// Cola um texto: uma linha so entra no lugar do cursor; varias viram um paragrafo cada (passo 1 do Desfazer)
    /// e, se tiverem marcadores, titulo e topicos (passo 2, o primeiro a ser desfeito).
    /// </summary>
    public static void Colar(RichTextBox editor, string texto)
    {
        var colado = Colagem.Montar(texto);
        if (colado.Linhas.Count == 0)
        {
            return;
        }

        if (colado.Linhas.Count == 1 && !colado.ViraLista)
        {
            editor.Selection.Text = colado.Linhas[0].Trechos[0].Texto;
            editor.CaretPosition = editor.Selection.End;
            return;
        }

        // Passo 1: as linhas como vieram, cada uma num paragrafo, no lugar do cursor (o texto antes e depois dele
        // fica no seu paragrafo). Um passo so de Desfazer.
        List<Linha> comoVeio = [];
        Passo(editor, () =>
        {
        editor.BeginChange();
        try
        {
            editor.Selection.Text = "";
            var ponto = editor.Selection.Start;
            var atual = ParagrafoDo(ponto);
            if (atual is not null && TextoDe(atual).Length > 0)
            {
                bool noComeco = new TextRange(atual.ContentStart, ponto).Text.Length == 0;
                bool noFim = new TextRange(ponto, atual.ContentEnd).Text.Length == 0;
                if (!noComeco)
                {
                    atual = ponto.InsertParagraphBreak().Paragraph; // o que vem depois do cursor (ou nada) fica no novo
                }

                if (atual is not null && TextoDe(atual).Length > 0 && (noComeco || !noFim))
                {
                    // Cursor antes de um texto: as linhas entram antes dele.
                    var linhasAntes = Linhas(editor.Document);
                    int k = linhasAntes.FindIndex(l => l.Paragrafo == atual);
                    var vazio = new Paragraph { Margin = MargemDoParagrafo };
                    linhasAntes.Insert(k < 0 ? linhasAntes.Count : k, new Linha(vazio, TipoDeBloco.Paragrafo));
                    Remontar(editor, linhasAntes, vazio, 0);
                    atual = vazio;
                }
            }

            var linhas = Linhas(editor.Document);
            int onde = atual is null ? linhas.Count : linhas.FindIndex(l => l.Paragrafo == atual);
            bool substitui = onde >= 0 && atual is not null && TextoDe(atual).Length == 0;
            if (onde < 0)
            {
                onde = linhas.Count;
            }

            comoVeio = [.. colado.Linhas.Select(b => new Linha(Paragrafo(b.Trechos), TipoDeBloco.Paragrafo))];
            if (substitui)
            {
                linhas.RemoveAt(onde);
            }

            linhas.InsertRange(onde, comoVeio);
            Remontar(editor, linhas, comoVeio[^1].Paragrafo, TextoDe(comoVeio[^1].Paragrafo).Length);
        }
        finally
        {
            editor.EndChange();
        }
        });

        if (!colado.ViraLista)
        {
            return;
        }

        // Passo 2: titulo e topicos no lugar das linhas como vieram.
        var blocos = colado.Blocos.Select(b => new Linha(Paragrafo(b.Trechos), b.Tipo)).ToList();
        var depoisDoPasso1 = Linhas(editor.Document);
        int inicio = depoisDoPasso1.FindIndex(l => l.Paragrafo == comoVeio[0].Paragrafo);
        depoisDoPasso1.RemoveRange(inicio, comoVeio.Count);
        depoisDoPasso1.InsertRange(inicio, blocos);
        Passo(editor, () => Remontar(editor, depoisDoPasso1, blocos[^1].Paragrafo, TextoDe(blocos[^1].Paragrafo).Length));
    }

    /// <summary>Poe linhas prontas (ex.: os itens da vistoria como topicos) depois do paragrafo do cursor.</summary>
    public static void Inserir(RichTextBox editor, IReadOnlyList<BlocoRico> blocos) => Passo(editor, () => InserirSemPasso(editor, blocos));

    private static void InserirSemPasso(RichTextBox editor, IReadOnlyList<BlocoRico> blocos)
    {
        if (blocos.Count == 0)
        {
            return;
        }

        var linhas = Linhas(editor.Document);
        var atual = ParagrafoDo(editor.CaretPosition);
        int onde = atual is null ? linhas.Count : linhas.FindIndex(l => l.Paragrafo == atual);
        var novas = blocos.Select(b => new Linha(Paragrafo(b.Trechos), b.Tipo)).ToList();
        if (onde >= 0 && atual is not null && TextoDe(atual).Trim().Length == 0)
        {
            linhas.RemoveAt(onde);
        }
        else
        {
            onde = onde < 0 ? linhas.Count : onde + 1;
        }

        linhas.InsertRange(Math.Min(onde, linhas.Count), novas);
        Remontar(editor, linhas, novas[^1].Paragrafo, TextoDe(novas[^1].Paragrafo).Length);
    }

    /// <summary>Teclas com o jeito do Word. Devolve true quando tratou a tecla.</summary>
    public static bool Tecla(RichTextBox editor, Key tecla, ModifierKeys mod) => Passo(editor, () => TeclaSemPasso(editor, tecla, mod));

    private static bool TeclaSemPasso(RichTextBox editor, Key tecla, ModifierKeys mod)
    {
        if (tecla == Key.L && mod == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            AlternarLista(editor, TipoDeBloco.Topico);
            return true;
        }

        // Shift+Enter: linha nova sem marcador (um paragrafo; no papel nao existe quebra dentro do paragrafo).
        if (tecla == Key.Enter && mod == ModifierKeys.Shift)
        {
            editor.BeginChange();
            try
            {
                editor.Selection.Text = "";
                var novo = editor.CaretPosition.InsertParagraphBreak();
                editor.CaretPosition = novo;
                if (ParagrafoDo(novo) is { } solto)
                {
                    var todas = Linhas(editor.Document);
                    int k = todas.FindIndex(l => l.Paragrafo == solto);
                    if (k >= 0 && todas[k].Tipo != TipoDeBloco.Paragrafo)
                    {
                        todas[k] = todas[k] with { Tipo = TipoDeBloco.Paragrafo };
                        Remontar(editor, todas, solto, 0);
                    }
                }
            }
            finally
            {
                editor.EndChange();
            }

            return true;
        }

        if (!editor.Selection.IsEmpty || mod != ModifierKeys.None || ParagrafoDo(editor.CaretPosition) is not { } p)
        {
            return false;
        }

        var linhas = Linhas(editor.Document);
        int i = linhas.FindIndex(l => l.Paragrafo == p);
        if (i < 0 || linhas[i].Tipo == TipoDeBloco.Paragrafo)
        {
            return false;
        }

        // Num item de lista, o TextRange traz o marcador ("•\t"), entao compara posicoes de insercao, nao o texto.
        var comeco = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward) ?? p.ContentStart;
        var cursor = editor.CaretPosition.GetInsertionPosition(LogicalDirection.Forward) ?? editor.CaretPosition;
        bool noComeco = cursor.CompareTo(comeco) <= 0;
        var fim = p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? p.ContentEnd;
        bool vazio = fim.CompareTo(comeco) <= 0 || TextoDe(p).Length == 0;

        // Enter em topico vazio e Backspace no comeco do topico: a linha sai da lista (e continua ali, como paragrafo).
        if ((tecla == Key.Enter && vazio) || (tecla == Key.Back && noComeco))
        {
            linhas[i] = linhas[i] with { Tipo = TipoDeBloco.Paragrafo };
            Remontar(editor, linhas, p, 0);
            return true;
        }

        return false;
    }

    /// <summary>"- ", "* " ou "• " no comeco de um paragrafo vira topico; "1. " ou "1) " vira lista numerada.</summary>
    public static bool Autoformatar(RichTextBox editor) => Passo(editor, () => AutoformatarSemPasso(editor));

    private static bool AutoformatarSemPasso(RichTextBox editor)
    {
        if (!editor.Selection.IsEmpty || ParagrafoDo(editor.CaretPosition) is not { } p)
        {
            return false;
        }

        var linhas = Linhas(editor.Document);
        int i = linhas.FindIndex(l => l.Paragrafo == p);
        if (i < 0 || linhas[i].Tipo != TipoDeBloco.Paragrafo)
        {
            return false;
        }

        string antes = new TextRange(p.ContentStart, editor.CaretPosition).Text;
        TipoDeBloco? tipo = antes is "-" or "*" or "•" ? TipoDeBloco.Topico : antes is "1." or "1)" ? TipoDeBloco.Numerado : null;
        if (tipo is null)
        {
            return false;
        }

        editor.BeginChange();
        try
        {
            new TextRange(p.ContentStart, editor.CaretPosition).Text = "";
            linhas[i] = linhas[i] with { Tipo = tipo.Value };
            Remontar(editor, linhas, p, 0);
        }
        finally
        {
            editor.EndChange();
        }

        return true;
    }
}
