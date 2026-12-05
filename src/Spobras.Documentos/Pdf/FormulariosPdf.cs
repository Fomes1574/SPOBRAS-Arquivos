using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.AcroForms;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Spobras.Documentos.Pdf;

/// <summary>
/// Campos de formulario do PDF: lista, preenche e muda o lugar. Ao salvar a edicao, os campos ficam fixos na pagina
/// (achatados pelo PDFium). Assinatura e botao de acao nao entram na lista.
/// </summary>
public static class FormulariosPdf
{
    public static IReadOnlyList<CampoFormulario> Ler(string caminho)
    {
        using var doc = FerramentasPdf.Abrir(caminho, PdfDocumentOpenMode.Import);
        return Ler(doc);
    }

    private static List<CampoFormulario> Ler(PdfDocument doc)
    {
        var campos = new List<CampoFormulario>();
        var raiz = doc.Internals.Catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields");
        if (raiz is null)
        {
            return campos;
        }

        var paginaDe = PaginasDosWidgets(doc);
        foreach (var item in raiz.Elements)
        {
            if (Dicionario(item) is { } d)
            {
                Visitar(doc, d, "", null, campos, paginaDe, 0);
            }
        }

        return campos;
    }

    private static PdfDictionary? Dicionario(PdfItem? item) => item switch
    {
        PdfReference r => r.Value as PdfDictionary,
        PdfDictionary d => d,
        _ => null,
    };

    /// <summary>Pagina de cada widget. A chave e o numero do objeto no PDF: o PDFsharp troca o objeto C# ao tipar o campo.</summary>
    private static Dictionary<object, int> PaginasDosWidgets(PdfDocument doc)
    {
        var mapa = new Dictionary<object, int>(new ChaveDoObjeto());
        for (int i = 0; i < doc.PageCount; i++)
        {
            var anotacoes = doc.Pages[i].Elements.GetArray("/Annots");
            if (anotacoes is null)
            {
                continue;
            }

            foreach (var a in anotacoes.Elements)
            {
                if (Dicionario(a) is { } d)
                {
                    mapa.TryAdd(d, i);
                }
            }
        }

        return mapa;
    }

    private static void Visitar(PdfDocument doc, PdfDictionary campo, string pai, string? tipoHerdado, List<CampoFormulario> campos, Dictionary<object, int> paginaDe, int nivel)
    {
        if (nivel > 20)
        {
            return;
        }

        string parte = campo.Elements.GetString("/T");
        string nome = parte.Length == 0 ? pai : pai.Length == 0 ? parte : pai + "." + parte;
        string? tipo = campo.Elements.GetName("/FT") is { Length: > 0 } ft ? ft : tipoHerdado;
        var filhos = campo.Elements.GetArray("/Kids");
        var filhosComNome = filhos?.Elements.Select(Dicionario).Where(k => k is not null && k.Elements.ContainsKey("/T")).ToList() ?? [];
        if (filhosComNome.Count > 0)
        {
            foreach (var k in filhosComNome)
            {
                Visitar(doc, k!, nome, tipo, campos, paginaDe, nivel + 1);
            }

            return;
        }

        // Campo final: os widgets sao ele mesmo ou os filhos sem nome.
        var widgets = filhos is null ? [campo] : filhos.Elements.Select(Dicionario).Where(k => k is not null).Select(k => k!).ToList();
        int bandeiras = Herdado(campo, "/Ff") is PdfInteger ff ? ff.Value : 0;
        TipoCampo? t = tipo switch
        {
            "/Tx" => TipoCampo.Texto,
            "/Ch" => TipoCampo.Escolha,
            "/Btn" when (bandeiras & (1 << 16)) != 0 => null, // botao de acao
            "/Btn" when (bandeiras & (1 << 15)) != 0 => TipoCampo.Opcao,
            "/Btn" => TipoCampo.Caixa,
            _ => null, // assinatura e desconhecidos
        };
        if (t is null || nome.Length == 0)
        {
            return;
        }

        var valorItem = Herdado(campo, "/V");
        string valor = valorItem switch
        {
            PdfString s => s.Value,
            PdfName n => n.Value.TrimStart('/'),
            _ => "",
        };
        bool marcado = t is TipoCampo.Caixa or TipoCampo.Opcao && valor.Length > 0 && valor != "Off";
        var opcoes = new List<string>();
        if (Herdado(campo, "/Opt") is PdfArray opt)
        {
            foreach (var o in opt.Elements)
            {
                opcoes.Add(o switch
                {
                    PdfString s => s.Value,
                    PdfArray par when par.Elements.Count > 1 && par.Elements[1] is PdfString s2 => s2.Value,
                    _ => o.ToString() ?? "",
                });
            }
        }

        foreach (var w in widgets)
        {
            if (!paginaDe.TryGetValue(w, out int pagina))
            {
                continue;
            }

            var r = w.Elements.GetRectangle("/Rect");
            var geo = Geometria.De(doc.Pages[pagina]);
            var (ax, ay) = geo.DoPdf(Math.Min(r.X1, r.X2), Math.Max(r.Y1, r.Y2));
            var (bx, by) = geo.DoPdf(Math.Max(r.X1, r.X2), Math.Min(r.Y1, r.Y2));
            // Botao de opcao: cada lugar e uma opcao, com o nome do estado "ligado" da aparencia.
            var opcoesDoLugar = t == TipoCampo.Opcao && Ligado(w) is { } ligado ? [ligado] : opcoes;
            bool marcadoAqui = t == TipoCampo.Opcao ? opcoesDoLugar.Count > 0 && opcoesDoLugar[0] == valor : marcado;
            campos.Add(new CampoFormulario(nome, t.Value, valor, marcadoAqui, pagina,
                new RetanguloPdf(Math.Min(ax, bx), Math.Min(ay, by), Math.Abs(bx - ax), Math.Abs(by - ay)), opcoesDoLugar));
            if (t != TipoCampo.Opcao)
            {
                break; // um lugar por campo; botoes de opcao tem um por opcao
            }
        }
    }

    /// <summary>Nome do estado "ligado" de uma caixa ou botao de opcao (a chave da aparencia que nao e /Off).</summary>
    private static string? Ligado(PdfDictionary widget)
    {
        var normal = Dicionario(widget.Elements.GetDictionary("/AP")?.Elements["/N"]);
        return normal?.Elements.Keys.Select(k => k.TrimStart('/')).FirstOrDefault(k => k != "Off");
    }

    private sealed class ChaveDoObjeto : IEqualityComparer<object>
    {
        private static object Chave(object o) => o is PdfDictionary { Reference: { } r } ? r.ObjectID : o;

        public new bool Equals(object? x, object? y) => x is not null && y is not null
            && (ReferenceEquals(x, y) || Chave(x) is var a && Chave(y) is var b && a is PdfObjectID && a.Equals(b));

        public int GetHashCode(object o) => Chave(o) is PdfObjectID id ? id.GetHashCode() : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }

    private static PdfItem? Herdado(PdfDictionary d, string chave)
    {
        for (var atual = d; atual is not null; atual = Dicionario(atual.Elements["/Parent"]))
        {
            if (atual.Elements[chave] is { } v)
            {
                return v is PdfReference r ? r.Value : v;
            }
        }

        return null;
    }

    /// <summary>Aplica valores e lugares novos e devolve o PDF alterado (em memoria; o arquivo original nao muda).</summary>
    internal static byte[] Aplicar(byte[] pdf, string nome, IReadOnlyList<CampoAlterado> alteracoes)
    {
        PdfDocument doc;
        try
        {
            doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex is PdfReaderException or InvalidOperationException or FormatException or ArgumentException or NotSupportedException)
        {
            throw new PdfInvalidoException($"\"{nome}\" não pôde ser aberto para preencher o formulário: {ex.Message}");
        }

        using (doc)
        {
            var form = doc.AcroForm;
            if (form is null)
            {
                return pdf;
            }

            var paginaDe = PaginasDosWidgets(doc);
            foreach (var a in alteracoes)
            {
                var campo = Achar(form.Fields, a.Nome);
                if (campo is null)
                {
                    continue;
                }

                if (a.Valor is not null)
                {
                    switch (campo)
                    {
                        case PdfTextField texto:
                            texto.Text = a.Valor;
                            break;
                        case PdfComboBoxField or PdfListBoxField:
                            campo.Elements.SetString("/V", a.Valor);
                            break;
                    }
                }

                if (a.Marcado is { } marcado && campo is PdfCheckBoxField caixa)
                {
                    caixa.Checked = marcado;
                }

                if (a.Valor is { Length: > 0 } escolha && campo is PdfRadioButtonField)
                {
                    // Liga a opcao escolhida e desliga as outras (pela aparencia de cada lugar).
                    campo.Elements.SetName("/V", "/" + escolha);
                    var lugares = campo.Elements.GetArray("/Kids")?.Elements.Select(Dicionario).Where(k => k is not null).Select(k => k!).ToList() ?? [campo];
                    foreach (var w in lugares)
                    {
                        w.Elements.SetName("/AS", Ligado(w) == escolha ? "/" + escolha : "/Off");
                    }
                }

                if (a.Lugar is { } lugar)
                {
                    var widget = campo.Elements.ContainsKey("/Rect") ? campo : Dicionario(campo.Elements.GetArray("/Kids")?.Elements.FirstOrDefault());
                    if (widget is not null && paginaDe.TryGetValue(widget, out int pagina))
                    {
                        // O lugar vem na pagina como aparece na edicao (com o giro da edicao somado ao do PDF).
                        var baseGeo = Geometria.De(doc.Pages[pagina]);
                        var geo = baseGeo with { Giro = EditorPdf.Normalizar(baseGeo.Giro + a.GiroDaPagina) };
                        var (x1, y1) = geo.ParaPdf(lugar.X, lugar.Y);
                        var (x2, y2) = geo.ParaPdf(lugar.X + lugar.Largura, lugar.Y + lugar.Altura);
                        widget.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(Math.Min(x1, x2), Math.Min(y1, y2)), new XPoint(Math.Max(x1, x2), Math.Max(y1, y2))));
                    }
                }
            }

            // Escolhas e campos sem aparencia pronta: o leitor (e o PDFium ao fixar) refaz a aparencia.
            form.Elements.SetBoolean("/NeedAppearances", true);
            var saida = new MemoryStream();
            doc.Save(saida, false);
            return saida.ToArray();
        }
    }

    private static PdfAcroField? Achar(PdfAcroField.PdfAcroFieldCollection campos, string nomeCompleto)
    {
        foreach (var nome in campos.DescendantNames)
        {
            if (nome == nomeCompleto)
            {
                return campos[nome];
            }
        }

        return null;
    }
}
