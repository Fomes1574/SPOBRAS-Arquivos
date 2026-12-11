using Spobras.Celular.Servicos;
using Spobras.Core.Base;
using Spobras.Core.Relatorio;
using Spobras.Testes;

namespace Spobras.Celular.Tests;

/// <summary>Rascunho do celular: modelo com ficha, texto unico, itens, camera com item ativo, foto de abertura e ordenacao.</summary>
public sealed class RascunhoFichaTests : IDisposable
{
    private static readonly DateTimeOffset Hoje = new(2026, 11, 21, 10, 0, 0, TimeSpan.FromHours(-3));
    private readonly string _raiz = Directory.CreateTempSubdirectory("spobras-cel-ficha-").FullName;

    public void Dispose()
    {
        for (int tentativa = 0; ; tentativa++)
        {
            try
            {
                Directory.Delete(_raiz, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tentativa < 20)
            {
                Thread.Sleep(100);
            }
        }
    }

    private RascunhoRelatorio Novo() => new(Path.Combine(_raiz, "app"), () => Hoje) { PrepararEmSegundoPlano = false };

    private void Tirar(RascunhoRelatorio r, int n, bool emPe = false) =>
        r.AdicionarFoto(File.ReadAllBytes(AmostraCelular.Foto(Path.Combine(_raiz, "cam"), $"c{n}.jpg", emPe ? 480 : 640, emPe ? 640 : 480, n)));

    [Fact]
    public void Texto_unico_vale_nos_dois_modelos_e_rascunho_antigo_vira_texto()
    {
        var r = Novo();
        r.DefinirTexto("<p>Vistoria com o <b>encarregado</b>.</p><ul><li>Cobertura montada.</li></ul><script>x</script>");
        Assert.Equal("<p>Vistoria com o <b>encarregado</b>.</p><ul><li>Cobertura montada.</li></ul>", r.Dados.Observacoes);
        Assert.Equal("Vistoria com o encarregado. • Cobertura montada.", r.Dados.Descricao);
        Assert.Equal("Vistoria com o encarregado. • Cobertura montada.", r.Cabecalho().Descricao);
        r.TrocarTipo(TipoRelatorio.Ficha);
        Assert.True(r.ComFicha);
        Assert.Equal(r.Dados.Observacoes, r.Cabecalho().Observacoes);

        // Rascunho antigo (so a descricao geral): reaberto, vira o texto unico.
        var velho = Novo();
        velho.Alterar(d => d with { Observacoes = "", Descricao = "Visita de rotina" });
        var reaberto = Novo();
        Assert.Equal("<p>Visita de rotina</p>", reaberto.Dados.Observacoes);
    }

    [Fact]
    public async Task Itens_apagar_e_vincular_tem_desfazer_e_a_camera_usa_o_item_ativo()
    {
        var r = Novo();
        Tirar(r, 1);
        Tirar(r, 2);
        Assert.Null(r.CriarItem("   ")); // sem nome nao cria
        string id = r.CriarItem("Instalação de equipamentos", "Sala multiuso")!;
        r.UsarItemNaCamera(id);
        Tirar(r, 3);
        Tirar(r, 4);
        Assert.Equal(["", "", id, id], r.Dados.Fotos.Select(f => f.Item));
        r.UsarItemNaCamera("");
        Tirar(r, 5);
        Assert.Equal("", r.Dados.Fotos[^1].Item);

        Assert.Equal(1, r.Vincular([0], id));
        Assert.Equal(3, r.QuantasDoItem(id));
        Assert.True(r.DesfazerItens());
        Assert.Equal(2, r.QuantasDoItem(id));

        r.Legendar(2, "Suporte do projetor");
        Assert.Equal(2, r.ApagarItem(id));
        Assert.Empty(r.Dados.Itens);
        Assert.All(r.Dados.Fotos, f => Assert.Equal("", f.Item));
        Assert.Equal("Suporte do projetor", r.Dados.Fotos[2].Legenda); // a legenda fica
        Assert.True(r.DesfazerItens());
        Assert.Equal(id, Assert.Single(r.Dados.Itens).Id);
        Assert.Equal(2, r.QuantasDoItem(id));
        Assert.False(r.DesfazerItens());

        // No papel: o item embaixo da legenda, sem local vazio sobrando.
        var plano = r.Plano();
        Assert.Contains(plano.Paginas.SelectMany(p => p.Fotos), f => f.TextoDoItem == "Instalação de equipamentos · Sala multiuso");
        await r.MiniaturasProntasAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Foto_de_abertura_sai_da_lista_volta_sem_perder_nada_e_nao_e_adotada_ao_reabrir()
    {
        var r = Novo();
        Tirar(r, 1);
        Tirar(r, 2);
        Tirar(r, 3);
        r.TrocarTipo(TipoRelatorio.Ficha);
        string placa = r.Dados.Fotos[0].Arquivo;
        r.UsarComoAbertura(0);
        Assert.Equal(placa, r.Dados.Abertura!.Arquivo);
        Assert.Equal(2, r.Dados.Fotos.Count);
        Assert.True(r.Dados.IncluirAbertura);
        Assert.Equal("Placa da obra", r.Dados.LegendaAbertura);
        r.TrocarTipoAbertura("fachada");
        Assert.Equal("Fachada da escola", r.Dados.LegendaAbertura);
        Assert.NotNull(r.Cabecalho().Abertura);

        var reaberto = Novo(); // a copia da abertura nao volta para a lista nem e apagada
        Assert.Equal(2, reaberto.Dados.Fotos.Count);
        Assert.Equal(placa, reaberto.Dados.Abertura!.Arquivo);
        Assert.True(File.Exists(reaberto.Caminho(reaberto.Dados.Abertura)));

        reaberto.TirarAbertura();
        Assert.False(reaberto.Dados.IncluirAbertura);
        Assert.Equal("", reaberto.Dados.LegendaAbertura);
        Assert.Null(reaberto.Cabecalho().Abertura);
        Assert.True(File.Exists(reaberto.Caminho(reaberto.Dados.Abertura!)));

        reaberto.UsarComoAbertura(1); // outra foto vira abertura: a antiga volta para o fim da lista
        Assert.Equal(placa, reaberto.Dados.Fotos[^1].Arquivo);
        reaberto.DevolverAbertura();
        Assert.Null(reaberto.Dados.Abertura);
        Assert.Equal(3, reaberto.Dados.Fotos.Count);
        await reaberto.MiniaturasProntasAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Ordenar_por_grupos_e_em_pe_se_combinam_e_desfazem()
    {
        var r = Novo();
        Tirar(r, 1);
        Tirar(r, 2, emPe: true);
        Tirar(r, 3);
        Tirar(r, 4, emPe: true);
        string pintura = r.CriarItem("Pintura")!;
        r.Vincular([0, 3], pintura);
        r.Legendar(1, "Fachada");
        r.Legendar(2, "fachada ");
        var nomes = r.Dados.Fotos.Select(f => f.Arquivo).ToList();

        Assert.True(r.EmPePrimeiro());
        Assert.Equal([nomes[1], nomes[3], nomes[0], nomes[2]], r.Dados.Fotos.Select(f => f.Arquivo));
        var grupos = r.Grupos();
        Assert.Equal(["Fachada", "Pintura"], grupos.Select(g => g.Nome)); // mesma legenda, sem diferenca de caixa
        Assert.True(r.PorGrupos([grupos[1].Chave, grupos[0].Chave]));
        Assert.Equal([nomes[3], nomes[0], nomes[1], nomes[2]], r.Dados.Fotos.Select(f => f.Arquivo)); // dentro da Pintura, a em pe na frente
        Assert.True(r.DesfazerOrdem());
        Assert.Equal([nomes[1], nomes[3], nomes[0], nomes[2]], r.Dados.Fotos.Select(f => f.Arquivo));
        await r.MiniaturasProntasAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Campo_apagado_de_proposito_continua_apagado_ao_atualizar_pela_base()
    {
        var r = Novo();
        var obra = new ObraLida { Contrato = "001/EX/2024", Empreendimento = "EMEF Alfa", Lote = "12", ProcessoSei = "0000.2024/0000000-0", Modalidade = "Reforma" };
        r.AplicarObra(obra);
        Assert.Equal("0000.2024/0000000-0", r.Dados.ProcessoSei);
        r.Alterar(d => d with { ProcessoSei = "" }); // borracha
        Assert.Contains("Processo SEI", r.Dados.CamposApagados);
        var mudou = r.AplicarObra(obra with { Lote = "13" }, manterApagados: true);
        Assert.Equal(["Lote"], mudou);
        Assert.Equal("", r.Dados.ProcessoSei);
        Assert.Equal(["Processo SEI"], r.ApagadosMantidos);
        r.AplicarObra(obra); // "Trazer de volta" (ou outra obra escolhida): tudo vem da base
        Assert.Equal("0000.2024/0000000-0", r.Dados.ProcessoSei);
        Assert.Empty(r.Dados.CamposApagados);
        Assert.Equal("Reforma", r.Dados.Modalidade);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Plano_da_ficha_tem_a_ficha_antes_e_gera_pdf()
    {
        var r = Novo();
        for (int i = 1; i <= 5; i++)
        {
            Tirar(r, i, emPe: i % 2 == 0);
        }

        r.TrocarTipo(TipoRelatorio.Ficha);
        r.Alterar(d => d with { Unidade = "EMEF Alfa", Contrato = "001/EX/2024", Modalidade = "Reforma", IncluirModalidade = true, FaixaDeItem = true });
        r.DefinirTexto("<p>Visita com <i>itálico</i>.</p><ol><li>Conferir calhas.</li></ol>");
        string id = r.CriarItem("Cobertura metálica")!;
        r.Vincular([1, 2], id);
        r.UsarComoAbertura(0);
        var plano = r.Plano();
        Assert.True(plano.PodeGerar, string.Join(" ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.True(plano.Paginas[0].DaFicha);
        Assert.Equal(4, plano.TotalDeFotos);
        Assert.Contains(plano.Paginas[0].Ficha!.OfType<DadosDaFicha>().Single().Celulas, c => c.Rotulo == "MODALIDADE");
        Assert.NotNull(plano.Paginas[0].Ficha!.OfType<DadosDaFicha>().Single().Abertura);
        Assert.Contains(plano.Paginas.SelectMany(p => p.FaixasOuVazio), f => f.Nome == "Cobertura metálica");
        string pdf = Path.Combine(_raiz, "ficha.pdf");
        Spobras.Documentos.Relatorio.GeradorRelatorioPdf.Gerar(plano, pdf);
        Assert.True(new FileInfo(pdf).Length > 1000);
        await r.MiniaturasProntasAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Simplificado_com_periodo_fica_no_rascunho_e_planeja_a_primeira_pagina()
    {
        var r = Novo();
        for (int i = 1; i <= 9; i++)
        {
            Tirar(r, i);
        }

        r.TrocarTipo(TipoRelatorio.Simplificado);
        Assert.True(r.Simplificado);
        Assert.Equal(700, r.LimiteDoTexto);
        r.Alterar(d => d with { Unidade = "EMEF Alfa", Periodo = true, Inicio = "07/12/2026", Data = "11/12/2026", FotosNaPrimeira = 2, Modo = ModoLegenda.DescricaoServico });
        r.DefinirTexto(Colagem.Montar("Serviços:\n- Limpeza das calhas;\n- Troca de lâmpadas;").Html);
        Assert.Equal(new DateOnly(2026, 12, 7), r.Cabecalho().Inicio);
        var plano = r.Plano();
        Assert.True(plano.PodeGerar, string.Join(" ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.Equal([2, 6, 1], plano.Paginas.Select(p => p.Fotos.Count));
        Assert.Equal(0, r.DescricoesGuardadas); // no Simplificado so vale a legenda
        Assert.StartsWith("Relatório Simplificado - EMEF Alfa - 2026-12-11", CabecalhoRelatorio.NomeSugerido(plano.Dados, plano.Opcoes.Tipo));

        // Reaberto, o rascunho guarda o periodo, o modelo e as fotos na 1a pagina.
        var reaberto = Novo();
        Assert.True(reaberto.Dados.Periodo);
        Assert.Equal("07/12/2026", reaberto.Dados.Inicio);
        Assert.Equal(2, reaberto.Dados.FotosNaPrimeira);
        Assert.Equal(TipoRelatorio.Simplificado, reaberto.Dados.Tipo);

        r.Alterar(d => d with { Inicio = "31/02/2026" });
        Assert.Contains(r.Problemas(), p => p.Contains("De", StringComparison.Ordinal));
        r.Alterar(d => d with { Inicio = "12/12/2026" });
        Assert.Contains(r.Plano().Avisos, a => a.Mensagem.Contains("início do período", StringComparison.Ordinal));
        Assert.Contains("Limpeza das calhas;", r.ItensComoTopicos() + r.Dados.Observacoes);
        await r.MiniaturasProntasAsync(TimeSpan.FromSeconds(10));
    }
}
