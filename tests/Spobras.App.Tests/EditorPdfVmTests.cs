using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Spobras.App.Servicos;
using Spobras.App.ViewModels;
using Spobras.Documentos.Pdf;

namespace Spobras.App.Tests;

/// <summary>Editar PDF no app: paginas, itens por cima, Desfazer/Refazer, carimbos, previa e salvar sem mexer no original.</summary>
public class EditorPdfVmTests : ComApp
{
    private string Numerado(string nome, int paginas)
    {
        FontesPdf.Garantir();
        var fonte = new XFont(FontesPdf.Familia, 14);
        string caminho = Em("Downloads", nome);
        using var doc = new PdfDocument();
        for (int i = 0; i < paginas; i++)
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using var g = XGraphics.FromPdfPage(p);
            g.DrawString($"Pagina{i + 1}", fonte, XBrushes.Black, 40, 40);
        }

        doc.Save(caminho);
        return caminho;
    }

    private EditorPdfVm Novo() => new(Dialogos, Operacoes, new ServicoCarimbos(Em("dados")), new InterfaceDireta(), Em("temp"));

    private static string Textos(string pdf)
    {
        using var v = DocumentoVisualizado.Abrir(pdf);
        return string.Join(" ", Enumerable.Range(0, v.Paginas).Select(i => v.Texto(i).Trim()));
    }

    private static string Hash(string arquivo) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(arquivo)));

    private static void Selecionar(EditorPdfVm vm, params int[] indices)
    {
        foreach (var p in vm.Visualizador.Paginas)
        {
            p.Selecionada = indices.Contains(p.Indice);
        }
    }

    private static IEnumerable<int> Ordem(EditorPdfVm vm) => vm.Estado.Paginas.Select(p => p.Pagina.Pagina + 1);

    [Fact]
    public async Task Paginas_reordenam_giram_apagam_duplicam_e_tudo_desfaz()
    {
        string pdf = Numerado("Anexo.pdf", 4);
        using var vm = Novo();
        Assert.True(await vm.AbrirAsync(pdf));
        Assert.Equal(4, vm.TotalDePaginas);
        Assert.Equal(4, vm.Visualizador.Paginas.Count);

        await vm.InverterCommand.ExecuteAsync(null);
        Assert.Equal([4, 3, 2, 1], Ordem(vm));

        Selecionar(vm, 0);
        await vm.MoverPara(4);
        Assert.Equal([3, 2, 1, 4], Ordem(vm));

        Selecionar(vm, 1);
        await vm.GirarDireitaCommand.ExecuteAsync(null);
        Assert.Equal(90, vm.Estado.Paginas[1].Pagina.Giro);
        Assert.Equal(90, vm.Visualizador.Paginas[1].Giro);

        Selecionar(vm, 0, 3);
        await vm.DuplicarCommand.ExecuteAsync(null);
        Assert.Equal([3, 3, 2, 1, 4, 4], Ordem(vm));

        Selecionar(vm, 0, 1, 2, 3, 4, 5);
        await vm.ApagarCommand.ExecuteAsync(null);
        Assert.Equal(6, vm.TotalDePaginas); // nunca apaga todas
        Assert.Contains("pelo menos uma página", vm.Mensagem);

        Selecionar(vm, 0);
        await vm.ApagarCommand.ExecuteAsync(null);
        Assert.Equal([3, 2, 1, 4, 4], Ordem(vm));

        vm.Visualizador.PaginaAtual = 0;
        await vm.InserirEmBrancoCommand.ExecuteAsync(null);
        Assert.Null(vm.Estado.Paginas[1].Pagina.Arquivo);
        Assert.Equal(6, vm.Visualizador.Paginas.Count); // a branca tambem aparece na previa

        // Desfaz tudo, passo a passo, e refaz um.
        for (int i = 0; i < 6; i++)
        {
            await vm.DesfazerCommand.ExecuteAsync(null);
        }

        Assert.False(vm.PodeDesfazer);
        Assert.Equal([1, 2, 3, 4], Ordem(vm));
        await vm.RefazerCommand.ExecuteAsync(null);
        Assert.Equal([4, 3, 2, 1], Ordem(vm));
    }

    [Fact]
    public async Task Texto_por_cima_encaixa_na_margem_e_salva_copia_editada_sem_mexer_no_original()
    {
        string pdf = Numerado("Ofício.pdf", 2);
        string antes = Hash(pdf);
        using var vm = Novo();
        await vm.AbrirAsync(pdf);

        vm.Ferramenta = FerramentaEditor.Texto;
        vm.ClicarNaPagina(38, 400); // perto da margem de 36 pontos
        var item = Assert.Single(vm.Estado.Itens);
        Assert.Equal(36, item.Item.X); // encaixou
        Assert.Equal(FerramentaEditor.Selecionar, vm.Ferramenta);
        vm.TextoSelecionado = "Conferido";
        vm.TextoSelecionado = "Conferido EMEF Alfa"; // digitar junta num passo so
        Assert.Equal("Conferido EMEF Alfa", ((TextoSobre)vm.Estado.Itens[0].Item).Texto);

        vm.ComecarGesto();
        vm.MoverItem(item.Id, 200, 300);
        vm.MoverItem(item.Id, 210, 310);
        vm.TerminarGesto();
        Assert.Equal(210, vm.Estado.Itens[0].Item.X);
        Assert.Single(vm.ItensDaPagina);

        await vm.DesfazerCommand.ExecuteAsync(null); // volta o arrasto inteiro
        Assert.Equal(36, vm.Estado.Itens[0].Item.X);
        await vm.DesfazerCommand.ExecuteAsync(null); // volta a digitacao inteira
        Assert.Equal("Texto", ((TextoSobre)vm.Estado.Itens[0].Item).Texto);
        await vm.RefazerCommand.ExecuteAsync(null);
        await vm.RefazerCommand.ExecuteAsync(null);

        await vm.SalvarCommand.ExecuteAsync(null); // primeiro mostra a previa
        Assert.True(vm.MostrandoPrevia);
        Assert.Equal(2, vm.Previa.Paginas.Count);
        await vm.SalvarCommand.ExecuteAsync(null);

        string editado = Em("Downloads", "Ofício (editado).pdf");
        Assert.Equal(editado, vm.Salvo);
        Assert.Contains("Conferido EMEF Alfa", Textos(editado));
        Assert.Equal(antes, Hash(pdf));
        Assert.Contains(Operacoes.Ultimos(), l => l.Descricao.Contains("Ofício (editado).pdf"));

        // De novo: nunca sobrescreve.
        await vm.SalvarCommand.ExecuteAsync(null);
        await vm.SalvarCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Em("Downloads", "Ofício (editado) (2).pdf")));
        Assert.Equal(antes, Hash(pdf));
    }

    [Fact]
    public async Task Carimbo_em_todas_as_paginas_e_meus_carimbos()
    {
        string pdf = Numerado("Medicao.pdf", 3);
        using var vm = Novo();
        await vm.AbrirAsync(pdf);

        vm.Carimbo = new CarimboIdentificacao { Nome = "Fulano de Tal", Cargo = "Fiscal", RotuloDocumento = "RF", NumeroDocumento = "000.000-0" };
        vm.SalvarCarimboCommand.Execute(null);
        Assert.Equal("Fulano de Tal", Assert.Single(vm.MeusCarimbos).Apelido);

        vm.OndeCarimbo = OndeCarimbo.EmTodasAsPaginas;
        vm.UsarCarimboCommand.Execute(vm.MeusCarimbos[0]);
        Assert.Equal(FerramentaEditor.Carimbo, vm.Ferramenta);
        vm.ClicarNaPagina(300, 700);
        Assert.Contains("assinatura", vm.Mensagem);

        var gravar = vm.ParaGravar();
        Assert.Equal(EditorPdf.TodasAsPaginas, Assert.Single(gravar.Itens).Pagina);

        // Na ultima: vai para a ultima pagina.
        vm.OndeCarimbo = OndeCarimbo.NaUltimaPagina;
        vm.ClicarNaPagina(300, 300);
        Assert.Equal(2, vm.Visualizador.PaginaAtual);
        Assert.Equal(2, vm.ParaGravar().Itens[1].Pagina);

        await vm.VerPreviaCommand.ExecuteAsync(null);
        await vm.SalvarCommand.ExecuteAsync(null);
        string texto = Textos(vm.Salvo!);
        Assert.Equal(4, texto.Split("Fulano de Tal").Length - 1); // 3 em todas + 1 na ultima

        // Modelo sobrevive a reabrir e a arquivo estragado; apagar pede confirmacao.
        Assert.Single(new ServicoCarimbos(Em("dados")).Listar());
        vm.ApagarCarimboCommand.Execute(vm.MeusCarimbos[0]);
        Assert.Empty(vm.MeusCarimbos);
        File.WriteAllText(Em("dados", "carimbos.json"), "{ estragado");
        Assert.Empty(new ServicoCarimbos(Em("dados")).Listar());
    }

    [Fact]
    public async Task Itens_seguem_a_pagina_quando_ela_muda_de_lugar_ou_e_apagada()
    {
        string pdf = Numerado("Laudo.pdf", 3);
        using var vm = Novo();
        await vm.AbrirAsync(pdf);
        vm.Visualizador.PaginaAtual = 1;
        vm.Ferramenta = FerramentaEditor.Certo;
        vm.ClicarNaPagina(100, 100);
        vm.ClicarNaPagina(150, 100); // a ferramenta continua (varias marcas seguidas)
        Assert.Equal(2, vm.Estado.Itens.Count);

        Selecionar(vm, 1);
        await vm.MoverPara(0);
        Assert.Equal([2, 1, 3], Ordem(vm));
        Assert.All(vm.ParaGravar().Itens, i => Assert.Equal(0, i.Pagina));

        Selecionar(vm, 0);
        await vm.GirarDireitaCommand.ExecuteAsync(null);
        var marca = vm.Estado.Itens[0].Item;
        double altura = vm.Visualizador.Paginas[1].Altura; // pagina 2 nao girada (A4 em pe)
        Assert.Equal(altura - 100, marca.X + marca.Largura / 2, 1); // em pe, no lugar girado
        Assert.Equal(100, marca.Y + marca.Altura / 2, 1);
        Assert.Equal(18, marca.Largura);

        Selecionar(vm, 0);
        await vm.ApagarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Estado.Itens);
        await vm.DesfazerCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Estado.Itens.Count);
    }

    [Fact]
    public async Task Documento_oficial_avisa_e_respeita_a_escolha()
    {
        FontesPdf.Garantir();
        string pdf = Em("Downloads", "Despacho.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using var g = XGraphics.FromPdfPage(p);
            g.DrawString("Documento assinado eletronicamente por Fulano", new XFont(FontesPdf.Familia, 10), XBrushes.Black, 40, 800);
            g.Dispose();
            doc.Save(pdf);
        }

        using var vm = Novo();
        Dialogos.Confirmacoes.Enqueue(false);
        Assert.False(await vm.AbrirAsync(pdf));
        Assert.False(vm.TemArquivo);
        Assert.Contains("Editar mesmo assim", Dialogos.ConfirmacoesPedidas[^1]);

        Dialogos.Confirmacoes.Enqueue(true);
        Assert.True(await vm.AbrirAsync(pdf));
        Assert.NotEmpty(vm.Avisos);

        // Arquivo que nao e PDF: aviso claro, sem travar.
        string falso = Criar("Downloads/falso.pdf", "nao sou pdf");
        using var outro = Novo();
        Assert.False(await outro.AbrirAsync(falso));
        Assert.NotEmpty(Dialogos.AvisosMostrados);
    }

    [Fact]
    public async Task Paginas_em_branco_ficam_so_selecionadas_e_extrair_cria_pdf_novo()
    {
        string pdf = Em("Downloads", "Digitalizado.pdf");
        FontesPdf.Garantir();
        using (var doc = new PdfDocument())
        {
            for (int i = 0; i < 4; i++)
            {
                var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
                if (i % 2 == 0)
                {
                    using var g = XGraphics.FromPdfPage(p);
                    for (int l = 0; l < 30; l++)
                    {
                        g.DrawString($"Linha {l} do texto da pagina {i + 1} com bastante tinta", new XFont(FontesPdf.Familia, 12), XBrushes.Black, 40, 60 + l * 22);
                    }
                }
            }

            doc.Save(pdf);
        }

        using var vm = Novo();
        await vm.AbrirAsync(pdf);
        await vm.ProcurarEmBrancoCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.TotalDePaginas); // nada apagado
        Assert.Equal([1, 3], vm.Visualizador.Paginas.Where(p => p.Selecionada).Select(p => p.Indice));
        Assert.Contains("revisar", vm.Mensagem);

        Selecionar(vm, 0, 2);
        Dialogos.Pastas.Enqueue(Em("Downloads"));
        await vm.ExtrairCommand.ExecuteAsync(null);
        string extraido = Em("Downloads", "Digitalizado (páginas 1, 3).pdf");
        Assert.Equal(extraido, vm.Salvo);
        using var lido = PdfReader.Open(extraido, PdfDocumentOpenMode.Import);
        Assert.Equal(2, lido.PageCount);
    }

    [Fact]
    public async Task Formulario_preenche_desfaz_e_fecha_pergunta_antes_de_perder_mudancas()
    {
        string pdf = Numerado("Ficha.pdf", 1);
        using var vm = Novo();
        await vm.AbrirAsync(pdf);
        Assert.Empty(vm.CamposDaPagina); // sem formulario

        vm.Ferramenta = FerramentaEditor.Retangulo;
        vm.ArrastarNaPagina(100, 100, 200, 160);
        var forma = Assert.IsType<FormaSobre>(Assert.Single(vm.Estado.Itens).Item);
        Assert.Equal(TipoForma.Retangulo, forma.Tipo);
        vm.Ferramenta = FerramentaEditor.Livre;
        vm.DesenharLivre([(10, 10), (20, 30), (40, 35)]);
        Assert.Equal(2, vm.Estado.Itens.Count);

        Dialogos.Confirmacoes.Enqueue(false);
        Assert.False(vm.Fechar());
        Assert.True(vm.TemArquivo);
        Dialogos.Confirmacoes.Enqueue(true);
        Assert.True(vm.Fechar());
        Assert.False(vm.TemArquivo);
        Assert.Empty(Directory.Exists(Em("temp")) ? Directory.GetFiles(Em("temp"), "previa-*") : []);
    }

    [Fact]
    public void Encaixe_puxa_para_margens_bordas_e_centro_e_nunca_deixa_fora_da_pagina()
    {
        ItemSobre Item(double x, double y) => new MarcaSobre(0, x, y, 20, 20, TipoMarca.Certo);

        Assert.Equal(36, EditorPdfVm.Encaixar(Item(40, 300), 595, 842).X);
        Assert.Equal(595 - 36 - 20, EditorPdfVm.Encaixar(Item(595 - 36 - 22, 300), 595, 842).X, 3);
        Assert.Equal(595 / 2.0 - 10, EditorPdfVm.Encaixar(Item(595 / 2.0 - 7, 300), 595, 842).X, 3);
        Assert.Equal(150, EditorPdfVm.Encaixar(Item(150, 300), 595, 842).X); // longe: fica
        Assert.Equal(585, EditorPdfVm.Encaixar(Item(5000, 300), 595, 842).X); // fora: volta
        Assert.Equal(-10, EditorPdfVm.Encaixar(Item(-500, -500), 595, 842).Y);
    }

    [Fact]
    public void Intervalos_de_paginas()
    {
        Assert.Equal("1-3, 5, 7-8", new[] { 5, 1, 2, 3, 8, 7 }.ToIntervalos());
        Assert.Equal("", Array.Empty<int>().ToIntervalos());
    }
}

/// <summary>Previa nas ferramentas da tela PDF.</summary>
public class PdfPreviaTests : ComApp
{
    private string Pdf(string nome, int paginas)
    {
        string caminho = Em("Downloads", nome);
        using var doc = new PdfDocument();
        for (int i = 0; i < paginas; i++)
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            if (i == 0)
            {
                p.Orientation = PdfSharp.PageOrientation.Landscape; // tamanhos misturados
            }
        }

        doc.Save(caminho);
        return caminho;
    }

    private PdfVm Novo() => new(Dialogos, Operacoes, Preferencias, ui: new InterfaceDireta(), carimbos: new ServicoCarimbos(Em("dados")), pastaTemporaria: Em("temp"));

    [Fact]
    public async Task Juntar_mostra_as_paginas_na_ordem_da_lista()
    {
        var vm = Novo();
        string a = Pdf("a.pdf", 2), b = Pdf("b.pdf", 3);
        vm.Adicionar([a, b]);
        vm.VerPaginas = true;
        await vm.AtualizarPreviaAsync();
        Assert.Equal(5, vm.Previa.Paginas.Count);
        Assert.Equal(a, vm.Previa.Paginas[0].Arquivo);
        Assert.True(vm.Previa.Paginas[0].Largura > vm.Previa.Paginas[0].Altura); // deitada

        vm.DescerCommand.Execute(vm.Entradas[0]);
        await vm.AtualizarPreviaAsync();
        Assert.Equal(b, vm.Previa.Paginas[0].Arquivo);
        Assert.Contains("junto", vm.TituloPrevia);
    }

    [Fact]
    public async Task Separar_clicando_nas_paginas_preenche_os_intervalos()
    {
        var vm = Novo();
        vm.Ferramenta = FerramentaPdf.Separar;
        vm.Adicionar([Pdf("Anexo.pdf", 6)]);
        vm.VerPaginas = true;
        await vm.AtualizarPreviaAsync();
        Assert.True(vm.Previa.ModoMarcar);

        foreach (int i in new[] { 0, 1, 2, 4 })
        {
            vm.Previa.ClicarMiniaturaCommand.Execute(vm.Previa.Paginas[i]);
        }

        Assert.False(vm.SepararCadaPagina);
        Assert.Equal("1-3, 5", vm.Intervalos);
        Assert.Contains(vm.Avisos, a => a.Texto.Contains("2 arquivos"));
    }

    [Fact]
    public async Task Ver_como_fica_mostra_copia_de_teste_sem_criar_arquivo_no_destino()
    {
        var vm = Novo();
        vm.Ferramenta = FerramentaPdf.LogoENumeracao;
        vm.Adicionar([Pdf("Laudo.pdf", 3)]);
        int antes = Directory.GetFiles(vm.PastaDestino).Length;

        await vm.VerComoFicaCommand.ExecuteAsync(null);
        Assert.True(vm.VerPaginas);
        Assert.NotNull(vm.CopiaDaPrevia);
        Assert.StartsWith(Em("temp"), vm.CopiaDaPrevia);
        Assert.Equal(3, vm.Previa.Paginas.Count);
        using (var lido = DocumentoVisualizado.Abrir(vm.CopiaDaPrevia!))
        {
            Assert.Contains("Página 1 de 3", lido.Texto(0));
        }

        Assert.Equal(antes, Directory.GetFiles(vm.PastaDestino).Length);

        // De novo: a copia anterior e trocada (sem acumular na pasta temporaria).
        await vm.VerComoFicaCommand.ExecuteAsync(null);
        Assert.Single(Directory.GetFiles(Em("temp"), "como-fica-*.pdf"));
    }

    [Fact]
    public async Task Para_excel_com_area_marcada_e_so_tabelas()
    {
        FontesPdf.Garantir();
        string pdf = Em("Downloads", "Medicao.pdf");
        using (var doc = new PdfDocument())
        {
            var p = doc.AddPage(new PdfPage { Size = PdfSharp.PageSize.A4 });
            using var g = XGraphics.FromPdfPage(p);
            var fonte = new XFont(FontesPdf.Familia, 10);
            g.DrawString("Texto de abertura fora da tabela.", fonte, XBrushes.Black, 60, 100);
            double[] xs = [60, 250, 440];
            double[] ys = [300, 320, 340];
            foreach (double x in xs)
            {
                g.DrawLine(XPens.Black, x, ys[0], x, ys[^1]);
            }

            foreach (double y in ys)
            {
                g.DrawLine(XPens.Black, xs[0], y, xs[^1], y);
            }

            g.DrawString("Escola", fonte, XBrushes.Black, 64, 314);
            g.DrawString("Valor", fonte, XBrushes.Black, 254, 314);
            g.DrawString("EMEF Alfa", fonte, XBrushes.Black, 64, 334);
            g.DrawString("R$ 10,00", fonte, XBrushes.Black, 254, 334);
            g.Dispose();
            doc.Save(pdf);
        }

        var vm = Novo();
        vm.Ferramenta = FerramentaPdf.ParaExcel;
        vm.Adicionar([pdf]);
        vm.MarcandoArea = true;
        Assert.True(vm.VerPaginas);
        await vm.AtualizarPreviaAsync();
        vm.MarcandoArea = true;
        Assert.True(vm.Previa.ModoArea);
        double k = vm.Previa.Zoom * vm.Previa.Densidade;
        vm.Previa.MarcarArea(50 * k, 290 * k, 450 * k, 350 * k);
        Assert.NotNull(vm.AreaExcel);
        Assert.Equal(1, vm.AreaExcel!.Value.Area.Pagina);
        Assert.Contains("página 1", vm.TextoArea);
        Assert.True(vm.Previa.TemAreaNaTela);

        vm.SoTabelas = true;
        await vm.ExecutarCommand.ExecuteAsync(null);
        Assert.False(vm.ResultadoComFalha, vm.Resultado);
        string xlsx = Em("Downloads", "Medicao.xlsx");
        using var planilha = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(xlsx, false);
        string tudo = planilha.WorkbookPart!.WorksheetParts.First().Worksheet!.InnerText;
        Assert.Contains("EMEF Alfa", tudo);
        Assert.DoesNotContain("abertura", tudo);
    }

    [Fact]
    public async Task Editar_abre_o_pdf_arrastado_no_editor()
    {
        var vm = Novo();
        vm.Ferramenta = FerramentaPdf.Editar;
        Assert.True(vm.EhEditar);
        Assert.False(vm.PodeVerPaginas);
        Assert.True(await vm.AbrirNoEditorAsync(Pdf("Ficha.pdf", 2)));
        Assert.Equal(2, vm.Editor.TotalDePaginas);
        Assert.Empty(vm.Entradas);
    }
}
