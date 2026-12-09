using Spobras.Core.Base;
using Spobras.Dados.Base;
using Spobras.Testes;

namespace Spobras.Dados.Tests;

/// <summary>Relatorio de medicoes de uma contratada (dados ficticios do prototipo).</summary>
public class RelatorioMedicoesTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("spobras-medicoes-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private static RelatorioMedicoes Montar(FiltroMedicoes? filtro = null) =>
        RelatorioMedicoes.Montar(MedicoesFicticias.Obras, MedicoesFicticias.Medicoes,
            filtro ?? new FiltroMedicoes { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);

    [Fact]
    public void Historico_em_ordem_de_portaria_contrato_e_numero_com_a_complementar_logo_depois()
    {
        var r = Montar();
        Assert.Equal(
        [
            "010/EX/2024 1 EMEF Alfa", "010/EX/2024 1 EMEI Beta", "010/EX/2024 2 EMEF Alfa", "010/EX/2024 2 EMEI Beta",
            "010/EX/2024 3 EMEF Alfa", "010/EX/2024 3 EMEI Beta", "010/EX/2024 0003C EMEF Alfa", "010/EX/2024 4 EMEF Alfa",
            "027/EX/2024 1 CEI Gama", "027/EX/2024 2 CEI Gama", "027/EX/2024 3 CEI Gama",
        ], r.Historico.Select(l => $"{l.Contrato} {l.Numero} {l.Escola}"));

        // Nome da escola sempre da obra (a medicao veio "EMEI BETA"); outra contratada e SIURB ficam de fora.
        Assert.DoesNotContain(r.Historico, l => l.Escola == "EMEI BETA" || l.Escola == "EMEF Delta" || l.Numero == "9");
    }

    [Fact]
    public void Valor_da_medicao_e_considerado_mais_reajuste_e_pago_vira_Pago()
    {
        var r = Montar();
        var terceira = r.Historico.Single(l => l.Numero == "3" && l.Escola == "EMEF Alfa");
        Assert.Equal(152_554.50m, terceira.Valor);
        Assert.Equal(RelatorioMedicoes.Pago, terceira.Status);
        Assert.True(terceira.Paga);

        var quarta = r.Historico.Single(l => l.Numero == "4");
        Assert.Equal(99_470m, quarta.Valor);
        Assert.Null(quarta.Pago);
        Assert.Null(quarta.Pagamento);
        Assert.Equal("Protocolada", quarta.Status);

        var semProtocolo = r.Historico.Single(l => l.Numero == "3" && l.Escola == "EMEI Beta");
        Assert.Null(semProtocolo.Protocolo);
        Assert.Equal("Em análise fiscal", semProtocolo.Status);

        Assert.Equal(1_077_434.50m, r.TotalValor);
        Assert.Equal(860_964.50m, r.TotalPago);
    }

    [Fact]
    public void Contratos_calcula_saldo_a_pagar_em_tramite_por_escola_e_prazo()
    {
        var r = Montar();
        Assert.Equal(["EMEF Alfa", "EMEI Beta", "CEI Gama"], r.Situacao.Select(s => s.Escola));

        var alfa = r.Situacao[0];
        Assert.Equal(532_504.50m, alfa.Pago); // valor pago da mestra (nao o medido)
        Assert.Equal(717_429.90m, alfa.Saldo); // valor total - pago (nunca o saldo da fonte)
        Assert.Equal(99_470m, alfa.Tramite); // medicao 4 protocolada
        Assert.Equal(-0.01m, alfa.PercentualAditado);
        Assert.Equal("54 dias", alfa.Prazo);
        Assert.False(alfa.Vencido);
        Assert.Equal(76_000m, r.Situacao[1].Tramite); // EMEI Beta: so a da analise fiscal

        var gama = r.Situacao[2];
        Assert.Equal("Vencido há 38 dias", gama.Prazo);
        Assert.True(gama.Vencido);
        Assert.Equal(0m, gama.PercentualAditado); // -0,68 sobre 760.000 com duas casas
    }

    [Fact]
    public void Soma_por_contrato_e_total_geral_dos_indicadores()
    {
        var r = Montar();
        Assert.Equal(2, r.Contratos.Count);
        var c10 = r.Contratos[0];
        Assert.Equal(("010/EX/2024", "3", "LOTE 12", 2), (c10.Contrato, c10.Portaria, c10.Lote, c10.Escolas));
        Assert.Equal(2_278_934.40m, c10.Contratado);
        Assert.Equal(708_004.50m, c10.Pago);
        Assert.Equal(1_570_929.90m, c10.Saldo);
        Assert.Equal(31.07m, c10.PercentualPago);
        Assert.Equal(175_470m, c10.Tramite);

        var c27 = r.Contratos[1];
        Assert.Equal(20.13m, c27.PercentualPago);
        Assert.Equal(152_960m, c27.Pago);
        Assert.Equal(41_000m, c27.Tramite);

        var total = r.Total;
        Assert.Equal(3_038_933.72m, total.Contratado);
        Assert.Equal(860_964.50m, total.Pago);
        Assert.Equal(2_177_969.22m, total.Saldo);
        Assert.Equal(28.33m, total.PercentualPago);
        Assert.Equal(216_470m, total.Tramite);
        Assert.Equal(1.64m, total.PercentualAditado);
        Assert.Equal(r.TotalPago, total.Pago); // nos dados ficticios, o pago da mestra bate com as medicoes pagas
    }

    [Fact]
    public void Em_tramite_segue_o_recorte_e_paga_sem_protocolo_fica_sem_data()
    {
        var pagas = Montar(new() { Contratada = MedicoesFicticias.Contratada, Recorte = RecorteMedicoes.Pagas });
        Assert.All(pagas.Situacao, s => Assert.Equal(0m, s.Tramite));
        Assert.Equal(860_964.50m, pagas.Total.Pago); // o pago e da obra, nao do recorte

        var antiga = Montar().Historico.Single(l => l.Contrato == "027/EX/2024" && l.Numero == "1");
        Assert.True(antiga.Paga);
        Assert.Null(antiga.Protocolo);
    }

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "3" }, "3")]
    [InlineData(new[] { "3", "4" }, "3 e 4")]
    [InlineData(new[] { "2 (2025)", "3", "4" }, "2 (2025), 3 e 4")]
    public void Lista_de_portarias_com_virgula_e_e(string[] itens, string esperado) =>
        Assert.Equal(esperado, RelatorioMedicoes.Lista(itens));

    [Fact]
    public void Identificacao_com_varias_portarias_junta_num_campo_so()
    {
        var r = Montar();
        Assert.Equal("3 e 4", r.Identificacao.Single(c => c.Rotulo == "Portarias").Valor);
        var so3 = Montar(new() { Contratada = MedicoesFicticias.Contratada, Portaria = ["3"] });
        Assert.Equal("3", so3.Identificacao.Single(c => c.Rotulo == "Portaria").Valor);
    }

    [Fact]
    public void Recortes_pagas_em_tramite_status_e_periodo()
    {
        var pagas = Montar(new() { Contratada = MedicoesFicticias.Contratada, Recorte = RecorteMedicoes.Pagas });
        Assert.All(pagas.Historico, l => Assert.True(l.Paga));
        Assert.Equal(8, pagas.Historico.Count);
        Assert.Equal(3, pagas.Situacao.Count); // a situacao contratual nao depende do recorte das medicoes

        var tramite = Montar(new() { Contratada = MedicoesFicticias.Contratada, Recorte = RecorteMedicoes.EmTramite });
        Assert.Equal(["3", "4", "3"], tramite.Historico.Select(l => l.Numero));
        Assert.Equal(216_470m, tramite.TotalValor);
        Assert.Equal(0m, tramite.TotalPago);

        var status = Montar(new() { Contratada = MedicoesFicticias.Contratada, Status = ["pago"] });
        Assert.Equal(8, status.Historico.Count);

        var periodo = Montar(new() { Contratada = "CONSTRUTORA ALFA LTDA", De = new(2026, 1, 1), Ate = new(2026, 12, 31) });
        Assert.Equal(["3", "4", "3"], periodo.Historico.Select(l => l.Numero));
        Assert.Contains("Período de 01/01/2026 a 31/12/2026", periodo.Subtitulo);
    }

    [Fact]
    public void Contrato_concluido_mostra_so_as_pagas_e_prazo_encerrado()
    {
        var obras = MedicoesFicticias.Obras.Select(o => o.Contrato == "027/EX/2024" ? o with { StatusContrato = "CONCLUÍDO" } : o).ToArray();
        var r = RelatorioMedicoes.Montar(obras, MedicoesFicticias.Medicoes, new() { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);
        Assert.Equal(["1", "2"], r.Historico.Where(l => l.Contrato == "027/EX/2024").Select(l => l.Numero));
        Assert.Equal("Encerrado", r.Situacao.Single(s => s.Escola == "CEI Gama").Prazo);
    }

    [Fact]
    public void Recorte_por_escola_e_por_contrato_muda_subtitulo_e_identificacao()
    {
        var escola = Montar(new() { Contratada = MedicoesFicticias.Contratada, Escola = ["EMEF Alfa"] });
        Assert.True(escola.UmaEscola);
        Assert.Equal("EMEF Alfa · Contrato 010/EX/2024", escola.Subtitulo);
        Assert.Equal(["Escola", "Contrato", "Portaria", "Lote", "Data da OS", "Término", "Status do contrato", "Prazo restante"],
            escola.Identificacao.Select(c => c.Rotulo));
        Assert.Equal(631_974.50m, escola.TotalValor);
        Assert.Equal(532_504.50m, escola.TotalPago);

        var contrato = Montar(new() { Contratada = MedicoesFicticias.Contratada, Contrato = ["010/EX/2024"] });
        Assert.True(contrato.UmContrato);
        Assert.False(contrato.UmaEscola);
        Assert.Equal("Contrato 010/EX/2024 · Portaria 3 · Lote 12", contrato.Subtitulo);
        Assert.Equal("2", contrato.Identificacao.Single(c => c.Rotulo == "Escolas").Valor);
        Assert.Equal("54 dias", contrato.Identificacao.Single(c => c.Rotulo == "Prazo restante").Valor);

        var tudo = Montar();
        Assert.Equal("2 contratos · 3 escolas", tudo.Subtitulo);
        Assert.DoesNotContain(tudo.Identificacao, c => c.Rotulo == "Data da OS"); // datas diferentes: nao aparece
        // Varios contratos: termino, status e prazo sao do contrato e ficam so na tabela, mesmo quando iguais.
        var vigentes = RelatorioMedicoes.Montar(MedicoesFicticias.Obras.Select(o => o with { StatusContrato = "VIGENTE" }).ToArray(),
            MedicoesFicticias.Medicoes, new FiltroMedicoes { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);
        Assert.Equal(["Contratada", "Contratos", "Escolas", "Portarias"], vigentes.Identificacao.Select(c => c.Rotulo));
    }

    [Theory]
    [InlineData(2026, 12, 9, "1 dia", false)]
    [InlineData(2026, 12, 8, "Vence hoje", false)]
    [InlineData(2026, 12, 7, "Vencido há 1 dia", true)]
    public void Prazo_em_dias(int ano, int mes, int dia, string texto, bool vencido) =>
        Assert.Equal((texto, vencido), RelatorioMedicoes.Prazo(new DateOnly(ano, mes, dia), "VIGENTE", MedicoesFicticias.Hoje));

    [Fact]
    public void Do_banco_com_portaria_da_medicao_e_contratadas()
    {
        var repo = new BaseRepositorio(new BancoApp(Path.Combine(_pasta, "app.db")));
        var medicoes = MedicoesFicticias.Medicoes
            .Select(m => m.Contrato == "027/EX/2024" && m.Numero == "3" ? m with { Portaria = "4A" } : m).ToArray();
        repo.GravarMestra(new MestraImportada(MedicoesFicticias.Obras, medicoes, [], new Dictionary<long, string?>(), []),
            new FonteInfo { Id = Fontes.Mestra, Nome = "mestra", Versao = 1, Estado = EstadoFonte.Atualizada });

        Assert.Equal(["Construtora Alfa Ltda", "Construtora Beta S.A."], repo.Contratadas());
        var r = repo.RelatorioDeMedicoes(new() { Contratada = "construtora alfa ltda" }, MedicoesFicticias.Hoje);
        Assert.Equal("Construtora Alfa Ltda", r.Contratada);
        Assert.Equal(11, r.Historico.Count);
        Assert.Equal("4A", r.Historico.Single(l => l.Contrato == "027/EX/2024" && l.Numero == "3").Portaria);
        Assert.Equal(1_077_434.50m, r.TotalValor);

        Assert.True(repo.RelatorioDeMedicoes(new(), MedicoesFicticias.Hoje).Vazio);
    }

    [Fact]
    public void Do_banco_a_portaria_sai_resumida_pela_Dotacoes()
    {
        var repo = new BaseRepositorio(new BancoApp(Path.Combine(_pasta, "app.db")));
        var obras = MedicoesFicticias.Obras.Select(o => o with
        {
            Portaria = o.Portaria == "3" ? "PORTARIA CONJUNTA EX Nº 03 (2021)" : o.Contrato == "027/EX/2024" ? "Portaria Conjunta EX nº 02 (2025)" : o.Portaria,
        }).ToArray();
        var medicoes = MedicoesFicticias.Medicoes
            .Select(m => m.Contrato == "010/EX/2024" && m.Numero == "4" ? m with { Portaria = "PORTARIA CONJUNTA EX Nº 03 (2021)" } : m).ToArray();
        repo.GravarMestra(new MestraImportada(obras, medicoes, [], new Dictionary<long, string?>(), []),
            new FonteInfo { Id = Fontes.Mestra, Nome = "mestra", Versao = 1, Estado = EstadoFonte.Atualizada });

        // Sem a Dotações nova (o caso do usuario antes de reler), fica so o numero: o texto completo nunca sai.
        var semDotacoes = repo.RelatorioDeMedicoes(new() { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);
        Assert.Equal("3", semDotacoes.Situacao.Single(s => s.Escola == "EMEF Alfa").Portaria);
        Assert.Equal("2", semDotacoes.Situacao.Single(s => s.Escola == "CEI Gama").Portaria);
        Assert.Equal("2 e 3", semDotacoes.Identificacao.Single(c => c.Rotulo == "Portarias").Valor);
        Assert.DoesNotContain(semDotacoes.Historico, l => l.Portaria.Contains("PORTARIA", StringComparison.OrdinalIgnoreCase));

        repo.GravarDotacoes(ImportadorDotacoes.Importar(BaseSintetica.DotacoesComPortariaResumida()),
            new FonteInfo { Id = Fontes.Dotacoes, Nome = "dotacoes", Versao = 1, Estado = EstadoFonte.Atualizada });
        var r = repo.RelatorioDeMedicoes(new() { Contratada = MedicoesFicticias.Contratada }, MedicoesFicticias.Hoje);
        Assert.Equal(["2 (2025)", "3", "3"], r.Situacao.Select(s => s.Portaria));
        Assert.Equal("3", r.Historico.Single(l => l.Numero == "4").Portaria);
        Assert.Equal("2 (2025) e 3", r.Identificacao.Single(c => c.Rotulo == "Portarias").Valor);

        // O filtro de portaria usa a forma resumida.
        Assert.Single(repo.RelatorioDeMedicoes(new() { Contratada = MedicoesFicticias.Contratada, Portaria = ["2 (2025)"] }, MedicoesFicticias.Hoje).Situacao);
    }

    [Fact]
    public void Importa_portaria_completa_e_resumida_da_Dotacoes()
    {
        var dados = ImportadorDotacoes.Importar(BaseSintetica.DotacoesComPortariaResumida());
        var p2 = dados.Vinculos.Where(v => v.Portaria.StartsWith("Portaria 2", StringComparison.Ordinal)).Select(v => v.PortariaResumida).ToList();
        Assert.Equal(["2 (2024)", "2 (2025)"], p2);
        Assert.All(dados.Vinculos.Where(v => v.Portaria == "Portaria 3"), v => Assert.Equal(("PORTARIA CONJUNTA EX Nº 03 (2021)", "3"), (v.PortariaCompleta, v.PortariaResumida)));

        // Formato antigo (sem as colunas): continua lendo, sem resumida.
        Assert.All(ImportadorDotacoes.Importar(BaseSintetica.Dotacoes()).Vinculos, v => Assert.Null(v.PortariaResumida));
    }

    [Fact]
    public void Importa_a_portaria_da_medicao_quando_a_coluna_existe()
    {
        var dados = ImportadorMestra.Importar(BaseSintetica.Mestra());
        Assert.Contains(dados.Medicoes, m => m.Portaria == "PORTARIA 3");
        Assert.Contains(dados.Medicoes, m => m.Portaria is null); // celula vazia

        // Sem a coluna (opcional), a importacao continua e a medicao fica sem portaria.
        var planilha = BaseSintetica.Mestra();
        var tabela = planilha.TabelasPorNome[ImportadorMestra.TabelaMedicoes];
        int coluna = tabela.Colunas.ToList().IndexOf("portaria");
        planilha.Tabela(ImportadorMestra.TabelaMedicoes, [.. tabela.Colunas.Where((_, i) => i != coluna)],
            [.. tabela.Linhas.Select(l => l.Where((_, i) => i != coluna).ToArray())]);
        Assert.All(ImportadorMestra.Importar(planilha).Medicoes, m => Assert.Null(m.Portaria));
    }
}
