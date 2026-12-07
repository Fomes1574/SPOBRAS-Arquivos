using System.IO.Compression;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Spobras.App.ViewModels;
using Spobras.Core.Relatorio;

namespace Spobras.App.Tests;

public class RelatorioVmTests : ComApp
{
    private List<string> CriarFotos(int quantidade) =>
        [.. Enumerable.Range(1, quantidade).Select(n => CriarFoto(Path.Combine("Downloads", "Fotos", $"foto {n}.jpg"), n % 4 == 0 ? 300 : 400, n % 4 == 0 ? 400 : 300))];

    [Fact]
    public async Task Mover_ultima_foto_para_primeira_preserva_os_dados()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(10));
        var fotos = vm.Fotos.ToArray();
        fotos[9].Legenda = "Última";
        fotos[9].Descricao = "Descrição";
        vm.GirarDireitaCommand.Execute(fotos[9]);
        vm.MoverFoto(9, 0);
        Assert.Equal([fotos[9], .. fotos.Take(9)], vm.Fotos);
        Assert.Equal(("Última", "Descrição", 90), (vm.Fotos[0].Legenda, vm.Fotos[0].Descricao, vm.Fotos[0].Rotacao));
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Fluxo_completo_dados_fotos_conferencia_e_geracao_em_excel_e_pdf()
    {
        CriarFotos(8);
        File.WriteAllText(Em("Downloads", "Fotos", "anotacoes.txt"), "não é foto");
        var vm = NovoRelatorio();

        // Etapa 1: dados (todos opcionais)
        Assert.True(vm.EtapaDados);
        vm.Unidade = "EMEF Exemplo";
        vm.Contratada = "Construtora Exemplo";
        vm.DataTexto = "10/11/2026";
        Assert.Equal("Relatório Fotográfico - EMEF Exemplo - 2026-11-10", vm.NomeArquivo);

        // Etapa 2: fotos de uma pasta, em ordem natural; o .txt da pasta nao vira erro
        vm.AvancarCommand.Execute(null);
        Dialogos.Pastas.Enqueue(Em("Downloads", "Fotos"));
        vm.AdicionarPastaCommand.Execute(null);
        Assert.Equal("8 fotos escolhidas", vm.TextoFotos);
        Assert.Equal(["foto 1.jpg", "foto 2.jpg", "foto 3.jpg"], vm.Fotos.Take(3).Select(f => f.Nome));
        Assert.Equal(["Foto 01", "Foto 02"], vm.Fotos.Take(2).Select(f => f.Rotulo));
        Assert.Empty(vm.Problemas);
        Assert.Equal("Sem data de captura no arquivo", vm.Fotos[0].Detalhe);
        vm.Fotos[0].Legenda = "Fachada";
        await vm.Miniaturas; // miniaturas em segundo plano (no app, a previa e redesenhada na tela quando ficam prontas)

        // Etapa 3: conferencia
        vm.AvancarCommand.Execute(null);
        Assert.True(vm.EtapaConferencia);
        Assert.Equal("8 fotos em 2 páginas", vm.Resumo);
        Assert.Equal(["Página 1 de 2", "Página 2 de 2"], vm.Paginas.Select(p => p.Titulo));
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "Fachada"); // so a legenda, sem "Foto 01"
        Assert.DoesNotContain(vm.Paginas[0].Elementos, e => e.Texto?.StartsWith("Foto ") == true);
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "EMEF Exemplo");
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "10 de novembro de 2026");
        Assert.All(vm.Fotos, f => Assert.NotNull(f.Miniatura));

        Assert.Equal(FormatoRelatorio.ExcelEPdf, vm.FormatoDeSaida); // padrao
        Assert.True(vm.GerarCommand.CanExecute(null));
        await vm.GerarCommand.ExecuteAsync(null);

        string xlsx = Em("Downloads", "Relatório Fotográfico - EMEF Exemplo - 2026-11-10.xlsx");
        Assert.True(File.Exists(xlsx));
        Assert.True(File.Exists(Path.ChangeExtension(xlsx, ".pdf")));
        Assert.Empty(Exportador.Chamadas); // o PDF e montado pelo app, sem o Excel
        using (var pdfGerado = PdfReader.Open(Path.ChangeExtension(xlsx, ".pdf"), PdfDocumentOpenMode.Import))
        {
            Assert.Equal(2, pdfGerado.PageCount);
            Assert.Equal(595, (int)pdfGerado.Pages[0].Width.Point); // A4
        }
        Assert.StartsWith("Relatório gerado em Excel e PDF", vm.Resultado);
        using (var zip = ZipFile.OpenRead(xlsx))
        {
            Assert.Equal(8, zip.Entries.Count(e => e.FullName.StartsWith("xl/media/")));
        }

        Assert.Equal("Gerou “Relatório Fotográfico - EMEF Exemplo - 2026-11-10.xlsx” e o PDF", Operacoes.Ultimos()[0].Descricao);

        // Gerar de novo nao sobrescreve: sai com (2).
        await vm.GerarCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Em("Downloads", "Relatório Fotográfico - EMEF Exemplo - 2026-11-10 (2).xlsx")));
    }

    [Fact]
    public void T09_arquivos_invalidos_e_repetidos_sao_avisados_e_nao_somem_em_silencio()
    {
        var fotos = CriarFotos(2);
        string falsa = Criar(Path.Combine("Downloads", "quebrada.jpg"), "não é imagem");
        string heic = Criar(Path.Combine("Downloads", "celular.heic"));
        var vm = NovoRelatorio();

        vm.Adicionar([fotos[0], falsa, heic, fotos[1], fotos[0]]);

        Assert.Equal(2, vm.Fotos.Count);
        Assert.Contains(vm.Problemas, p => p.Texto.StartsWith("quebrada.jpg: O arquivo não é uma imagem válida"));
        Assert.Contains(vm.Problemas, p => p.Texto.Contains("celular.heic") && p.Texto.Contains("HEIC"));
        Assert.Contains(vm.Problemas, p => p.Texto == "1 foto já estava na lista e não foi repetida.");
    }

    [Fact]
    public async Task Ordenar_mover_girar_legenda_em_lote_e_opcoes_de_layout()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(5).AsEnumerable().Reverse());
        await vm.Miniaturas.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("foto 5.jpg", vm.Fotos[0].Nome);

        vm.OrdenarPorNomeCommand.Execute(null);
        Assert.Equal(["foto 1.jpg", "foto 2.jpg", "foto 3.jpg", "foto 4.jpg", "foto 5.jpg"], vm.Fotos.Select(f => f.Nome));

        vm.DescerCommand.Execute(vm.Fotos[0]);
        Assert.Equal(["foto 2.jpg", "foto 1.jpg"], vm.Fotos.Take(2).Select(f => f.Nome));
        Assert.Equal("Foto 02", vm.Fotos[1].Rotulo); // o numero acompanha a ordem

        // Girar troca largura e altura e a previa continua sem distorcer.
        var foto = vm.Fotos[0];
        Assert.Equal((400, 300), (foto.Largura, foto.Altura));
        vm.GirarDireitaCommand.Execute(foto);
        await vm.Miniaturas.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((300, 400, 90), (foto.Largura, foto.Altura, foto.Rotacao));
        vm.GirarEsquerdaCommand.Execute(foto);
        await vm.Miniaturas.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(0, foto.Rotacao);

        vm.Fotos[2].Legenda = "Já tinha";
        vm.LegendaEmLote = "Vista geral";
        vm.AplicarTextoEmLoteCommand.Execute(null); // sem selecao: so as vazias
        Assert.Equal(["Vista geral", "Vista geral", "Já tinha", "Vista geral", "Vista geral"], vm.Fotos.Select(f => f.Legenda));
        vm.Fotos[2].Selecionada = true;
        vm.LegendaEmLote = "Trocada";
        vm.AplicarTextoEmLoteCommand.Execute(null); // com selecao: so as marcadas
        Assert.Equal("Trocada", vm.Fotos[2].Legenda);
        Assert.Equal("Vista geral", vm.Fotos[0].Legenda);

        vm.Etapa = 2; // a previa das paginas so e desenhada na Conferencia (onde ela aparece)
        vm.FotosPorPagina = 2;
        Assert.Equal("5 fotos em 3 páginas", vm.Resumo);
        vm.Assinaturas = true;
        vm.AssinaturaFiscal = "Fulano";
        Assert.Contains(vm.Paginas[^1].Elementos, e => e.Texto == "Fiscalização SPOBRAS");
        vm.Modo = ModoLegenda.DescricaoServico;
        vm.Fotos[0].Descricao = "Serviço executado conforme projeto.";
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "Serviço executado conforme projeto.");

        vm.RemoverCommand.Execute(vm.Fotos[0]);
        Assert.Equal("4 fotos escolhidas", vm.TextoFotos);
    }

    [Fact]
    public async Task Data_invalida_impede_gerar_e_explica()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(1));
        await vm.Miniaturas.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(vm.GerarCommand.CanExecute(null));

        vm.DataTexto = "31/02/2026";

        Assert.False(vm.GerarCommand.CanExecute(null));
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("A data não existe"));
        vm.DataTexto = "1/3/2026";
        Assert.True(vm.GerarCommand.CanExecute(null));
        Assert.Empty(vm.Paginas); // fora da Conferencia a previa nao e desenhada a cada letra
        vm.Etapa = 2;
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "1 de março de 2026");
    }

    [Fact]
    public async Task T11_rascunho_volta_depois_de_fechar_e_foto_que_sumiu_e_indicada_e_localizavel()
    {
        var fotos = CriarFotos(3);
        var vm = NovoRelatorio();
        vm.Unidade = "CEI Exemplo";
        vm.Adicionar(fotos);
        await vm.Miniaturas;
        vm.Fotos[1].Legenda = "Cobertura";
        vm.Fotos[1].Descricao = "Troca de telhas";
        vm.SubirCommand.Execute(vm.Fotos[2]);
        vm.FotosPorPagina = 4;
        vm.Modo = ModoLegenda.DescricaoServico;
        vm.GirarDireitaCommand.Execute(vm.Fotos[0]);
        await vm.Miniaturas;

        // "Fecha o app" e a foto 2 muda de pasta.
        string novoLugar = Em("Downloads", "Movidas", "foto 2.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(novoLugar)!);
        File.Move(fotos[1], novoLugar);
        var reaberto = NovoRelatorio();
        await reaberto.Miniaturas;
        reaberto.AoEntrar();

        Assert.Equal("CEI Exemplo", reaberto.Unidade);
        Assert.Equal(["foto 1.jpg", "foto 3.jpg", "foto 2.jpg"], reaberto.Fotos.Select(f => f.Nome)); // ordem restaurada
        Assert.Equal(("Cobertura", "Troca de telhas"), (reaberto.Fotos[2].Legenda, reaberto.Fotos[2].Descricao));
        Assert.Equal(90, reaberto.Fotos[0].Rotacao);
        Assert.Equal((4, ModoLegenda.DescricaoServico), (reaberto.FotosPorPagina, reaberto.Modo));

        var sumida = reaberto.Fotos[2];
        Assert.True(sumida.Faltando);
        Assert.Contains("Use Localizar", sumida.Detalhe);
        Assert.False(reaberto.GerarCommand.CanExecute(null)); // nao gera relatorio incompleto em silencio
        Assert.Contains(reaberto.Avisos, a => a.Impede && a.Texto.Contains("1 foto não foi encontrada"));

        Dialogos.Arquivos.Enqueue([novoLugar]);
        reaberto.LocalizarCommand.Execute(sumida);
        await reaberto.Miniaturas;

        Assert.False(sumida.Faltando);
        Assert.Equal(novoLugar, sumida.Caminho);
        Assert.Equal("Cobertura", sumida.Legenda);
        Assert.True(reaberto.GerarCommand.CanExecute(null));
        await reaberto.GerarCommand.ExecuteAsync(null);
        Assert.False(reaberto.ResultadoComFalha);
    }

    [Fact]
    public async Task Novo_relatorio_limpa_o_contexto_e_o_rascunho()
    {
        var vm = NovoRelatorio();
        vm.Unidade = "EMEF Exemplo";
        vm.Adicionar(CriarFotos(2));
        await vm.Miniaturas.WaitAsync(TimeSpan.FromSeconds(30));
        vm.Etapa = 2;

        Dialogos.Confirmacoes.Enqueue(false);
        vm.NovoRelatorioCommand.Execute(null);
        Assert.Equal(2, vm.Fotos.Count); // cancelou: nada muda

        Dialogos.Confirmacoes.Enqueue(true);
        vm.NovoRelatorioCommand.Execute(null);

        Assert.Empty(vm.Fotos);
        Assert.Equal("", vm.Unidade);
        Assert.True(vm.EtapaDados);
        Assert.Equal("Relatório Fotográfico", vm.NomeArquivo);
        Assert.Empty(NovoRelatorio().Fotos);
        Assert.True(File.Exists(Em("Downloads", "Fotos", "foto 1.jpg"))); // as fotos nao sao apagadas
    }

    [Fact]
    public async Task So_pdf_e_so_excel_sem_precisar_do_excel_e_a_escolha_fica_lembrada()
    {
        Exportador.Disponivel = false; // o PDF nao depende do Excel
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(1));
        await vm.Miniaturas;
        Assert.DoesNotContain(vm.Avisos, a => a.Texto.Contains("Excel"));

        vm.FormatoDeSaida = FormatoRelatorio.SoPdf;
        await vm.GerarCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Em("Downloads", "Relatório Fotográfico.pdf")));
        Assert.False(File.Exists(Em("Downloads", "Relatório Fotográfico.xlsx")));
        Assert.Equal("Relatório gerado em PDF: Relatório Fotográfico.pdf (1 página, 1 foto).", vm.Resultado);

        vm.FormatoDeSaida = FormatoRelatorio.SoExcel;
        await vm.GerarCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Em("Downloads", "Relatório Fotográfico.xlsx")));
        Assert.Equal("Relatório gerado em Excel: Relatório Fotográfico.xlsx (1 página, 1 foto).", vm.Resultado);

        // Excel e PDF: os dois com o mesmo numero, mesmo que so um deles ja exista
        vm.FormatoDeSaida = FormatoRelatorio.ExcelEPdf;
        await vm.GerarCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Em("Downloads", "Relatório Fotográfico (2).xlsx")));
        Assert.True(File.Exists(Em("Downloads", "Relatório Fotográfico (2).pdf")));
        Assert.Empty(Exportador.Chamadas);

        vm.FormatoDeSaida = FormatoRelatorio.SoPdf;
        Assert.Equal(FormatoRelatorio.SoPdf, NovoRelatorio().FormatoDeSaida); // lembrado para o proximo
    }

    [Fact]
    public async Task Tirar_uma_ou_as_marcadas_com_desfazer_cada_uma_volta_ao_seu_lugar()
    {
        var vm = NovoRelatorio();
        vm.TempoDoDesfazer = TimeSpan.FromMinutes(5);
        vm.Adicionar(CriarFotos(6));
        await vm.Miniaturas;
        var antes = vm.Fotos.ToList();
        antes[1].Legenda = "segunda";

        // o X de uma foto: tira na hora, sem perguntar, com Desfazer
        vm.RemoverCommand.Execute(antes[1]);
        Assert.Equal(5, vm.Fotos.Count);
        Assert.Equal("Foto tirada do relatório", vm.TextoDesfazer);
        Assert.True(vm.TemDesfazer);
        vm.DesfazerCommand.Execute(null);
        Assert.Equal(antes, vm.Fotos);
        Assert.Equal("segunda", vm.Fotos[1].Legenda);
        Assert.False(vm.TemDesfazer);

        // as marcadas: pergunta antes; "Manter" nao tira nada
        antes[0].Selecionada = antes[3].Selecionada = antes[5].Selecionada = true;
        Assert.Equal("3 fotos marcadas", vm.TextoMarcadas);
        Assert.Equal("Tirar as 3 marcadas do relatório", vm.TextoTirarMarcadas);
        Dialogos.Confirmacoes.Enqueue(false);
        vm.TirarMarcadasCommand.Execute(null);
        Assert.Equal(6, vm.Fotos.Count);
        Dialogos.Confirmacoes.Enqueue(true);
        vm.TirarMarcadasCommand.Execute(null);
        Assert.Equal([antes[1], antes[2], antes[4]], vm.Fotos);
        Assert.Equal("3 fotos tiradas do relatório", vm.TextoDesfazer);
        Assert.False(vm.TemMarcadas);
        vm.DesfazerCommand.Execute(null);
        Assert.Equal(antes, vm.Fotos);

        // Novo relatorio com o Desfazer aberto: a foto do relatorio anterior nao volta para o novo
        vm.RemoverCommand.Execute(antes[4]);
        Dialogos.Confirmacoes.Enqueue(true);
        vm.NovoRelatorioCommand.Execute(null);
        Assert.False(vm.TemDesfazer);
        vm.DesfazerCommand.Execute(null);
        Assert.Empty(vm.Fotos);
        vm.Adicionar([.. antes.Select(f => f.Caminho)]);

        // o tempo acaba: o Desfazer some e as fotos ficam fora (os arquivos continuam no disco)
        vm.TempoDoDesfazer = TimeSpan.FromMilliseconds(50);
        vm.RemoverCommand.Execute(vm.Fotos[2]);
        await Task.Delay(400);
        Assert.False(vm.TemDesfazer);
        Assert.Equal(5, vm.Fotos.Count);
        Assert.True(File.Exists(antes[2].Caminho));
    }

    [Fact]
    public async Task Mover_marcadas_para_o_fim_ou_inicio_e_deitadas_primeiro_com_desfazer()
    {
        var vm = NovoRelatorio();
        vm.TempoDoDesfazer = TimeSpan.FromMinutes(5);
        vm.Adicionar(CriarFotos(8)); // fotos 4 e 8 em pe
        await vm.Miniaturas;
        var f = vm.Fotos.ToList();
        f[0].Legenda = "primeira";

        // marcadas vao juntas para o fim, na ordem em que estavam; as outras nao mudam de ordem
        f[1].Selecionada = f[4].Selecionada = true;
        vm.MoverMarcadasParaOFimCommand.Execute(null);
        Assert.Equal([f[0], f[2], f[3], f[5], f[6], f[7], f[1], f[4]], vm.Fotos);
        Assert.Equal("2 fotos foram para o fim", vm.TextoDesfazer);
        Assert.Equal("Foto 07", vm.Fotos[6].Rotulo); // o numero acompanha a ordem
        Assert.True(f[1].Selecionada); // continuam marcadas
        vm.MoverMarcadasParaOFimCommand.Execute(null); // ja estao no fim: nada muda
        Assert.Equal("As 2 fotos marcadas já estão no fim.", vm.Resultado);
        vm.DesfazerCommand.Execute(null);
        Assert.Equal(f, vm.Fotos);
        Assert.Equal("primeira", vm.Fotos[0].Legenda);

        vm.MoverMarcadasParaOInicioCommand.Execute(null);
        Assert.Equal([f[1], f[4], f[0], f[2], f[3], f[5], f[6], f[7]], vm.Fotos);
        Assert.Equal("2 fotos foram para o início", vm.TextoDesfazer);
        vm.DesfazerCommand.Execute(null);
        vm.DesmarcarTodasCommand.Execute(null);

        // deitadas primeiro, em pe no fim (pelo formato depois do giro); de novo nao muda nada
        vm.GirarDireitaCommand.Execute(f[0]); // a primeira fica em pe
        await vm.Miniaturas;
        vm.OrdenarDeitadasPrimeiroCommand.Execute(null);
        Assert.Equal([f[1], f[2], f[4], f[5], f[6], f[0], f[3], f[7]], vm.Fotos);
        Assert.Equal("Deitadas primeiro, 3 fotos em pé no fim", vm.TextoDesfazer);
        vm.OrdenarDeitadasPrimeiroCommand.Execute(null);
        Assert.Equal("As fotos já estão com as deitadas primeiro e as em pé no fim.", vm.Resultado);

        // Desfazer com foto nova no meio do caminho: a ordem de antes volta e a nova fica no fim
        vm.Adicionar([CriarFoto(Path.Combine("Downloads", "Fotos", "nova.jpg"), 400, 300)]);
        var nova = vm.Fotos[^1];
        vm.DesfazerCommand.Execute(null);
        Assert.Equal([.. f, nova], vm.Fotos);

        // tirar depois de mover: o Desfazer devolve a foto tirada, nao a ordem antiga
        vm.Fotos[2].Selecionada = true;
        vm.MoverMarcadasParaOFimCommand.Execute(null);
        vm.RemoverCommand.Execute(vm.Fotos[0]);
        Assert.Equal("Foto tirada do relatório", vm.TextoDesfazer);
        vm.DesfazerCommand.Execute(null);
        Assert.Equal(9, vm.Fotos.Count);
        Assert.Equal(f[2], vm.Fotos[^1]);
    }

    [Fact]
    public async Task Mesmo_texto_em_varias_e_modo_com_descricao_sem_perder_o_que_foi_escrito()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(4));
        await vm.Miniaturas;
        vm.Fotos[1].Legenda = "Já tinha";

        // sem marcadas: so as fotos com o campo em branco; o botao diz quantas antes
        vm.LegendaEmLote = "Vista geral";
        Assert.Equal("Aplicar às 3 fotos sem legenda", vm.TextoBotaoLote);
        vm.AplicarTextoEmLoteCommand.Execute(null);
        Assert.Equal(["Vista geral", "Já tinha", "Vista geral", "Vista geral"], vm.Fotos.Select(f => f.Legenda));

        // modo com descricao: a barra aplica legenda e descricao; campo vazio nao apaga
        vm.Modo = ModoLegenda.DescricaoServico;
        Assert.Equal([1, 2, 4], vm.OpcoesDeCapacidade.Where(o => o.Habilitada).Select(o => o.Numero));
        Assert.Equal(4, vm.OpcoesDeCapacidade.Single(o => o.Marcada).Numero); // 6 vira 4
        vm.Fotos[0].Selecionada = vm.Fotos[2].Selecionada = true;
        vm.LegendaEmLote = "";
        vm.DescricaoEmLote = "Pintura das paredes com tinta acrílica.";
        Assert.Equal("Aplicar às 2 marcadas", vm.TextoBotaoLote);
        vm.AplicarTextoEmLoteCommand.Execute(null);
        Assert.Equal(["Pintura das paredes com tinta acrílica.", "", "Pintura das paredes com tinta acrílica.", ""], vm.Fotos.Select(f => f.Descricao));
        Assert.Equal("Vista geral", vm.Fotos[0].Legenda);
        Assert.Contains(vm.Avisos, a => a.Texto == "2 fotos estão sem descrição do serviço: 02 e 04.");

        // volta para so legenda: as descricoes ficam guardadas e o app avisa
        vm.Modo = ModoLegenda.LegendaCurta;
        Assert.Equal(2, vm.DescricoesGuardadas);
        Assert.StartsWith("2 fotos têm descrição guardada.", vm.AvisoDescricoesGuardadas);
        Assert.Equal(6, vm.OpcoesDeCapacidade.Single(o => o.Marcada).Numero); // as 6 de antes voltam
        vm.EscolherCapacidadeCommand.Execute(vm.OpcoesDeCapacidade.Single(o => o.Numero == 8));
        Assert.Equal(8, vm.FotosPorPagina);
        vm.Modo = ModoLegenda.DescricaoServico;
        vm.EscolherCapacidadeCommand.Execute(vm.OpcoesDeCapacidade.Single(o => o.Numero == 6)); // apagada: nada muda
        Assert.Equal(8, vm.FotosPorPagina);
        Assert.Equal("Pintura das paredes com tinta acrílica.", vm.Fotos[0].Descricao);
        Assert.Equal(100, FotoVm.MaximoDaLegenda);
        vm.Fotos[3].Legenda = new string('x', 95);
        Assert.True(vm.Fotos[3].LegendaPertoDoLimite);
        Assert.Equal("95 de 100", vm.Fotos[3].ContadorLegenda);
    }

    [Fact]
    public async Task Logo_cadastrado_entra_na_previa_e_pode_ser_tirado()
    {
        string imagem = CriarFoto("logo-do-usuario.jpg", 195, 138);
        var config = new ConfiguracoesVm(Preferencias, Novidades, Dialogos, Disco, Relogio, "0.1.0", Em("dados"), Modelos);
        Assert.False(config.TemLogo);

        Dialogos.Arquivos.Enqueue([imagem]);
        config.EscolherLogoCommand.Execute(null);

        Assert.True(config.TemLogo);
        Assert.StartsWith(Em("dados", "modelos"), config.Logo); // copia interna, fora de Downloads
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(1));
        await vm.Miniaturas;
        vm.Etapa = 2;
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Imagem == config.Logo);

        Dialogos.Confirmacoes.Enqueue(true);
        config.RemoverLogoCommand.Execute(null);
        Assert.False(config.TemLogo);
        Assert.True(File.Exists(imagem)); // o arquivo do usuario fica

        Dialogos.Arquivos.Enqueue([Criar("nao-e-imagem.png", "x")]);
        config.EscolherLogoCommand.Execute(null);
        Assert.Contains("não é uma imagem válida", Dialogos.AvisosMostrados[^1]);
    }
}

public class PdfVmTests : ComApp
{
    private string CriarPdf(string nome, int paginas)
    {
        string caminho = Em("Downloads", nome);
        using var doc = new PdfDocument();
        for (int i = 0; i < paginas; i++)
        {
            doc.AddPage();
        }

        doc.Save(caminho);
        return caminho;
    }

    private static int Paginas(string pdf)
    {
        using var doc = PdfReader.Open(pdf, PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    [Fact]
    public async Task Logo_e_numeracao_mostra_as_paginas_atingidas_e_cria_copia()
    {
        string pdf = CriarPdf("relatorio.pdf", 3);
        var vm = NovoPdf();
        vm.Ferramenta = FerramentaPdf.LogoENumeracao;
        Assert.False(vm.TemLogo); // sem logo cadastrado
        vm.Adicionar([pdf]);
        Assert.Contains(vm.Avisos, a => a.Texto == "relatorio.pdf: páginas 1 a 3 (3) recebem a marca; a cópia sai com outro nome.");

        vm.APartirDa = "x";
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("A partir da página"));
        vm.APartirDa = "5";
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto == "relatorio.pdf: não tem a página 5.");
        vm.APartirDa = "2";
        vm.Numerar = false;
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.StartsWith("Escolha numerar"));
        Assert.False(vm.ExecutarCommand.CanExecute(null));
        vm.Numerar = true;

        await vm.ExecutarCommand.ExecuteAsync(null);

        Assert.False(vm.ResultadoComFalha, vm.Resultado);
        Assert.Equal("Pronto! relatorio.pdf: 2 páginas marcadas.", vm.Resultado);
        Assert.True(File.Exists(Em("Downloads", "relatorio (numerado).pdf")));
        Assert.Equal(3, Paginas(Em("Downloads", "relatorio (numerado).pdf")));
    }

    [Fact]
    public async Task Pdf_para_excel_gera_uma_planilha_por_pdf_e_explica_o_digitalizado()
    {
        string comTexto = Em("Downloads", "numerado.pdf");
        Spobras.Documentos.Pdf.FontesPdf.Garantir();
        using (var doc = new PdfDocument())
        {
            var fonte = new PdfSharp.Drawing.XFont(Spobras.Documentos.Pdf.FontesPdf.Familia, 10);
            using var g = PdfSharp.Drawing.XGraphics.FromPdfPage(doc.AddPage());
            g.DrawString("Unidade", fonte, PdfSharp.Drawing.XBrushes.Black, 40, 60);
            g.DrawString("Valor", fonte, PdfSharp.Drawing.XBrushes.Black, 240, 60);
            g.DrawString("EMEF Alfa", fonte, PdfSharp.Drawing.XBrushes.Black, 40, 80);
            g.DrawString("1.000,00", fonte, PdfSharp.Drawing.XBrushes.Black, 240, 80);
            doc.Save(comTexto);
        }
        string digitalizado = CriarPdf("digitalizado.pdf", 1);
        var vm = NovoPdf();
        vm.Ferramenta = FerramentaPdf.ParaExcel;
        vm.Adicionar([comTexto, digitalizado]);
        Assert.Equal("Gerar 2 planilhas", vm.TextoBotao);

        await vm.ExecutarCommand.ExecuteAsync(null);

        Assert.True(vm.ResultadoComFalha);
        Assert.Contains("numerado.pdf virou “numerado.xlsx” (2 linhas, 2 colunas)", vm.Resultado);
        Assert.Contains("digitalizado.pdf: \"digitalizado.pdf\" não tem texto", vm.Resultado);
        Assert.True(File.Exists(Em("Downloads", "numerado.xlsx")));
        Assert.False(File.Exists(Em("Downloads", "digitalizado.xlsx")));
        Assert.Equal("Gerou “numerado.xlsx”", Operacoes.Ultimos()[0].Descricao);
    }

    /// <summary>OCR falso: devolve o formulario de <see cref="Spobras.Testes.PdfEmbaralhado"/> em pixels da imagem recebida.</summary>
    private sealed class OcrDoFormulario : Spobras.Documentos.Pdf.IOcr
    {
        public bool Disponivel => true;
        public string Idioma => "Português (Brasil)";

        public IReadOnlyList<Spobras.Documentos.Pdf.PalavraPosicionada> LerImagem(string imagem)
        {
            using var bmp = SkiaSharp.SKBitmap.Decode(imagem);
            double f = bmp.Width / 595.0;
            return [.. Spobras.Testes.PdfEmbaralhado.Formulario.SelectMany(l =>
            {
                double x = l.X;
                return l.Texto.Split(' ').Select(palavra =>
                {
                    double w = palavra.Length * l.Tamanho * 0.55;
                    var p = new Spobras.Documentos.Pdf.PalavraPosicionada(palavra, x * f, (x + w) * f, (l.Y - l.Tamanho) * f, l.Tamanho * f);
                    x += w + l.Tamanho * 0.3;
                    return p;
                }).ToList();
            })];
        }
    }

    [Fact]
    public async Task Pdf_para_excel_com_texto_embaralhado_le_pelo_ocr_ou_explica_sem_ele()
    {
        string pdf = Spobras.Testes.PdfEmbaralhado.Gravar(Em("Downloads", "nota.pdf"));

        var semOcr = NovoPdf();
        semOcr.Ferramenta = FerramentaPdf.ParaExcel;
        semOcr.Adicionar([pdf]);
        await semOcr.ExecutarCommand.ExecuteAsync(null);
        Assert.True(semOcr.ResultadoComFalha);
        Assert.Contains("não é legível", semOcr.Resultado);
        Assert.False(File.Exists(Em("Downloads", "nota.xlsx")));

        var comOcr = new PdfVm(Dialogos, Operacoes, Preferencias, ocr: new OcrDoFormulario());
        comOcr.Ferramenta = FerramentaPdf.ParaExcel;
        comOcr.Adicionar([pdf]);
        await comOcr.ExecutarCommand.ExecuteAsync(null);
        Assert.False(comOcr.ResultadoComFalha, comOcr.Resultado);
        Assert.Contains("1 página lida pelo OCR, confira com atenção (o PDF tem texto ilegível", comOcr.Resultado);
        Assert.True(File.Exists(Em("Downloads", "nota.xlsx")));
    }

    [Fact]
    public async Task Juntar_pede_dois_pdfs_respeita_a_ordem_e_registra()
    {
        string a = CriarPdf("a.pdf", 2), b = CriarPdf("b.pdf", 3);
        var vm = NovoPdf();
        Assert.True(vm.EhJuntar);
        Assert.Equal("Adicionar PDFs", vm.TextoAdicionar);

        vm.Adicionar([a]);
        Assert.Contains(vm.Avisos, x => x.Impede && x.Texto.Contains("pelo menos dois"));
        Assert.False(vm.ExecutarCommand.CanExecute(null));
        Assert.StartsWith("2 páginas · ", vm.Entradas[0].Detalhe);

        vm.Adicionar([b, Criar(Path.Combine("Downloads", "nota.txt"))]);
        Assert.Contains(vm.Avisos, x => x.Texto == "nota.txt: não é um PDF.");
        Assert.Equal("Juntar 2 PDFs", vm.TextoBotao);
        Assert.Equal("a (junto)", vm.NomeSaida);
        vm.SubirCommand.Execute(vm.Entradas[1]);
        Assert.Equal(["b.pdf", "a.pdf"], vm.Entradas.Select(e => e.Nome));

        await vm.ExecutarCommand.ExecuteAsync(null);

        Assert.Equal(5, Paginas(Em("Downloads", "a (junto).pdf")));
        Assert.Equal("Pronto! 1 arquivo criado: a (junto).pdf.", vm.Resultado);
        Assert.False(vm.TemEntradas);
        Assert.Equal("Gerou “a (junto).pdf”", Operacoes.Ultimos()[0].Descricao);
    }

    [Fact]
    public async Task Separar_por_pagina_e_por_intervalos_com_validacao()
    {
        string pdf = CriarPdf("Anexo.pdf", 6);
        var vm = NovoPdf();
        vm.Ferramenta = FerramentaPdf.Separar;
        vm.Adicionar([pdf, CriarPdf("outro.pdf", 1)]);
        Assert.Equal("outro.pdf", Assert.Single(vm.Entradas).Nome); // um PDF de cada vez
        vm.Adicionar([pdf]);

        vm.SepararCadaPagina = false;
        vm.Intervalos = "1-2, 9";
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("o PDF tem 6 página(s)"));
        Assert.False(vm.ExecutarCommand.CanExecute(null));

        vm.Intervalos = "1-2, 5-";
        Assert.Contains(vm.Avisos, a => a.Texto == "Vão sair 2 arquivos: p 1-2, p 5-6.");
        Dialogos.Pastas.Enqueue(Em("Separados"));
        vm.EscolherDestinoCommand.Execute(null);
        await vm.ExecutarCommand.ExecuteAsync(null);

        Assert.Equal(["Anexo - p 1-2.pdf", "Anexo - p 5-6.pdf"], Nomes("Separados"));
        Assert.Equal("Pronto! 2 arquivos criados.", vm.Resultado);

        vm.Adicionar([pdf]);
        vm.SepararCadaPagina = true;
        await vm.ExecutarCommand.ExecuteAsync(null);
        Assert.Equal(8, Nomes("Separados").Length);
    }

    [Fact]
    public async Task Fotos_em_pdf_e_reduzir_com_pdf_ja_otimizado()
    {
        var vm = NovoPdf();
        vm.Ferramenta = FerramentaPdf.FotosEmPdf;
        vm.Adicionar([CriarFoto(Path.Combine("Downloads", "f1.jpg")), CriarFoto(Path.Combine("Downloads", "f2.jpg"), 300, 400), Criar(Path.Combine("Downloads", "x.heic"))]);
        Assert.Equal(2, vm.Entradas.Count);
        Assert.Contains(vm.Avisos, a => a.Texto.Contains("x.heic"));
        Assert.Equal("Criar PDF com 2 fotos", vm.TextoBotao);
        vm.NomeSaida = "Fotos da vistoria";

        await vm.ExecutarCommand.ExecuteAsync(null);
        Assert.Equal(2, Paginas(Em("Downloads", "Fotos da vistoria.pdf")));

        // Reduzir: PDF so com paginas em branco nao diminui; o app avisa e nao cria copia.
        vm.Ferramenta = FerramentaPdf.Reduzir;
        Assert.False(vm.TemEntradas); // trocar de ferramenta nao leva a lista junto
        vm.Adicionar([CriarPdf("leve.pdf", 2)]);
        await vm.ExecutarCommand.ExecuteAsync(null);

        Assert.Contains("leve.pdf: já está otimizado", vm.Resultado);
        Assert.False(File.Exists(Em("Downloads", "leve (reduzido).pdf")));
        Assert.False(vm.ResultadoComFalha);
    }

    [Fact]
    public void Pdf_protegido_e_recusado_com_mensagem()
    {
        string protegido = Em("Downloads", "protegido.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.SecuritySettings.UserPassword = "segredo";
            doc.Save(protegido);
        }

        var vm = NovoPdf();
        vm.Adicionar([protegido]);

        Assert.False(vm.TemEntradas);
        Assert.Contains(vm.Avisos, a => a.Texto.Contains("protegido por senha"));
    }
}
