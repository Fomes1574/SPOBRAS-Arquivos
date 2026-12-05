using System.Diagnostics;
using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Spobras.Documentos.Pdf;

namespace Spobras.Documentos.Tests;

/// <summary>Editar PDF: paginas, itens por cima (em pagina girada e com caixa deslocada), carimbo, formularios, achatar e avisos.</summary>
public class EdicaoPdfTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-edicao-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Em(string nome) => Path.Combine(_pasta, nome);

    /// <summary>PDF com uma pagina por texto ("P1", "P2"...), cada uma com o texto no alto a esquerda.</summary>
    private string Numerado(string nome, int paginas, Action<PdfPage, int>? ajustar = null)
    {
        FontesPdf.Garantir();
        var fonte = new XFont(FontesPdf.Familia, 14);
        using var doc = new PdfDocument();
        for (int i = 0; i < paginas; i++)
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using (var g = XGraphics.FromPdfPage(p))
            {
                g.DrawString($"Pagina{i + 1}", fonte, XBrushes.Black, 40, 40);
            }

            ajustar?.Invoke(p, i);
        }

        string caminho = Em(nome);
        doc.Save(caminho);
        return caminho;
    }

    private static string Textos(string pdf)
    {
        using var v = DocumentoVisualizado.Abrir(pdf);
        return string.Join(" ", Enumerable.Range(0, v.Paginas).Select(i => v.Texto(i).Trim()));
    }

    /// <summary>Centro dos pixels escuros (em pontos, escala 1) dentro de uma janela da pagina desenhada.</summary>
    private static (double X, double Y)? Escuro(DocumentoVisualizado v, int pagina, double x0 = 0, double y0 = 0, double x1 = 1e9, double y1 = 1e9)
    {
        var img = v.Desenhar(pagina, 1);
        long sx = 0, sy = 0, n = 0;
        for (int y = Math.Max(0, (int)y0); y < Math.Min(img.Altura, y1); y++)
        {
            for (int x = Math.Max(0, (int)x0); x < Math.Min(img.Largura, x1); x++)
            {
                int i = y * img.Passo + x * 4;
                if (img.Pixels[i] < 80 && img.Pixels[i + 1] < 80 && img.Pixels[i + 2] < 80)
                {
                    sx += x;
                    sy += y;
                    n++;
                }
            }
        }

        return n == 0 ? null : ((double)sx / n, (double)sy / n);
    }

    [Fact]
    public void Reordena_gira_duplica_apaga_e_insere_paginas_sem_mexer_no_original()
    {
        string a = Numerado("a.pdf", 4);
        string b = Numerado("b.pdf", 2);
        byte[] antes = SHA256.HashData(File.ReadAllBytes(a));
        var edicao = new EdicaoPdf(
        [
            new PaginaEdicao { Arquivo = a, Pagina = 3 },
            new PaginaEdicao { Arquivo = a, Pagina = 0, Giro = 90 },
            new PaginaEdicao { Arquivo = a, Pagina = 0, Giro = 180 }, // duplicada
            PaginaEdicao.EmBranco(),
            new PaginaEdicao { Arquivo = b, Pagina = 1, Giro = -90 },
            // a pagina 2 e 3 de "a" foram apagadas
        ]);

        string saida = Em("editado.pdf");
        Assert.Equal(5, EditorPdf.Gravar(edicao, saida));

        Assert.Equal(antes, SHA256.HashData(File.ReadAllBytes(a)));
        Assert.Equal("Pagina4 Pagina1 Pagina1  Pagina2", Textos(saida));
        using var v = DocumentoVisualizado.Abrir(saida);
        Assert.True(v.Tamanho(0).Altura > v.Tamanho(0).Largura);
        Assert.True(v.Tamanho(1).Largura > v.Tamanho(1).Altura, "girada 90");
        Assert.True(v.Tamanho(4).Largura > v.Tamanho(4).Altura, "girada -90 (270)");
        Assert.Equal(0, v.Letras(3));

        // Nunca sobrescreve e nao aceita ficar sem paginas.
        Assert.Throws<IOException>(() => EditorPdf.Gravar(edicao, saida));
        Assert.Throws<PdfInvalidoException>(() => EditorPdf.Gravar(new EdicaoPdf([]), Em("vazio.pdf")));
        Assert.False(File.Exists(Em("vazio.pdf")));
        Assert.Empty(Directory.GetFiles(_pasta, "*.parcial*"));
    }

    public static TheoryData<int, int, bool> Giros()
    {
        var dados = new TheoryData<int, int, bool>();
        foreach (int doPdf in new[] { 0, 90, 180, 270 })
        {
            foreach (int daEdicao in new[] { 0, 90, 270 })
            {
                dados.Add(doPdf, daEdicao, doPdf == 90);
            }
        }

        dados.Add(0, 0, true);
        dados.Add(180, 90, true);
        return dados;
    }

    [Theory]
    [MemberData(nameof(Giros))]
    public void Item_por_cima_fica_onde_foi_posto_em_pagina_girada_e_com_caixa_deslocada(int giroDoPdf, int giroDaEdicao, bool caixaDeslocada)
    {
        string origem = Em("girada.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            if (caixaDeslocada)
            {
                p.MediaBox = new PdfRectangle(new XPoint(100, 200), new XPoint(695, 1042));
                p.Elements.SetRectangle("/CropBox", new PdfRectangle(new XPoint(120, 220), new XPoint(675, 1022)));
            }

            p.Rotate = giroDoPdf;
            doc.Save(origem);
        }

        // Ponto preto a 60 pontos da esquerda e 100 do alto da pagina como aparece na edicao.
        var edicao = new EdicaoPdf([new PaginaEdicao { Arquivo = origem, Giro = giroDaEdicao }])
        {
            Itens = [new MarcaSobre(0, 50, 90, 20, 20, TipoMarca.Ponto)],
        };
        string saida = Em($"marca-{giroDoPdf}-{giroDaEdicao}-{caixaDeslocada}.pdf");
        EditorPdf.Gravar(edicao, saida);

        using var v = DocumentoVisualizado.Abrir(saida);
        var centro = Escuro(v, 0);
        Assert.NotNull(centro);
        Assert.InRange(centro.Value.X, 57, 63);
        Assert.InRange(centro.Value.Y, 97, 103);
    }

    [Fact]
    public void Texto_por_cima_vira_texto_do_pdf_no_lugar_certo_e_corretivo_cobre_o_que_havia()
    {
        string origem = Numerado("texto.pdf", 1, (p, _) => p.Rotate = 90);
        var edicao = new EdicaoPdf([new PaginaEdicao { Arquivo = origem }])
        {
            Itens =
            [
                new TextoSobre(0, 300, 200, 300, 40, "Recebido em 05/12/2026 pela EMEF Alfa") { Tamanho = 12, Negrito = true, Cor = "1565C0" },
                new CorretivoSobre(0, 770, 20, 72, 110, "Corrigido") { Tamanho = 8 }, // cobre "Pagina1", que na pagina girada fica em pe a direita
                new FormaSobre(0, 100, 300, 200, 100, TipoForma.Realce) { Cor = "FFEB3B" },
                new FormaSobre(0, 0, 0, 0, 0, TipoForma.Seta) { Pontos = [(400, 400), (600, 450)] },
                new FormaSobre(0, 0, 0, 0, 0, TipoForma.Livre) { Pontos = [(100, 500), (120, 520), (140, 505), (160, 530)] },
                new MarcaSobre(0, 700, 100, 24, 24, TipoMarca.Certo),
                new MarcaSobre(0, 740, 100, 24, 24, TipoMarca.Errado) { Cor = "C62828" },
            ],
        };
        string saida = Em("texto-editado.pdf");
        EditorPdf.Gravar(edicao, saida);
        DocumentoVisualizado Numerada() => DocumentoVisualizado.Abrir(origem);

        using var v = DocumentoVisualizado.Abrir(saida);
        var achado = Assert.Single(v.Buscar("Recebido em 05/12/2026"));
        var r = achado.Retangulos[0];
        Assert.InRange(r.X, 298, 310);
        Assert.InRange(r.Y, 198, 220);
        Assert.Single(v.Buscar("Corrigido"));
        // O texto antigo continua por baixo (por isso a tela avisa), mas no papel some: o canto fica branco.
        Assert.Contains("Pagina1", v.Texto(0));
        Assert.NotNull(Escuro(Numerada(), 0, 772, 38, 842, 128));
        Assert.Null(Escuro(v, 0, 772, 38, 842, 128));
        Assert.NotNull(Escuro(v, 0, 700, 100, 764, 124));
    }

    [Fact]
    public void Carimbo_mostra_so_as_linhas_preenchidas_e_escala_sem_deformar()
    {
        var completo = new CarimboIdentificacao { Nome = "Fulano Exemplo", Cargo = "Engenheiro Civil", RotuloDocumento = "CREA", NumeroDocumento = "0000000" };
        var soNome = completo with { Cargo = " ", NumeroDocumento = "" };
        var vazio = new CarimboIdentificacao();
        var semRotulo = completo with { RotuloDocumento = "", Letra = TamanhoLetraCarimbo.Grande };

        Assert.Equal(["Fulano Exemplo", "Engenheiro Civil", "CREA: 0000000"], completo.Linhas().Select(l => l.Texto));
        Assert.True(completo.Linhas()[0].Negrito);
        Assert.Equal(["Fulano Exemplo"], soNome.Linhas().Select(l => l.Texto));
        Assert.Empty(vazio.Linhas());
        Assert.Equal("0000000", semRotulo.Linhas()[2].Texto);
        Assert.True(soNome.Medir().Altura < completo.Medir().Altura, "linha vazia nao deixa espaco");
        Assert.True(vazio.Medir().Altura > 0, "sem linhas sobra o espaco de assinar");
        Assert.True(semRotulo.Medir().Largura > completo.Medir().Largura);

        string origem = Numerado("carimbo.pdf", 2);
        var (w, h) = completo.Medir();
        var edicao = new EdicaoPdf([new PaginaEdicao { Arquivo = origem }, new PaginaEdicao { Arquivo = origem, Pagina = 1 }])
        {
            Itens =
            [
                new CarimboSobre(0, 300, 600, w, h, completo),
                new CarimboSobre(1, 300, 600, w * 2, h * 2, soNome with { Moldura = false, LinhaAssinatura = false }),
            ],
        };
        string saida = Em("carimbado.pdf");
        EditorPdf.Gravar(edicao, saida);

        using var v = DocumentoVisualizado.Abrir(saida);
        Assert.Contains("CREA: 0000000", v.Texto(0));
        Assert.Contains("Engenheiro Civil", v.Texto(0));
        Assert.DoesNotContain("CREA", v.Texto(1));
        Assert.DoesNotContain("Engenheiro", v.Texto(1));
        var nome = v.Buscar("Fulano Exemplo").Single(b => b.Pagina == 1).Retangulos[0];
        var nome1 = v.Buscar("Fulano Exemplo").Single(b => b.Pagina == 0).Retangulos[0];
        Assert.InRange(nome.Altura / nome1.Altura, 1.7, 2.3); // escalou o dobro, sem deformar
        // Moldura: borda escura em volta do carimbo da pagina 1.
        Assert.NotNull(Escuro(v, 0, 299, 599, 302, 600 + h));
        Assert.Null(Escuro(v, 1, 299, 599, 302, 600 + 2 * h));
    }

    /// <summary>PDF com um campo de texto, uma caixa de marcar e uma anotacao de nota, montados a mao.</summary>
    private string ComFormulario()
    {
        FontesPdf.Garantir();
        using var doc = new PdfDocument();
        var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        using (var g = XGraphics.FromPdfPage(p))
        {
            g.DrawString("Ficha de vistoria", new XFont(FontesPdf.Familia, 14), XBrushes.Black, 40, 40);
        }

        var fonte = new PdfDictionary(doc);
        fonte.Elements.SetName("/Type", "/Font");
        fonte.Elements.SetName("/Subtype", "/Type1");
        fonte.Elements.SetName("/BaseFont", "/Helvetica");
        fonte.Elements.SetName("/Encoding", "/WinAnsiEncoding");
        doc.Internals.AddObject(fonte);

        PdfDictionary Widget(string nome, string tipo, PdfRectangle ret)
        {
            var w = new PdfDictionary(doc);
            w.Elements.SetName("/Type", "/Annot");
            w.Elements.SetName("/Subtype", "/Widget");
            w.Elements.SetName("/FT", tipo);
            w.Elements.SetString("/T", nome);
            w.Elements.SetRectangle("/Rect", ret);
            w.Elements.SetInteger("/F", 4);
            w.Elements.SetReference("/P", p);
            doc.Internals.AddObject(w);
            return w;
        }

        var texto = Widget("escola", "/Tx", new PdfRectangle(new XPoint(100, 700), new XPoint(400, 720)));
        texto.Elements.SetString("/DA", "/Helv 11 Tf 0 g");
        texto.Elements.SetString("/V", "");
        var caixa = Widget("vistoriada", "/Btn", new PdfRectangle(new XPoint(100, 650), new XPoint(115, 665)));
        caixa.Elements.SetName("/V", "/Off");
        caixa.Elements.SetName("/AS", "/Off");
        // Aparencias da caixa: marcada ("Sim") e desmarcada ("Off").
        PdfDictionary Aparencia(string conteudo)
        {
            var ap = new PdfDictionary(doc);
            ap.Elements.SetName("/Type", "/XObject");
            ap.Elements.SetName("/Subtype", "/Form");
            ap.Elements.SetRectangle("/BBox", new PdfRectangle(new XPoint(0, 0), new XPoint(15, 15)));
            ap.CreateStream(System.Text.Encoding.ASCII.GetBytes(conteudo));
            doc.Internals.AddObject(ap);
            return ap;
        }

        var normal = new PdfDictionary(doc);
        normal.Elements.SetReference("/Sim", Aparencia("0 g 2 2 11 11 re f"));
        normal.Elements.SetReference("/Off", Aparencia("0 G 0.5 0.5 14 14 re S"));
        var aps = new PdfDictionary(doc);
        aps.Elements["/N"] = normal;
        caixa.Elements["/AP"] = aps;

        var anotacoes = new PdfArray(doc);
        anotacoes.Elements.Add(texto.Reference!);
        anotacoes.Elements.Add(caixa.Reference!);
        p.Elements["/Annots"] = anotacoes;

        var form = new PdfDictionary(doc);
        var campos = new PdfArray(doc);
        campos.Elements.Add(texto.Reference!);
        campos.Elements.Add(caixa.Reference!);
        form.Elements["/Fields"] = campos;
        var dr = new PdfDictionary(doc);
        var fontes = new PdfDictionary(doc);
        fontes.Elements.SetReference("/Helv", fonte);
        dr.Elements["/Font"] = fontes;
        form.Elements["/DR"] = dr;
        form.Elements.SetString("/DA", "/Helv 11 Tf 0 g");
        doc.Internals.AddObject(form);
        doc.Internals.Catalog.Elements.SetReference("/AcroForm", form);

        // Uma nota (comentario) com aparencia de quadrado vermelho.
        var nota = new PdfDictionary(doc);
        nota.Elements.SetName("/Type", "/Annot");
        nota.Elements.SetName("/Subtype", "/Square");
        nota.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(400, 400), new XPoint(450, 450)));
        nota.Elements.SetInteger("/F", 4);
        var apNota = new PdfDictionary(doc);
        apNota.Elements["/N"] = Aparencia("0 g 0 0 15 15 re f").Reference!;
        nota.Elements["/AP"] = apNota;
        doc.Internals.AddObject(nota);
        anotacoes.Elements.Add(nota.Reference!);

        string caminho = Em("formulario.pdf");
        doc.Save(caminho);
        return caminho;
    }

    [Fact]
    public void Formulario_e_lido_preenchido_movido_e_fica_fixo_na_pagina_ao_salvar()
    {
        string origem = ComFormulario();
        var campos = FormulariosPdf.Ler(origem);

        Assert.Equal(["escola", "vistoriada"], campos.Select(c => c.Nome));
        var escola = campos[0];
        Assert.Equal(TipoCampo.Texto, escola.Tipo);
        Assert.Equal(0, escola.Pagina);
        Assert.InRange(escola.Lugar.X, 99, 101);
        Assert.InRange(escola.Lugar.Y, 841.89 - 720 - 1, 841.89 - 720 + 1); // origem no alto
        Assert.InRange(escola.Lugar.Largura, 299, 301);
        Assert.Equal(TipoCampo.Caixa, campos[1].Tipo);
        Assert.False(campos[1].Marcado);

        var edicao = new EdicaoPdf([new PaginaEdicao { Arquivo = origem }])
        {
            Campos =
            [
                new CampoAlterado(origem, "escola") { Valor = "EMEF Alfa", Lugar = new RetanguloPdf(100, 300, 300, 20) },
                new CampoAlterado(origem, "vistoriada") { Marcado = true },
            ],
        };
        string saida = Em("formulario-editado.pdf");
        EditorPdf.Gravar(edicao, saida);

        // Fixo: sem campos nem anotacoes, e o valor faz parte da pagina, no lugar novo.
        Assert.Empty(FormulariosPdf.Ler(saida));
        using (var doc = PdfReader.Open(saida, PdfDocumentOpenMode.Import))
        {
            Assert.Empty(doc.Pages[0].Annotations);
        }

        using var v = DocumentoVisualizado.Abrir(saida);
        var achado = Assert.Single(v.Buscar("EMEF Alfa")).Retangulos[0];
        Assert.InRange(achado.Y, 295, 325);
        Assert.NotNull(Escuro(v, 0, 101, 841.89 - 663, 114, 841.89 - 652)); // caixa marcada (quadrado cheio)
        Assert.NotNull(Escuro(v, 0, 405, 841.89 - 445, 445, 841.89 - 405)); // a nota virou desenho da pagina
    }

    /// <summary>Grupo de botoes de opcao "situacao" com as opcoes "Boa" (x 100) e "Ruim" (x 200), nenhuma escolhida.</summary>
    private string ComOpcoes()
    {
        using var doc = new PdfDocument();
        var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
        PdfDictionary Aparencia(string conteudo)
        {
            var ap = new PdfDictionary(doc);
            ap.Elements.SetName("/Type", "/XObject");
            ap.Elements.SetName("/Subtype", "/Form");
            ap.Elements.SetRectangle("/BBox", new PdfRectangle(new XPoint(0, 0), new XPoint(15, 15)));
            ap.CreateStream(System.Text.Encoding.ASCII.GetBytes(conteudo));
            doc.Internals.AddObject(ap);
            return ap;
        }

        var grupo = new PdfDictionary(doc);
        grupo.Elements.SetName("/FT", "/Btn");
        grupo.Elements.SetString("/T", "situacao");
        grupo.Elements.SetInteger("/Ff", 1 << 15);
        grupo.Elements.SetName("/V", "/Off");
        doc.Internals.AddObject(grupo);
        var filhos = new PdfArray(doc);
        var anotacoes = new PdfArray(doc);
        foreach (var (nome, x) in new[] { ("Boa", 100), ("Ruim", 200) })
        {
            var w = new PdfDictionary(doc);
            w.Elements.SetName("/Type", "/Annot");
            w.Elements.SetName("/Subtype", "/Widget");
            w.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(x, 600), new XPoint(x + 15, 615)));
            w.Elements.SetInteger("/F", 4);
            w.Elements.SetReference("/P", p);
            w.Elements.SetName("/AS", "/Off");
            var normal = new PdfDictionary(doc);
            normal.Elements.SetReference("/" + nome, Aparencia("0 g 2 2 11 11 re f"));
            normal.Elements.SetReference("/Off", Aparencia("0.7 G 0.5 0.5 14 14 re S"));
            var aps = new PdfDictionary(doc);
            aps.Elements["/N"] = normal;
            w.Elements["/AP"] = aps;
            doc.Internals.AddObject(w);
            w.Elements.SetReference("/Parent", grupo);
            filhos.Elements.Add(w.Reference!);
            anotacoes.Elements.Add(w.Reference!);
        }

        grupo.Elements["/Kids"] = filhos;
        p.Elements["/Annots"] = anotacoes;
        var form = new PdfDictionary(doc);
        var campos = new PdfArray(doc);
        campos.Elements.Add(grupo.Reference!);
        form.Elements["/Fields"] = campos;
        doc.Internals.AddObject(form);
        doc.Internals.Catalog.Elements.SetReference("/AcroForm", form);
        string caminho = Em("opcoes.pdf");
        doc.Save(caminho);
        return caminho;
    }

    [Fact]
    public void Botao_de_opcao_tem_um_lugar_por_opcao_e_escolher_liga_so_a_escolhida()
    {
        string origem = ComOpcoes();
        var campos = FormulariosPdf.Ler(origem);

        Assert.Equal(2, campos.Count);
        Assert.All(campos, c => Assert.Equal(TipoCampo.Opcao, c.Tipo));
        Assert.Equal(["Boa", "Ruim"], campos.Select(c => c.Opcoes.Single()));
        Assert.All(campos, c => Assert.False(c.Marcado));

        string saida = Em("opcoes-editado.pdf");
        EditorPdf.Gravar(new EdicaoPdf([new PaginaEdicao { Arquivo = origem }])
        {
            Campos = [new CampoAlterado(origem, "situacao") { Valor = "Ruim" }],
        }, saida);

        Assert.Empty(FormulariosPdf.Ler(saida));
        using var v = DocumentoVisualizado.Abrir(saida);
        Assert.NotNull(Escuro(v, 0, 202, 841.89 - 613, 213, 841.89 - 602)); // Ruim ligada
        Assert.Null(Escuro(v, 0, 102, 841.89 - 613, 113, 841.89 - 602)); // Boa desligada
    }

    [Fact]
    public void Avisa_documento_oficial_sem_bloquear()
    {
        FontesPdf.Garantir();
        string Pdf(string nome, string texto)
        {
            using var doc = new PdfDocument();
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using (var g = XGraphics.FromPdfPage(p))
            {
                g.DrawString(texto, new XFont(FontesPdf.Familia, 9), XBrushes.Black, 40, 800);
            }

            string c = Em(nome);
            doc.Save(c);
            return c;
        }

        Assert.Empty(AvisosPdf.Verificar(Pdf("comum.pdf", "Ofício comum, sem assinatura.")));
        Assert.Equal([AvisosPdf.CodigoDoSei], AvisosPdf.Verificar(Pdf("sei.pdf", "A autenticidade deste documento pode ser conferida informando o código verificador 0000000 e o código CRC ABCD1234.")));
        Assert.Equal([AvisosPdf.AssinaturaNoTexto], AvisosPdf.Verificar(Pdf("assinado.pdf", "Assinado de forma digital por FULANO EXEMPLO")));

        string comCampo = Em("sig.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            var form = new PdfDictionary(doc);
            form.Elements.SetInteger("/SigFlags", 3);
            form.Elements["/Fields"] = new PdfArray(doc);
            doc.Internals.AddObject(form);
            doc.Internals.Catalog.Elements.SetReference("/AcroForm", form);
            doc.Save(comCampo);
        }

        Assert.Equal([AvisosPdf.AssinaturaNoArquivo], AvisosPdf.Verificar(comCampo));
    }

    [Fact]
    public void Imagem_por_cima_entra_virada_pelo_exif_e_no_tamanho_do_retangulo()
    {
        string foto = Em("logo.png");
        using (var b = new SkiaSharp.SKBitmap(200, 100))
        {
            b.Erase(SkiaSharp.SKColors.Black);
            using var img = SkiaSharp.SKImage.FromBitmap(b);
            File.WriteAllBytes(foto, img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray());
        }

        string origem = Numerado("img.pdf", 1);
        string saida = Em("img-editado.pdf");
        EditorPdf.Gravar(new EdicaoPdf([new PaginaEdicao { Arquivo = origem }]) { Itens = [new ImagemSobre(0, 200, 400, 100, 50, foto)] }, saida);

        using var v = DocumentoVisualizado.Abrir(saida);
        var c = Escuro(v, 0, 150, 350, 350, 500);
        Assert.NotNull(c);
        Assert.InRange(c.Value.X, 247, 253);
        Assert.InRange(c.Value.Y, 422, 428);
    }

    [Fact]
    public void Estresse_pdf_grande_reordenado_girado_e_com_item_em_toda_pagina()
    {
        int paginas = Environment.GetEnvironmentVariable("SPOBRAS_ESTRESSE") == "1" ? 500 : 60;
        string origem = Numerado("grande.pdf", paginas);
        var ordem = Enumerable.Range(0, paginas).Reverse().Select((p, i) => new PaginaEdicao { Arquivo = origem, Pagina = p, Giro = i % 4 * 90 }).ToList();
        var itens = Enumerable.Range(0, paginas).Select(i => (ItemSobre)new TextoSobre(i, 40, 80, 200, 20, $"Conferido {i + 1}")).ToList();
        var relogio = Stopwatch.StartNew();
        string saida = Em("grande-editado.pdf");
        Assert.Equal(paginas, EditorPdf.Gravar(new EdicaoPdf(ordem) { Itens = itens }, saida));
        relogio.Stop();

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(paginas / 5.0 + 10), $"{relogio.Elapsed.TotalSeconds:0.0} s");
        using var v = DocumentoVisualizado.Abrir(saida);
        Assert.Equal(paginas, v.Paginas);
        Assert.Contains($"Pagina{paginas}", v.Texto(0));
        Assert.Contains("Conferido 1", v.Texto(0));
        Assert.Contains("Pagina1", v.Texto(paginas - 1));
    }
}
