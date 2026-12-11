using Spobras.Core.Relatorio;

namespace Spobras.Core.Tests;

/// <summary>
/// Relatorio Simplificado (cabecalho so na primeira pagina), periodo De/Ate, descricao geral em linhas e topicos e a
/// colagem do editor (mensagem de WhatsApp virando titulo e topicos). Dados sinteticos.
/// </summary>
public class RelatorioSimplificadoTests
{
    private const string Whats = "Serviços realizados durante a semana:\n- Limpeza das calhas do bloco A;\n- Troca de 12 telhas quebradas na quadra;\n- Pintura do muro da entrada;\n- Reparo da porta do banheiro feminino;\n- Instalação de 4 luminárias no corredor.";

    private static readonly DadosRelatorio Dados = new()
    {
        Unidade = "EMEF Alfa", Contrato = "001/EX/2024", Lote = "12", Contratada = "Construtora Exemplo Ltda.", Portaria = "3",
        Responsavel = "A. Exemplo", Objeto = "Manutenção predial", Inicio = new DateOnly(2026, 12, 7), Data = new DateOnly(2026, 12, 11),
        Observacoes = "<p>Vistoria semanal da obra.</p>" + Colagem.Montar(Whats).Html,
    };

    private static List<FotoRelatorio> Fotos(int n) =>
        [.. Enumerable.Range(1, n).Select(i => new FotoRelatorio($"f{i}.jpg", 4000, 3000) { Legenda = $"Serviço {i}" })];

    private static OpcoesRelatorio Simplificado(int naPrimeira = 4, int outras = 6) =>
        new() { Tipo = TipoRelatorio.Simplificado, FotosNaPrimeira = naPrimeira, FotosPorPagina = outras };

    private static List<string> Texto(PlanoRelatorio plano, PaginaRelatorio pagina) =>
        [.. DesenhoRelatorio.Pagina(plano, pagina, temLogo: false).OfType<TextoDesenho>().SelectMany(t => t.Linhas)];

    // ---------------- Colagem ----------------

    [Fact]
    public void Mensagem_do_whatsapp_vira_titulo_em_negrito_e_topicos_com_o_ponto_e_virgula()
    {
        var c = Colagem.Montar(Whats);
        Assert.True(c.ViraLista);
        Assert.Equal(6, c.Blocos.Count);
        Assert.Equal(TipoDeBloco.Paragrafo, c.Blocos[0].Tipo);
        Assert.True(c.Blocos[0].Trechos[0].Negrito);
        Assert.Equal("Serviços realizados durante a semana:", c.Blocos[0].Texto);
        Assert.All(c.Blocos.Skip(1), b => Assert.Equal(TipoDeBloco.Topico, b.Tipo));
        Assert.Equal("Limpeza das calhas do bloco A;", c.Blocos[1].Texto);
        Assert.Equal("Instalação de 4 luminárias no corredor.", c.Blocos[^1].Texto);

        // Como veio: cada linha um paragrafo, com o "-" (e o que o primeiro Desfazer devolve).
        Assert.Equal(6, c.Linhas.Count);
        Assert.All(c.Linhas, b => Assert.Equal(TipoDeBloco.Paragrafo, b.Tipo));
        Assert.Equal("- Limpeza das calhas do bloco A;", c.Linhas[1].Texto);
    }

    [Fact]
    public void Quebras_de_qualquer_sistema_e_linhas_vazias_viram_uma_linha_por_bloco()
    {
        string texto = "Primeira linha\r\n\r\nSegunda" + (char)0x2028 + "Terceira\rQuarta" + (char)0x200B + "\n   \n" + (char)0x00A0 + " Quinta  com   espaços ";
        var c = Colagem.Montar(texto);
        Assert.False(c.ViraLista);
        Assert.Equal(["Primeira linha", "Segunda", "Terceira", "Quarta", "Quinta com espaços"], c.Blocos.Select(b => b.Texto));
        Assert.All(c.Blocos, b => Assert.Equal(TipoDeBloco.Paragrafo, b.Tipo));
    }

    [Fact]
    public void Numeracao_vira_lista_numerada_e_uma_linha_com_traco_so_nao_vira_lista()
    {
        var numerada = Colagem.Montar("Pendências:\n1. Calhas\n2) Rufos\n3. Pintura");
        Assert.True(numerada.ViraLista);
        Assert.True(numerada.Blocos[0].Trechos[0].Negrito);
        Assert.Equal([1, 2, 3], numerada.Blocos.Skip(1).Select(b => b.Numero));
        Assert.All(numerada.Blocos.Skip(1), b => Assert.Equal(TipoDeBloco.Numerado, b.Tipo));

        var uma = Colagem.Montar("- só uma linha com traço\nE outra sem");
        Assert.False(uma.ViraLista);
        Assert.Equal("- só uma linha com traço", uma.Blocos[0].Texto);

        var semTitulo = Colagem.Montar("• Calhas;\n• Rufos;\nObservação final.");
        Assert.True(semTitulo.ViraLista);
        Assert.False(semTitulo.Blocos[^1].Trechos[0].Negrito); // linha solta depois da lista nao e titulo
    }

    [Fact]
    public void Colagem_vazia_ou_so_com_espacos_nao_gera_bloco()
    {
        Assert.Empty(Colagem.Montar(null).Blocos);
        Assert.Empty(Colagem.Montar(" \r\n\t\n").Blocos);
    }

    // ---------------- Periodo ----------------

    [Fact]
    public void Periodo_sai_abaixo_do_titulo_no_rodape_na_ficha_e_o_nome_usa_a_data_final()
    {
        Assert.Equal("07/12/2026 a 11/12/2026", CabecalhoRelatorio.TextoDaData(Dados));
        Assert.Equal("Período: 07/12/2026 a 11/12/2026", CabecalhoRelatorio.LinhaDaData(Dados));
        var cab = CabecalhoRelatorio.Montar(Dados);
        Assert.Equal("Período: 07/12/2026 a 11/12/2026", cab.DataPorExtenso);
        Assert.Equal("EMEF Alfa · 07/12/2026 a 11/12/2026", cab.Rodape);
        Assert.Equal("Relatório Fotográfico - EMEF Alfa - 2026-12-11", CabecalhoRelatorio.NomeSugerido(Dados));
        Assert.Equal("Relatório Simplificado - EMEF Alfa - 2026-12-11", CabecalhoRelatorio.NomeSugerido(Dados, TipoRelatorio.Simplificado));

        var ficha = PaginadorRelatorio.Paginar(Fotos(2), new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados);
        var textoFicha = ficha.Paginas.SelectMany(p => Texto(ficha, p)).ToList();
        Assert.Contains("PERÍODO DA VISTORIA", textoFicha);
        Assert.Contains("07/12/2026 a 11/12/2026", textoFicha);
        Assert.DoesNotContain("DATA DA VISTORIA", textoFicha);

        // Data unica: como antes.
        var unica = Dados with { Inicio = null };
        Assert.Equal("11 de dezembro de 2026", CabecalhoRelatorio.Montar(unica).DataPorExtenso);
        Assert.Equal("EMEF Alfa · 11/12/2026", CabecalhoRelatorio.Montar(unica).Rodape);
    }

    [Fact]
    public void Periodo_invertido_ou_sem_fim_impede_gerar()
    {
        var invertido = PaginadorRelatorio.Paginar(Fotos(1), new OpcoesRelatorio(), Dados with { Inicio = new DateOnly(2026, 12, 12) });
        Assert.False(invertido.PodeGerar);
        Assert.Contains(invertido.Avisos, a => a.Mensagem.Contains("início do período é depois do fim"));
        var semFim = PaginadorRelatorio.Paginar(Fotos(1), new OpcoesRelatorio(), Dados with { Data = null });
        Assert.Contains(semFim.Avisos, a => a.Mensagem.Contains("Falta a data final"));
    }

    // ---------------- Descricao em linhas ----------------

    [Fact]
    public void Descricao_do_fotografico_sai_em_linhas_e_topicos_e_nao_junta()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(6), new OpcoesRelatorio(), Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        var campo = plano.Cabecalho.Campos.Single(c => c.Rotulo == "DESCRIÇÃO");
        Assert.True(campo.Rico);
        var marcadores = campo.Ricas!.Where(l => l.Marcador == "•").ToList();
        Assert.Equal(5, marcadores.Count);
        Assert.All(marcadores, l => Assert.True(l.Recuo > 0));
        Assert.True(campo.Ricas!.Single(l => l.Bloco == 1).Linha.Pedacos[0].Negrito); // titulo em negrito
        // Cada bloco comeca abaixo do anterior (nunca na mesma linha).
        var primeiras = campo.Ricas!.GroupBy(l => l.Bloco).Select(g => g.First().Topo).ToList();
        Assert.Equal(primeiras.OrderBy(y => y), primeiras);
        Assert.Equal(primeiras.Count, primeiras.Distinct().Count());

        var texto = Texto(plano, plano.Paginas[0]);
        Assert.Contains("Limpeza das calhas do bloco A;", texto);
        Assert.Contains("Serviços realizados durante a semana:", texto);
        Assert.Equal(5, texto.Count(t => t == "•"));
        // No Fotografico a descricao se repete em todas as paginas.
        Assert.All(plano.Paginas, p => Assert.Contains("DESCRIÇÃO", Texto(plano, p)));
    }

    [Fact]
    public void Limites_da_descricao_sao_450_no_fotografico_700_no_simplificado_e_contam_so_o_texto()
    {
        string Texto(int n) => "<ul>" + string.Concat(Enumerable.Range(0, n / 50).Select(_ => "<li>" + new string('a', 50) + "</li>")) + "</ul>";
        Assert.Equal(450, CabecalhoRelatorio.CaracteresDaDescricao(Dados with { Observacoes = Texto(450) }));
        Assert.True(PaginadorRelatorio.Paginar(Fotos(2), new OpcoesRelatorio(), Dados with { Observacoes = Texto(450) }).PodeGerar);
        var acima = PaginadorRelatorio.Paginar(Fotos(2), new OpcoesRelatorio(), Dados with { Observacoes = Texto(500) });
        Assert.Contains(acima.Avisos, a => a.Mensagem.Contains("tem 500 caracteres; o limite é 450"));

        Assert.True(PaginadorRelatorio.Paginar(Fotos(2), Simplificado(0), Dados with { Observacoes = Texto(700) }).PodeGerar);
        var acima2 = PaginadorRelatorio.Paginar(Fotos(2), Simplificado(0), Dados with { Observacoes = Texto(750) });
        Assert.Contains(acima2.Avisos, a => a.Mensagem.Contains("o limite é 700"));
    }

    [Fact]
    public void Fotografico_com_descricao_longa_em_topicos_sugere_o_simplificado()
    {
        string longa = "<p><b>Serviços:</b></p><ul>" + string.Concat(Enumerable.Range(1, 12).Select(i => $"<li>Serviço número {i} feito;</li>")) + "</ul>";
        var plano = PaginadorRelatorio.Paginar(Fotos(12), new OpcoesRelatorio(), Dados with { Observacoes = longa });
        Assert.True(plano.PodeGerar);
        Assert.Contains(plano.Avisos, a => a.Mensagem.Contains("Relatório Simplificado"));
        var curta = PaginadorRelatorio.Paginar(Fotos(12), new OpcoesRelatorio(), Dados with { Observacoes = "<p>Visita.</p>" });
        Assert.DoesNotContain(curta.Avisos, a => a.Mensagem.Contains("Relatório Simplificado"));
    }

    // ---------------- Simplificado ----------------

    [Theory]
    [InlineData(4, 6, 50, 1 + 8)]   // 4 na primeira; 46 / 6 = 8 paginas
    [InlineData(4, 8, 50, 1 + 6)]   // 46 / 8 = 6
    [InlineData(6, 6, 50, 1 + 8)]   // 44 / 6 = 8
    [InlineData(2, 6, 50, 1 + 8)]   // 48 / 6 = 8
    [InlineData(0, 8, 50, 1 + 7)]   // 50 / 8 = 7
    [InlineData(4, 6, 3, 1)]        // cabem todas na primeira
    public void Simplificado_distribui_as_fotos_com_a_primeira_pagina_escolhida(int naPrimeira, int outras, int fotos, int paginas)
    {
        var dados = Dados with { Observacoes = "<p>Visita semanal.</p>" };
        var plano = PaginadorRelatorio.Paginar(Fotos(fotos), Simplificado(naPrimeira, outras), dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.Equal(paginas, plano.Paginas.Count);
        Assert.Equal(Math.Min(naPrimeira, fotos), plano.Paginas[0].Fotos.Count);
        Assert.All(plano.Paginas.Skip(1).SkipLast(1), p => Assert.Equal(outras, p.Fotos.Count));
        Assert.Equal(fotos, plano.TotalDeFotos);
        Assert.Equal(Enumerable.Range(1, fotos), plano.Paginas.SelectMany(p => p.Fotos).Select(f => f.Numero));
    }

    [Fact]
    public void Simplificado_tem_cabecalho_so_na_primeira_fotos_maiores_depois_e_rodape_em_todas()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(20), Simplificado(), Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        var primeira = Texto(plano, plano.Paginas[0]);
        Assert.Contains("RELATÓRIO SIMPLIFICADO", primeira);
        Assert.Contains("Período: 07/12/2026 a 11/12/2026", primeira);
        Assert.Contains("DESCRIÇÃO", primeira);
        Assert.Contains("Limpeza das calhas do bloco A;", primeira);

        foreach (var p in plano.Paginas.Skip(1))
        {
            var texto = Texto(plano, p);
            Assert.DoesNotContain("RELATÓRIO SIMPLIFICADO", texto);
            Assert.DoesNotContain("DESCRIÇÃO", texto);
            Assert.DoesNotContain("UNIDADE EDUCACIONAL", texto);
            Assert.Contains("EMEF Alfa · 07/12/2026 a 11/12/2026", texto);
            Assert.Contains($"Página {p.Numero} de {plano.Paginas.Count}", texto);
            Assert.True(p.TopoDasFotos < plano.Paginas[0].TopoDasFotos);
            Assert.Equal(GradeRelatorio.MargemDeCima, p.TopoDasFotos, 3);
        }

        // As fotos das paginas sem cabecalho sao maiores (ou iguais, no limite 4:3) que as da primeira.
        double q1 = plano.Paginas[0].Fotos[0].Quadro.Altura, q2 = plano.Paginas[1].Fotos[0].Quadro.Altura;
        Assert.True(q2 >= q1 - 0.01);
        // Nada passa do fim do conteudo.
        Assert.All(plano.Paginas, p => Assert.True(p.BaseDasFotos <= GradeRelatorio.FimDoConteudo + 0.01));
    }

    [Fact]
    public void Simplificado_sem_fotos_na_primeira_deixa_so_cabecalho_e_descricao_nela()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(7), Simplificado(0, 6), Dados);
        Assert.True(plano.PodeGerar);
        Assert.Empty(plano.Paginas[0].Fotos);
        Assert.Contains("DESCRIÇÃO", Texto(plano, plano.Paginas[0]));
        Assert.Equal(6, plano.Paginas[1].Fotos.Count);
        Assert.Single(plano.Paginas[2].Fotos);
    }

    [Fact]
    public void Simplificado_avisa_quando_a_descricao_nao_deixa_caber_as_fotos_escolhidas_na_primeira()
    {
        string longa = "<p><b>Serviços realizados durante a semana:</b></p><ul>" +
            string.Concat(Enumerable.Range(1, 16).Select(i => $"<li>Serviço {i} da semana;</li>")) + "</ul>";
        var seis = PaginadorRelatorio.Paginar(Fotos(20), Simplificado(6), Dados with { Observacoes = longa });
        Assert.False(seis.PodeGerar);
        var aviso = Assert.Single(seis.Avisos, a => a.Gravidade == Gravidade.ImpedeGerar);
        Assert.Contains("não cabem 6 fotos na primeira página", aviso.Mensagem);
        Assert.True(PaginadorRelatorio.Paginar(Fotos(20), Simplificado(0), Dados with { Observacoes = longa }).PodeGerar);
    }

    [Fact]
    public void Simplificado_ignora_a_descricao_do_servico_e_aceita_so_6_ou_8_nas_outras()
    {
        var fotos = Fotos(10).Select(f => f with { Descricao = "Descrição longa do serviço que não deve sair." }).ToList();
        var plano = PaginadorRelatorio.Paginar(fotos, Simplificado() with { Modo = ModoLegenda.DescricaoServico, FotosPorPagina = 4 }, Dados);
        Assert.True(plano.PodeGerar);
        Assert.All(plano.Paginas.SelectMany(p => p.Fotos), f => Assert.Empty(f.LinhasDaDescricao));
        Assert.Equal(6, plano.Paginas[1].Fotos.Count); // 4 vira 6
    }

    [Theory]
    [InlineData(4, 6, 4)]
    [InlineData(4, 6, 10)]
    [InlineData(4, 8, 12)]
    [InlineData(0, 6, 6)]
    [InlineData(6, 8, 6)]
    public void Simplificado_com_assinaturas_nunca_as_deixa_sozinhas_nem_passa_da_pagina(int naPrimeira, int outras, int fotos)
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(fotos), Simplificado(naPrimeira, outras) with { Assinaturas = true }, Dados);
        Assert.True(plano.PodeGerar, string.Join(" | ", plano.Avisos.Select(a => a.Mensagem)));
        var ultima = plano.Paginas[^1];
        Assert.NotNull(ultima.Assinaturas);
        Assert.NotEmpty(ultima.Fotos);
        Assert.True(ultima.BaseDasFotos + GradeRelatorio.BlocoDasAssinaturas <= GradeRelatorio.FimDoConteudo + 0.01);
        Assert.Equal(fotos, plano.TotalDeFotos);
    }

    [Fact]
    public void Campo_em_branco_nao_aparece_no_simplificado()
    {
        var plano = PaginadorRelatorio.Paginar(Fotos(2), Simplificado(), new DadosRelatorio { Unidade = "EMEF Alfa" });
        var texto = Texto(plano, plano.Paginas[0]);
        Assert.DoesNotContain("CONTRATO", texto);
        Assert.DoesNotContain("DESCRIÇÃO", texto);
        Assert.DoesNotContain(texto, t => t.StartsWith("Período", StringComparison.Ordinal));
        Assert.Contains("RELATÓRIO SIMPLIFICADO", texto);
    }
}
