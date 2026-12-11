using Spobras.App.ViewModels;
using Spobras.Core.Relatorio;

namespace Spobras.App.Tests;

/// <summary>Tela do relatorio no PC: modelo com ficha, texto unico, foto de abertura, itens, ordenacoes e rascunho.</summary>
public class RelatorioFichaVmTests : ComApp
{
    private List<string> CriarFotos(int quantidade) =>
        [.. Enumerable.Range(1, quantidade).Select(n => CriarFoto(Path.Combine("Downloads", "Vistoria", $"foto {n}.jpg"), n % 3 == 0 ? 300 : 400, n % 3 == 0 ? 400 : 300))];

    [Fact]
    public async Task Trocar_de_modelo_preserva_tudo_e_leva_o_texto_junto()
    {
        var vm = NovoRelatorio();
        vm.Unidade = "EMEF Alfa";
        vm.Descricao = "Visita de rotina.";
        Assert.Equal("<p>Visita de rotina.</p>", vm.Observacoes);
        vm.Adicionar(CriarFotos(3));
        vm.Fotos[0].Legenda = "Fachada";

        vm.EscolherModeloCommand.Execute("ficha");
        Assert.True(vm.ComFicha);
        Assert.Equal("Ficha", vm.TituloDaEtapaDados);
        Assert.Equal("Observações da vistoria", vm.TituloDoTexto);
        Assert.Contains("Nada foi perdido", vm.Resultado);
        vm.Observacoes = "<p>Visita de <b>rotina</b>.</p><ul><li>Cobertura montada.</li></ul>";
        vm.IrParaCommand.Execute("2");
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "Relatório de Vistoria");
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "rotina" && e.Negrito);

        vm.EscolherModeloCommand.Execute("simples");
        Assert.False(vm.ComFicha);
        Assert.Equal("Visita de rotina. • Cobertura montada.", vm.Descricao); // o mesmo texto, sem formatacao
        Assert.Equal("Fachada", vm.Fotos[0].Legenda);
        Assert.Equal("EMEF Alfa", vm.Unidade);
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "UNIDADE EDUCACIONAL");
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Texto_acima_do_limite_impede_no_fotografico_450_e_no_simplificado_700_e_a_ficha_nao_tem()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(1));
        vm.Observacoes = "<p>" + string.Concat(Enumerable.Repeat("Serviço conferido com a fiscalização. ", 12)) + "</p>";
        Assert.True(vm.TextoPassouDoLimite);
        Assert.False(vm.GerarCommand.CanExecute(null));
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("450"));
        vm.EscolherModeloCommand.Execute("simplificado");
        Assert.False(vm.TextoPassouDoLimite);
        Assert.Contains("de 700", vm.ContadorDoTexto);
        Assert.True(vm.GerarCommand.CanExecute(null));
        vm.Observacoes = "<p>" + string.Concat(Enumerable.Repeat("Serviço conferido com a fiscalização. ", 20)) + "</p>";
        Assert.True(vm.TextoPassouDoLimite);
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("700"));
        vm.EscolherModeloCommand.Execute("ficha");
        Assert.False(vm.TextoPassouDoLimite);
        Assert.True(vm.GerarCommand.CanExecute(null));
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Simplificado_com_periodo_vai_para_o_rascunho_nome_e_avisos()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(9));
        vm.EscolherModeloCommand.Execute("simplificado");
        Assert.True(vm.Simplificado);
        Assert.False(vm.MostrarModo);
        Assert.Equal([6, 4, 2, 0], vm.OpcoesNaPrimeira.Select(o => o.Numero));
        Assert.Equal("Nenhuma", vm.OpcoesNaPrimeira[^1].Texto);
        Assert.Equal([6, 8], vm.OpcoesDeCapacidade.Select(o => o.Numero));
        vm.Modo = ModoLegenda.DescricaoServico;
        Assert.False(vm.ModoDescricao); // no Simplificado vale so a legenda
        vm.PeriodoLigado = true;
        vm.InicioTexto = "07/12/2026";
        vm.DataTexto = "11/12/2026";
        Assert.StartsWith("Relatório Simplificado", vm.NomeArquivo);
        Assert.EndsWith("2026-12-11", vm.NomeArquivo); // o nome usa a data final do periodo
        vm.EscolherNaPrimeiraCommand.Execute(vm.OpcoesNaPrimeira.Single(o => o.Numero == 2));
        Assert.Equal(2, vm.FotosNaPrimeira);
        Assert.Equal("9 fotos em 3 páginas", vm.Resumo); // 2 na primeira e 6 + 1 nas outras
        vm.InicioTexto = "12/12/2026";
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("início do período"));
        vm.InicioTexto = "31/02/2026";
        Assert.Contains(vm.Avisos, a => a.Impede && a.Texto.Contains("De"));
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Item_novo_cancelado_nao_entra_e_salvo_entra_com_vinculos()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(5));
        vm.NovoItemCommand.Execute(null);
        Assert.True(vm.EditandoItem);
        vm.ItemEmEdicao!.Nome = "Rascunho";
        vm.CancelarItemCommand.Execute(null);
        Assert.Empty(vm.Itens);
        Assert.False(vm.EditandoItem);

        vm.NovoItemCommand.Execute(null);
        vm.SalvarItemCommand.Execute(null); // sem nome: nao salva
        Assert.Empty(vm.Itens);
        Assert.True(vm.ResultadoComFalha);
        vm.ItemEmEdicao!.Nome = "Instalação de equipamentos";
        vm.ItemEmEdicao.Local = "Sala multiuso";
        vm.SalvarItemCommand.Execute(null);
        var item = Assert.Single(vm.Itens);
        Assert.Equal(item.Id, vm.Filtro);

        vm.Fotos[1].Selecionada = true;
        vm.Fotos[3].Selecionada = true;
        vm.VincularMarcadasCommand.Execute(item);
        Assert.Equal(2, item.Quantas);
        Assert.Equal([false, true, false, true, false], vm.Fotos.Select(f => f.Visivel)); // filtro do item
        Assert.All(vm.Fotos, f => Assert.False(f.Selecionada));
        Assert.Equal("Instalação de equipamentos", vm.Fotos[1].NomeDoItem);

        // A caixa "Item" da tela manda nulo quando as opcoes mudam: o vinculo nao pode sumir.
        var opcao = vm.OpcoesDeItem[1];
        vm.Fotos[1].ItemId = null!;
        Assert.Equal(item.Id, vm.Fotos[1].ItemId);
        item.Nome = "Instalação de equipamentos novos";
        Assert.Same(opcao, vm.OpcoesDeItem[1]); // mesma opcao, so o nome muda
        Assert.Equal("Instalação de equipamentos novos", opcao.Nome);
        vm.NomeParaNovoItem = "Pintura";
        vm.Fotos[0].Selecionada = true;
        vm.CriarItemComMarcadasCommand.Execute(null);
        Assert.Same(opcao, vm.OpcoesDeItem[1]);
        Assert.Equal(3, vm.OpcoesDeItem.Count);
        Assert.Equal(item.Id, vm.Fotos[1].ItemId);
        item.Nome = "Instalação de equipamentos";
        vm.Fotos[0].Selecionada = true;
        vm.TirarMarcadasDoItemCommand.Execute(null);
        vm.ApagarItemCommand.Execute(vm.Itens[1]);
        Assert.Equal(2, vm.OpcoesDeItem.Count);
        vm.FiltrarCommand.Execute(item.Id);
        vm.FiltrarCommand.Execute(RelatorioVm.ChaveSemItem);
        Assert.Equal([true, false, true, false, true], vm.Fotos.Select(f => f.Visivel));
        vm.SelecionarTodasCommand.Execute(null); // com filtro, so as que aparecem
        Assert.Equal([true, false, true, false, true], vm.Fotos.Select(f => f.Selecionada));
        vm.DesmarcarTodasCommand.Execute(null);
        Assert.Equal(["Todas (5)", "Instalação de equipamentos (2)", "Sem item (3)"], vm.Filtros.Select(f => f.Rotulo));

        // A linha do item vai para o papel embaixo da legenda; sem local, so o nome.
        vm.Fotos[1].Legenda = "Suporte do projetor";
        vm.IrParaCommand.Execute("2");
        Assert.Contains(vm.Paginas.SelectMany(p => p.Elementos), e => e.Texto == "Instalação de equipamentos · Sala multiuso");
        vm.ItemNaFoto = false;
        Assert.DoesNotContain(vm.Paginas.SelectMany(p => p.Elementos), e => e.Texto.Contains("Instalação de equipamentos", StringComparison.Ordinal));
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Apagar_item_manda_as_fotos_para_sem_item_e_desfazer_devolve()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(4));
        vm.Fotos[0].Legenda = "Estrutura montada";
        vm.Fotos[0].Selecionada = true;
        vm.Fotos[2].Selecionada = true;
        vm.NomeParaNovoItem = "Cobertura metálica";
        vm.CriarItemComMarcadasCommand.Execute(null);
        var item = Assert.Single(vm.Itens);
        Assert.Equal(2, item.Quantas);

        vm.FiltrarCommand.Execute(item.Id);
        vm.ApagarItemCommand.Execute(item);
        Assert.Empty(vm.Itens);
        Assert.All(vm.Fotos, f => Assert.Equal("", f.ItemId));
        Assert.Equal("Estrutura montada", vm.Fotos[0].Legenda); // a legenda fica
        Assert.Equal(RelatorioVm.ChaveSemItem, vm.Filtro);
        Assert.Contains("apagado", vm.TextoDesfazer);

        vm.DesfazerCommand.Execute(null);
        Assert.Same(item, Assert.Single(vm.Itens));
        Assert.Equal(item.Id, vm.Fotos[0].ItemId);
        Assert.Equal(item.Id, vm.Fotos[2].ItemId);
        Assert.Equal(2, item.Quantas);
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Ordenar_por_grupos_e_em_pe_se_combinam_e_tem_desfazer()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(6)); // 3 e 6 em pe
        string[] legendas = ["Pintura", "Cobertura", "Pintura", "Cobertura", "Fachada", "Fachada"];
        for (int i = 0; i < 6; i++)
        {
            vm.Fotos[i].Legenda = legendas[i];
        }

        var antes = vm.Fotos.ToList();
        vm.OrdenarEmPePrimeiroCommand.Execute(null);
        Assert.Equal(["foto 3.jpg", "foto 6.jpg"], vm.Fotos.Take(2).Select(f => f.Nome));
        Assert.Equal("em pé primeiro", vm.UltimaOrdenacao);

        vm.AbrirOrdemPorGruposCommand.Execute(null);
        Assert.True(vm.OrdenandoPorGrupos);
        Assert.Equal(["Pintura", "Fachada", "Cobertura"], vm.GruposParaOrdenar.Select(g => g.Nome));
        vm.SubirGrupoCommand.Execute(vm.GruposParaOrdenar[2]); // Cobertura sobe
        vm.SubirGrupoCommand.Execute(vm.GruposParaOrdenar[1]);
        vm.AplicarOrdemPorGruposCommand.Execute(null);
        Assert.False(vm.OrdenandoPorGrupos);
        Assert.Equal(["Cobertura", "Cobertura", "Pintura", "Pintura", "Fachada", "Fachada"], vm.Fotos.Select(f => f.Legenda));
        Assert.Equal("foto 3.jpg", vm.Fotos[2].Nome); // dentro de Pintura, a em pe continua na frente
        Assert.Equal("foto 6.jpg", vm.Fotos[4].Nome);

        vm.DesfazerCommand.Execute(null);
        Assert.Equal(["foto 3.jpg", "foto 6.jpg"], vm.Fotos.Take(2).Select(f => f.Nome));
        vm.OrdenarPorNomeCommand.Execute(null);
        Assert.Equal(antes, vm.Fotos);
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Foto_de_abertura_tem_interruptor_legenda_automatica_e_borracha_que_nao_apaga_o_arquivo()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(2));
        vm.EscolherModeloCommand.Execute("ficha");
        string placa = CriarFoto(Path.Combine("Downloads", "placa.jpg"), 400, 300);
        Dialogos.Arquivos.Enqueue([placa]);
        vm.EscolherAberturaCommand.Execute(null);
        Assert.True(vm.IncluirAbertura);
        Assert.Equal("Placa da obra", vm.LegendaAbertura);
        vm.EscolherTipoAberturaCommand.Execute("fachada");
        Assert.Equal("Fachada da escola", vm.LegendaAbertura);
        vm.IrParaCommand.Execute("2");
        Assert.Contains(vm.Paginas[0].Elementos, e => e.Texto == "Fachada da escola");

        vm.TirarAberturaCommand.Execute(null);
        Assert.False(vm.IncluirAbertura);
        Assert.Equal("", vm.LegendaAbertura);
        Assert.Equal(placa, vm.Abertura); // lembrada para ligar de novo
        Assert.True(File.Exists(placa));
        Assert.DoesNotContain(vm.Paginas[0].Elementos, e => e.Texto == "Fachada da escola");
        vm.IncluirAbertura = true;
        Assert.Equal("Fachada da escola", vm.LegendaAbertura); // volta com a legenda do tipo
        await vm.Miniaturas;
    }

    [Fact]
    public async Task Rascunho_guarda_modelo_itens_vinculos_texto_abertura_e_apagados()
    {
        var vm = NovoRelatorio();
        vm.Adicionar(CriarFotos(3));
        vm.EscolherModeloCommand.Execute("ficha");
        vm.Observacoes = "<p>Com <i>itálico</i>.</p>";
        vm.FaixaDeItem = true;
        vm.Fotos[1].Selecionada = true;
        vm.NomeParaNovoItem = "Pintura externa";
        vm.CriarItemComMarcadasCommand.Execute(null);
        vm.Itens[0].Local = "Fachada";
        vm.Itens[0].Inicio = "16/11/2026";
        vm.IncluirTermino = true;
        vm.TerminoPrevisto = "30/01/2027";
        vm.Objeto = "Reforma";
        vm.Objeto = ""; // apagado de proposito
        await vm.Miniaturas;

        var reaberto = NovoRelatorio();
        Assert.True(reaberto.ComFicha);
        Assert.True(reaberto.FaixaDeItem);
        Assert.Equal("<p>Com <i>itálico</i>.</p>", reaberto.Observacoes);
        var item = Assert.Single(reaberto.Itens);
        Assert.Equal(("Pintura externa", "Fachada", "16/11/2026"), (item.Nome, item.Local, item.Inicio));
        Assert.Equal(item.Id, reaberto.Fotos[1].ItemId);
        Assert.Equal(1, item.Quantas);
        Assert.True(reaberto.IncluirTermino);
        Assert.Equal("30/01/2027", reaberto.TerminoPrevisto);
        await reaberto.Miniaturas;
    }
}
