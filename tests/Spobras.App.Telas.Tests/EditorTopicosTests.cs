using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Spobras.App.Telas;
using Spobras.Core.Relatorio;

namespace Spobras.App.Telas.Tests;

/// <summary>O editor da descricao no PC (RichTextBox de verdade, so no Windows): colar, topicos, Enter, Backspace e "- ".</summary>
public class EditorTopicosTests
{
    private const string Whats = "Serviços executados na semana:\r\n- Limpeza das calhas do bloco A;\r\n- Troca de 12 lâmpadas do pátio;\r\n- Pintura do muro da entrada;";

    private static void NoSta(Action acao)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "O RichTextBox só existe no Windows.");
        Exception? erro = null;
        var thread = new Thread(() =>
        {
            try
            {
                acao();
            }
            catch (Exception ex)
            {
                erro = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (erro is not null)
        {
            throw new InvalidOperationException(erro.ToString());
        }
    }

    private static RichTextBox Editor(string html = "")
    {
        var editor = new RichTextBox { Document = EditorRico.Documento(html), IsUndoEnabled = true };
        EditorTopicos.Ligar(editor);
        var ultimo = editor.Document.Blocks.LastBlock as Paragraph;
        editor.CaretPosition = ultimo?.ContentEnd ?? editor.Document.ContentEnd;
        return editor;
    }

    [Fact]
    public void Colar_mensagem_com_marcadores_vira_titulo_e_topicos_e_desfaz_em_dois_passos()
    {
        NoSta(() =>
        {
            var editor = Editor();
            EditorTopicos.Colar(editor, Whats);
            Assert.Equal(Colagem.Montar(Whats).Html, EditorRico.Html(editor.Document));
            Assert.Contains("<b>Serviços executados na semana:</b>", EditorRico.Html(editor.Document));

            Assert.True(EditorTopicos.Desfazer(editor));
            Assert.Equal(Colagem.Montar(Whats).HtmlComoVeio, EditorRico.Html(editor.Document));
            Assert.True(EditorTopicos.Desfazer(editor));
            Assert.Equal("", EditorRico.Html(editor.Document));
        });
    }

    [Fact]
    public void Colar_texto_sem_marcadores_poe_um_paragrafo_por_linha_no_lugar_do_cursor()
    {
        NoSta(() =>
        {
            var editor = Editor("<p>Antes.</p>");
            EditorTopicos.Colar(editor, "Linha um\nLinha dois\u2028Linha três");
            Assert.Equal("<p>Antes.</p><p>Linha um</p><p>Linha dois</p><p>Linha três</p>", EditorRico.Html(editor.Document));
        });
    }

    [Fact]
    public void Topicos_ligam_em_todas_as_linhas_escolhidas_e_desligam_em_todas()
    {
        NoSta(() =>
        {
            var editor = Editor("<p>Um</p><p>Dois</p><p>Três</p>");
            editor.SelectAll();
            EditorTopicos.AlternarLista(editor, TipoDeBloco.Topico);
            Assert.Equal("<ul><li>Um</li><li>Dois</li><li>Três</li></ul>", EditorRico.Html(editor.Document));
            editor.SelectAll();
            EditorTopicos.AlternarLista(editor, TipoDeBloco.Topico);
            Assert.Equal("<p>Um</p><p>Dois</p><p>Três</p>", EditorRico.Html(editor.Document));

            // Mistura (uma em topico, outras nao): todas viram topico, nunca alterna uma por uma.
            editor.Document = EditorRico.Documento("<ul><li>Um</li></ul><p>Dois</p>");
            editor.SelectAll();
            EditorTopicos.AlternarLista(editor, TipoDeBloco.Topico);
            Assert.Equal("<ul><li>Um</li><li>Dois</li></ul>", EditorRico.Html(editor.Document));
        });
    }

    [Fact]
    public void Enter_em_topico_vazio_e_backspace_no_comeco_saem_da_lista()
    {
        NoSta(() =>
        {
            var editor = Editor("<ul><li>Um</li><li>Dois</li></ul>");
            var dois = editor.Document.Blocks.OfType<List>().Single().ListItems.Last().Blocks.OfType<Paragraph>().Single();
            editor.CaretPosition = dois.ContentStart.GetPositionAtOffset(0, LogicalDirection.Forward)!; // o cursor no comeco do "Dois", nao no fim do "Um"
            string onde = $"cursor no paragrafo '{(editor.CaretPosition.Paragraph is { } cp ? new TextRange(cp.ContentStart, cp.ContentEnd).Text : "(nenhum)")}', " +
                $"antes '{(editor.CaretPosition.Paragraph is { } cp2 ? new TextRange(cp2.ContentStart, editor.CaretPosition).Text : "")}', selecao vazia {editor.Selection.IsEmpty}";
            Assert.True(EditorTopicos.Tecla(editor, Key.Back, ModifierKeys.None), onde);
            Assert.Equal("<ul><li>Um</li></ul><p>Dois</p>", EditorRico.Html(editor.Document));

            // Enter no fim do topico abre outro (o do WPF); Enter de novo, no topico vazio, sai da lista.
            editor.Document = EditorRico.Documento("<ul><li>Um</li></ul>");
            editor.CaretPosition = editor.Document.Blocks.OfType<List>().Single().ListItems.First().Blocks.OfType<Paragraph>().Single().ContentEnd;
            editor.CaretPosition = editor.CaretPosition.InsertParagraphBreak(); // o Enter do WPF (o comando precisa de foco, e o teste nao tem janela)
            Assert.Equal(2, editor.Document.Blocks.OfType<List>().Single().ListItems.Count);
            Assert.True(EditorTopicos.Tecla(editor, Key.Enter, ModifierKeys.None));
            Assert.IsType<Paragraph>(editor.Document.Blocks.LastBlock);
            Assert.True(EditorTopicos.Desfazer(editor)); // o Desfazer volta o topico vazio
            Assert.Equal(2, editor.Document.Blocks.OfType<List>().Single().ListItems.Count);

            // Shift+Enter dentro do topico: linha nova sem marcador.
            editor.Document = EditorRico.Documento("<ul><li>Um</li></ul>");
            editor.CaretPosition = editor.Document.Blocks.OfType<List>().Single().ListItems.First().Blocks.OfType<Paragraph>().Single().ContentEnd;
            Assert.True(EditorTopicos.Tecla(editor, Key.Enter, ModifierKeys.Shift));
            editor.CaretPosition.InsertTextInRun("Solto");
            Assert.Equal("<ul><li>Um</li></ul><p>Solto</p>", EditorRico.Html(editor.Document));
        });
    }

    [Fact]
    public void Traco_e_espaco_no_comeco_vira_topico_e_quebra_de_linha_vira_paragrafo()
    {
        NoSta(() =>
        {
            var editor = Editor("<p>-</p>");
            editor.CaretPosition = editor.Document.Blocks.OfType<Paragraph>().Single().ContentEnd;
            Assert.True(EditorTopicos.Autoformatar(editor));
            Assert.IsType<List>(editor.Document.Blocks.FirstBlock);

            var doc = new FlowDocument();
            var p = new Paragraph();
            p.Inlines.Add(new Run("Primeira"));
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new Run("Segunda"));
            doc.Blocks.Add(p);
            Assert.Equal("<p>Primeira</p><p>Segunda</p>", EditorRico.Html(doc));
        });
    }

    [Fact]
    public void Inserir_itens_poe_so_os_topicos_sem_titulo()
    {
        NoSta(() =>
        {
            var editor = Editor("<p>Vistoria.</p>");
            EditorTopicos.Inserir(editor, [new BlocoRico(TipoDeBloco.Topico, 0, [new TrechoRico("Cobertura · Bloco B")]), new BlocoRico(TipoDeBloco.Topico, 0, [new TrechoRico("Pintura")])]);
            Assert.Equal("<p>Vistoria.</p><ul><li>Cobertura · Bloco B</li><li>Pintura</li></ul>", EditorRico.Html(editor.Document));
        });
    }
}
