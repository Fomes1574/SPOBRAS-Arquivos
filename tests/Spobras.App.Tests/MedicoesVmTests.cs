using Spobras.App.ViewModels;
using Spobras.Core.Base;
using Spobras.Dados.Configuracao;
using UglyToad.PdfPig;

namespace Spobras.App.Tests;

/// <summary>Aba Medicoes da Base: contratada, filtros, previa e exportacao em PDF e Excel.</summary>
public class MedicoesVmTests : ComApp
{
    private ApoioConsultas Apoio => new(Dialogos, new PerfilRepositorio(Banco), Operacoes, Preferencias, Relogio);

    private async Task<BaseVm> Abrir()
    {
        await Fontes.DefinirAsync(Spobras.Core.Base.Fontes.Mestra, GravarMestra());
        return new BaseVm(Base, Fontes, new Servicos.InterfaceDireta(), _ => { }, apoio: Apoio);
    }

    [Fact]
    public async Task Aba_medicoes_troca_com_as_bases_e_monta_o_relatorio_da_contratada()
    {
        var tela = await Abrir();
        tela.VendoMedicoes = true;
        Assert.False(tela.EmAndamento);
        Assert.Null(tela.Prevista);
        var m = tela.Medicoes;
        Assert.NotEmpty(m.Contratadas);
        Assert.False(m.TemRelatorio);
        Assert.Equal("Escolha a contratada para ver o relatório.", m.Aviso);

        m.Contratada = m.Contratadas[0];
        Assert.True(m.TemRelatorio);
        Assert.Equal($"Relatório de medições — {m.Contratada}", m.Titulo);
        Assert.Equal(["Valor Total", "Pago", "Saldo a pagar", "% pago", "Em trâmite"], m.Indicadores.Select(i => i.Rotulo));
        Assert.NotEmpty(m.Situacao);
        Assert.True(m.Situacao[0].InicioDoContrato);
        Assert.Contains(m.Historico, l => l.Total);
        Assert.DoesNotContain(m.Historico, l => l.Status == "PAGAMENTO EFETUADO");

        m.Recorte = RecorteMedicoes.EmTramite;
        Assert.All(m.Historico.Where(l => !l.Total), l => Assert.False(l.Paga));

        m.MostrarRecorteCommand.Execute("Pagas");
        Assert.Equal(RecorteMedicoes.Pagas, m.Recorte);
        Assert.All(m.Historico.Where(l => !l.Total), l => Assert.True(l.Paga));

        m.LimparFiltrosCommand.Execute(null);
        Assert.Equal(RecorteMedicoes.Todas, m.Recorte);

        tela.MostrarBaseCommand.Execute("andamento");
        Assert.False(tela.VendoMedicoes);
        Assert.True(tela.EmAndamento);
    }

    [Fact]
    public async Task Busca_a_contratada_por_parte_do_nome_sem_acento()
    {
        var tela = await Abrir();
        tela.VendoMedicoes = true;
        var m = tela.Medicoes;
        string nome = m.Contratadas[0];
        string trecho = nome[..Math.Min(5, nome.Length)].ToLowerInvariant();

        m.BuscaContratada = trecho;
        Assert.Contains(nome, m.SugestoesContratada);
        Assert.Equal(BuscaPorTrecho.Filtrar(m.Contratadas, trecho), m.SugestoesContratada);
        Assert.True(m.ListaContratadaAberta);
        Assert.Null(m.Contratada);

        m.BuscaContratada = "zzzz nada";
        Assert.Empty(m.SugestoesContratada);
        Assert.False(m.ListaContratadaAberta);

        m.BuscaContratada = nome;
        Assert.Equal(nome, m.Contratada);
        Assert.False(m.ListaContratadaAberta);
        Assert.True(m.TemRelatorio);
    }

    [Fact]
    public async Task Filtro_troca_cada_lista_da_previa_de_uma_vez()
    {
        var tela = await Abrir();
        tela.VendoMedicoes = true;
        var m = tela.Medicoes;
        m.Contratada = m.Contratadas[0];
        var avisos = new List<string?>();
        m.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        m.Recorte = RecorteMedicoes.Pagas;
        Assert.Equal(1, avisos.Count(n => n == nameof(MedicoesVm.Historico)));
        Assert.Equal(1, avisos.Count(n => n == nameof(MedicoesVm.Situacao)));
        Assert.Equal(1, avisos.Count(n => n == nameof(MedicoesVm.Indicadores)));
    }

    [Fact]
    public async Task Em_segundo_plano_cliques_seguidos_remontam_uma_vez_com_o_ultimo_filtro()
    {
        await Fontes.DefinirAsync(Spobras.Core.Base.Fontes.Mestra, GravarMestra());
        var m = new MedicoesVm(Base, () => null) { EmSegundoPlano = true, Espera = TimeSpan.FromMilliseconds(80) };
        m.Carregar();
        Assert.NotEmpty(m.Contratadas);
        m.Contratada = m.Contratadas[0];
        Assert.True(m.Calculando);
        await m.Pronto;
        Assert.False(m.Calculando);
        Assert.True(m.TemRelatorio);
        Assert.NotEmpty(m.Escolas);
        int todas = m.Historico.Count(l => !l.Total);

        var avisos = new List<string?>();
        m.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);
        m.Recorte = RecorteMedicoes.EmTramite;
        m.Recorte = RecorteMedicoes.Todas;
        m.Recorte = RecorteMedicoes.Pagas;
        await m.Pronto;

        Assert.Equal(1, avisos.Count(n => n == nameof(MedicoesVm.Historico))); // tres cliques, uma remontagem
        Assert.All(m.Historico.Where(l => !l.Total), l => Assert.True(l.Paga));
        Assert.True(m.Historico.Count(l => !l.Total) < todas);
        Assert.Equal(RecorteMedicoes.Pagas, m.Relatorio!.Filtro.Recorte);
    }

    [Fact]
    public async Task Gera_pdf_e_excel_na_pasta_da_base()
    {
        var tela = await Abrir();
        tela.VendoMedicoes = true;
        var m = tela.Medicoes;
        m.Contratada = m.Contratadas[0];
        m.Escola = [m.Escolas[0]];

        await m.ExportarPdfCommand.ExecuteAsync(null);
        Assert.False(m.ResultadoComFalha, m.Resultado);
        Assert.True(m.PodeAbrirExportacao);
        string pasta = Preferencias.DestinoDe(BaseVm.Modulo);
        string pdf = Assert.Single(Directory.GetFiles(pasta, "Relatório de medições - *.pdf"));
        Assert.Contains(m.Escolas[0], Path.GetFileName(pdf));
        using (var doc = PdfDocument.Open(pdf))
        {
            Assert.True(doc.GetPage(1).Width > doc.GetPage(1).Height);
        }

        await m.ExportarExcelCommand.ExecuteAsync(null);
        Assert.False(m.ResultadoComFalha, m.Resultado);
        Assert.Single(Directory.GetFiles(pasta, "Relatório de medições - *.xlsx"));
    }
}
