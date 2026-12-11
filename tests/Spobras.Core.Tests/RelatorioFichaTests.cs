using Spobras.Core.Relatorio;

namespace Spobras.Core.Tests;

/// <summary>
/// Modelo "Ficha da obra + fotos", itens da vistoria, linha do item embaixo da legenda, faixas de item, texto com
/// formatacao basica e as ordenacoes. Dados sinteticos.
/// </summary>
public class RelatorioFichaTests
{
    private static readonly ItemRelatorio Equipamentos = new("Instalação de equipamentos") { Local = "Sala multiuso", Inicio = new DateOnly(2026, 11, 3), Fim = new DateOnly(2026, 11, 21), Descricao = "Fixação dos suportes na laje e testes de projeção." };
    private static readonly ItemRelatorio Cobertura = new("Cobertura metálica") { Descricao = "Montagem da estrutura e das calhas." };

    private static readonly DadosRelatorio Dados = new()
    {
        Unidade = "EMEF Alfa", Contrato = "001/EX/2024", Lote = "12", Contratada = "Construtora Exemplo Ltda.", Portaria = "Nº 03 (2024)",
        ProcessoSei = "0000.2024/0000000-0", DataOs = new DateOnly(2025, 3, 14), Data = new DateOnly(2026, 11, 21), Responsavel = "A. Exemplo",
        Objeto = "Ampliação: sala multiuso", Observacoes = "<p>Vistoria com o encarregado.</p><ul><li><b>Cobertura</b> montada.</li><li>Pintura iniciada.</li></ul><ol><li>Conferir as calhas.</li></ol>",
        Itens = [Equipamentos, Cobertura],
    };

    private static FotoRelatorio Foto(int n, string legenda = "", ItemRelatorio? item = null, bool emPe = false) =>
        new($"f{n}.jpg", emPe ? 3000 : 4000, emPe ? 4000 : 3000) { Legenda = legenda, Item = item };

    private static List<FotoRelatorio> Varias(int n) =>
        [.. Enumerable.Range(1, n).Select(i => Foto(i, i % 4 == 0 ? "" : $"Serviço {i}", i % 3 == 0 ? null : i % 2 == 0 ? Equipamentos : Cobertura, i % 5 == 0))];

    private static IEnumerable<string> TodoTexto(PlanoRelatorio plano) =>
        plano.Paginas.SelectMany(p => DesenhoRelatorio.Pagina(plano, p, temLogo: true)).OfType<TextoDesenho>().SelectMany(t => t.Linhas);

    // ---------------- Texto com formatacao ----------------

    [Fact]
    public void Texto_rico_le_paragrafos_listas_negrito_italico_e_tamanhos()
    {
        var blocos = TextoRico.Ler("<p>Um <b>dois</b> <i>três</i> <span class=\"t-maior\">quatro</span></p><ul><li>a</li><li>b</li></ul><ol><li>x</li><li>y</li></ol><p><span class='t-menor'>fim</span></p>");
        Assert.Equal([TipoDeBloco.Paragrafo, TipoDeBloco.Topico, TipoDeBloco.Topico, TipoDeBloco.Numerado, TipoDeBloco.Numerado, TipoDeBloco.Paragrafo], blocos.Select(b => b.Tipo));
        Assert.Equal([1, 2], blocos.Where(b => b.Tipo == TipoDeBloco.Numerado).Select(b => b.Numero));
        var p = blocos[0].Trechos;
        Assert.Contains(p, t => t.Texto == "dois" && t.Negrito && !t.Italico);
        Assert.Contains(p, t => t.Texto.Trim() == "três" && t.Italico);
        Assert.Contains(p, t => t.Texto == "quatro" && t.Tamanho == 1);
        Assert.Equal(-1, blocos[^1].Trechos[0].Tamanho);
        Assert.Equal("Um dois três quatro • a • b 1. x 2. y fim", TextoRico.Plano(TextoRico.Html(blocos)));
    }

    [Fact]
    public void Texto_rico_normaliza_ida_e_volta_e_ignora_o_que_nao_conhece()
    {
        string html = TextoRico.Normalizar("<div>Olá <strong>mundo</strong></div><script>alert(1)</script><style>p{}</style><p></p><p>&lt;b&gt; não é tag</p><font size=\"5\">grande</font><br>linha");
        Assert.DoesNotContain("script", html);
        Assert.DoesNotContain("alert", html);
        Assert.Equal(html, TextoRico.Normalizar(html)); // estavel
        var blocos = TextoRico.Ler(html);
        Assert.Equal(["Olá mundo", "<b> não é tag", "grande", "linha"], blocos.Select(b => b.Texto));
        Assert.Equal(1, blocos[2].Trechos[0].Tamanho);
        Assert.Empty(TextoRico.Ler(""));
        Assert.Empty(TextoRico.Ler("<p>   </p><ul><li> </li></ul>"));
        Assert.Equal("<p>linha 1</p><p>linha 2</p>", TextoRico.DeTextoSimples("linha 1\r\n\r\nlinha 2"));
    }

    [Fact]
    public void Texto_rico_quebra_sem_passar_da_largura_e_sem_perder_palavra()
    {
        var trechos = new[] { new TrechoRico("Execução da cobertura "), new TrechoRico("metálica do bloco", Negrito: true), new TrechoRico(" com calhas e rufos em todo o perímetro ", Tamanho: 1), new TrechoRico("conferidos", Italico: true) };
        var linhas = TextoRico.Quebrar(trechos, 120);
        Assert.True(linhas.Count > 2);
        foreach (var l in linhas)
        {
            var ultimo = l.Pedacos[^1];
            Assert.True(ultimo.X + TextoMedido.Largura(ultimo.Texto, ultimo.Tamanho, ultimo.Negrito) <= 120.01);
            Assert.Equal(l.Pedacos.Max(p => p.Tamanho) * TextoRico.EntreLinhas, l.Altura, 3);
        }

        string junto = string.Join(" ", linhas.SelectMany(l => l.Pedacos).Select(p => p.Texto));
        Assert.Equal(string.Join(" ", trechos.Select(t => t.Texto.Trim())).Replace("  ", " "), junto);
        Assert.Contains(linhas.SelectMany(l => l.Pedacos), p => p.Texto.Contains("conferidos") && p.Italico);
        Assert.Contains(linhas.SelectMany(l => l.Pedacos), p => p.Texto.Contains("metálica") && p.Negrito);
    }

    // ---------------- Texto embaixo da foto ----------------

    [Fact]
    public void Embaixo_da_foto_sai_legenda_e_item_sem_numero_e_sem_local_vazio()
    {
        var plano = PaginadorRelatorio.Paginar([Foto(1, "Suporte do projetor", Equipamentos), Foto(2, "Estrutura montada", Cobertura), Foto(3)], new OpcoesRelatorio { FotosPorPagina = 4 }, Dados);
        var f = plano.Paginas[0].Fotos;
        Assert.Equal(["Instalação de equipamentos · Sala multiuso"], f[0].LinhasDoItemOuVazio);
        Assert.Equal(["Cobertura metálica"], f[1].LinhasDoItemOuVazio); // sem local: so o nome, sem ponto sobrando
        Assert.Empty(f[2].LinhasDoItemOuVazio);
        Assert.Equal(f[0].Legenda.Base, f[0].AreaDoItem.Y, 3); // logo embaixo da legenda
        Assert.DoesNotContain(TodoTexto(plano), t => t.StartsWith("Foto ", StringComparison.Ordinal));
        Assert.Contains("Instalação de equipamentos · Sala multiuso", TodoTexto(plano));

        var sem = PaginadorRelatorio.Paginar([Foto(1, "Suporte", Equipamentos)], new OpcoesRelatorio { ItemNaFoto = false }, Dados);
        Assert.Empty(sem.Paginas[0].Fotos[0].LinhasDoItemOuVazio);
    }

    [Fact]
    public void Sem_texto_nenhum_nao_reserva_espaco_embaixo_das_fotos()
    {
        var vazio = PaginadorRelatorio.Paginar([Foto(1), Foto(2), Foto(3)], new OpcoesRelatorio { FotosPorPagina = 2 }, Dados);
        Assert.All(vazio.Paginas.SelectMany(p => p.Fotos), f => Assert.Equal(f.Quadro.Altura, f.Espaco.Altura, 3));
        var comItem = PaginadorRelatorio.Paginar([Foto(1, item: Cobertura), Foto(2)], new OpcoesRelatorio { FotosPorPagina = 2 }, Dados);
        var a = comItem.Paginas[0].Fotos;
        Assert.True(a[0].Espaco.Altura > a[0].Quadro.Altura); // so a linha do item
        Assert.Equal(a[0].Quadro.Base + GradeRelatorio.RespiroDaLegenda, a[0].AreaDoItem.Y, 3); // sem legenda, o item sobe
        Assert.True(vazio.AlturaDoQuadro >= comItem.AlturaDoQuadro); // sem texto, sobra mais para a foto
        RelatorioTests.ConferirPlano(vazio);
        RelatorioTests.ConferirPlano(comItem);
    }

    // ---------------- Ficha ----------------

    [Fact]
    public void Ficha_vem_antes_e_as_fotos_levam_so_o_cabecalho_curto()
    {
        var opcoes = new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FotosPorPagina = 4 };
        var plano = PaginadorRelatorio.Paginar(Varias(9), opcoes, Dados);
        Assert.True(plano.PodeGerar, string.Join(" ", plano.Avisos.Select(a => a.Mensagem)));
        Assert.True(plano.Paginas[0].DaFicha);
        Assert.Empty(plano.Paginas[0].Fotos);
        Assert.Equal(Enumerable.Range(1, plano.Paginas.Count), plano.Paginas.Select(p => p.Numero));
        var fotos = plano.Paginas.Where(p => !p.DaFicha).ToList();
        Assert.Equal(3, fotos.Count);
        Assert.All(fotos, p => Assert.Equal(CabecalhoCurto.TopoDoConteudo, p.TopoDasFotos, 3));
        Assert.Equal(9, plano.TotalDeFotos);

        var ficha = DesenhoRelatorio.Pagina(plano, plano.Paginas[0], temLogo: true).OfType<TextoDesenho>().SelectMany(t => t.Linhas).ToList();
        Assert.Contains("Relatório de Vistoria", ficha);
        Assert.Contains("EMEF Alfa", ficha);
        Assert.Contains("Observações da vistoria", ficha);
        Assert.Contains("Itens", ficha);
        Assert.Contains("DATA DA VISTORIA", ficha);
        Assert.DoesNotContain(ficha, t => t.Contains("Fotos gerais", StringComparison.Ordinal));
        Assert.DoesNotContain(ficha, t => t.Contains(" fotos ·", StringComparison.Ordinal)); // sem linha de resumo
        var pagFotos = DesenhoRelatorio.Pagina(plano, fotos[0], temLogo: true).OfType<TextoDesenho>().SelectMany(t => t.Linhas).ToList();
        Assert.Contains("Relatório fotográfico", pagFotos);
        Assert.DoesNotContain("UNIDADE EDUCACIONAL", pagFotos); // sem o cabecalho completo
        Assert.Contains("EMEF Alfa · 21/11/2026", pagFotos); // rodape: escola e data
        foreach (var p in fotos)
        {
            RelatorioTests.ConferirPagina(plano, p);
        }
    }

    [Fact]
    public void Ficha_com_foto_de_abertura_tem_2_colunas_e_sem_foto_3()
    {
        var com = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados with { Abertura = new FotoRelatorio("placa.jpg", 4000, 3000), LegendaDaAbertura = "Placa da obra" });
        var sem = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados);
        var dCom = com.Paginas[0].Ficha!.OfType<DadosDaFicha>().Single();
        var dSem = sem.Paginas[0].Ficha!.OfType<DadosDaFicha>().Single();
        Assert.Equal(2, dCom.Colunas);
        Assert.Equal(3, dSem.Colunas);
        Assert.NotNull(dCom.Abertura);
        Assert.Equal(["Placa da obra"], dCom.Abertura!.LinhasDaLegenda);
        Assert.All(dCom.Celulas, c => Assert.True(c.Area.Direita <= dCom.Abertura.Quadro.X - 1, "dado invade a foto"));
        Assert.Contains(dSem.Celulas, c => c.Area.Direita > GradeRelatorio.MargemLateral + GradeRelatorio.Largura * 0.9); // ocupa a largura toda
        Assert.Contains(DesenhoRelatorio.Pagina(com, com.Paginas[0], false).OfType<ImagemDesenho>(), i => i.Foto?.Caminho == "placa.jpg");
    }

    [Fact]
    public void Campo_vazio_nao_aparece_na_ficha()
    {
        var plano = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, new DadosRelatorio { Unidade = "EMEF Alfa", Contrato = "001/EX/2024" });
        var blocos = plano.Paginas[0].Ficha!;
        Assert.Equal(["CONTRATO"], blocos.OfType<DadosDaFicha>().Single().Celulas.Select(c => c.Rotulo));
        Assert.Empty(blocos.OfType<SecaoDaFicha>()); // sem objeto, observacoes e itens: nenhuma secao
        Assert.Single(plano.Paginas, p => p.DaFicha);
    }

    [Fact]
    public void Observacoes_longas_continuam_na_pagina_seguinte_sem_titulo_sozinho()
    {
        string longo = string.Concat(Enumerable.Range(1, 60).Select(i => $"<p>Parágrafo {i}: <b>serviço</b> conferido com o encarregado da contratada, sem pendências nesta visita.</p>"))
                       + "<ol>" + string.Concat(Enumerable.Range(1, 12).Select(i => $"<li>Pendência {i}</li>")) + "</ol>";
        var plano = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados with { Observacoes = longo });
        var fichas = plano.Paginas.Where(p => p.DaFicha).ToList();
        Assert.True(fichas.Count >= 2);
        Assert.False(fichas[0].ContinuacaoDaFicha);
        Assert.True(fichas[1].ContinuacaoDaFicha);
        Assert.Contains(DesenhoRelatorio.Pagina(plano, fichas[1], false).OfType<TextoDesenho>().SelectMany(t => t.Linhas), t => t == "EMEF Alfa · continuação");
        foreach (var p in fichas)
        {
            var b = p.Ficha!;
            Assert.All(b, x => Assert.True(x.Y >= GradeRelatorio.MargemDeCima - 0.01 && x.Base <= GradeRelatorio.FimDoConteudo + 0.01, $"bloco fora da pagina {p.Numero}"));
            for (int i = 1; i < b.Count; i++)
            {
                Assert.True(b[i].Y >= b[i - 1].Base - 0.01, $"blocos encavalados na página {p.Numero}");
            }

            Assert.IsNotType<SecaoDaFicha>(b[^1]); // titulo de secao nunca sozinho no pe
            Assert.IsNotType<CabecalhoDosItens>(b[^1]);
        }

        // nenhum paragrafo perdido e a numeracao continua de uma pagina para a outra
        var linhas = fichas.SelectMany(p => p.Ficha!).OfType<LinhaDaFicha>().ToList();
        Assert.Equal(60 + 12 + 1, linhas.Select(l => l.Paragrafo).Distinct().Count()); // o texto longo e o objeto
        Assert.Equal(Enumerable.Range(1, 12).Select(i => i + "."), linhas.Where(l => l.Marcador.EndsWith('.')).Select(l => l.Marcador));
    }

    [Fact]
    public void Tabela_de_itens_traz_nome_local_periodo_e_descricao()
    {
        var plano = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados);
        var itens = plano.Paginas[0].Ficha!.OfType<ItemDaFicha>().ToList();
        Assert.Equal(2, itens.Count);
        Assert.Equal(["Instalação de equipamentos"], itens[0].LinhasDoNome);
        Assert.Equal(["Sala multiuso"], itens[0].LinhasDoLocal);
        Assert.Equal("03/11/2026 a 21/11/2026", string.Join(" ", itens[0].LinhasDoPeriodo));
        Assert.Empty(itens[1].LinhasDoLocal);
        Assert.Empty(itens[1].LinhasDoPeriodo);
        Assert.Equal("a partir de 03/11/2026", FichaRelatorio.Periodo(Equipamentos with { Fim = null }));
        Assert.Equal("até 21/11/2026", FichaRelatorio.Periodo(Equipamentos with { Inicio = null }));
    }

    [Fact]
    public void Coluna_da_tabela_de_itens_sem_nenhum_dado_nao_aparece()
    {
        // Com local e periodo em algum item, as quatro colunas.
        var com = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados);
        var cab = com.Paginas[0].Ficha!.OfType<CabecalhoDosItens>().Single();
        Assert.True(cab.Colunas.ComLocal && cab.Colunas.ComPeriodo);
        Assert.Contains("PERÍODO", TodoTexto(com));

        // Nenhum item com periodo: o rotulo PERÍODO some e o nome ganha a largura.
        var semPeriodo = Dados with { Itens = [new ItemRelatorio("Lona") { Local = "Externo" }] };
        var plano = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, semPeriodo);
        var k = plano.Paginas[0].Ficha!.OfType<CabecalhoDosItens>().Single().Colunas;
        Assert.True(k.ComLocal);
        Assert.False(k.ComPeriodo);
        var texto = TodoTexto(plano).ToList();
        Assert.DoesNotContain("PERÍODO", texto);
        Assert.Contains("LOCAL", texto);
        Assert.Contains("Externo", texto);
        Assert.True(k.Item.Largura > com.Paginas[0].Ficha!.OfType<CabecalhoDosItens>().Single().Colunas.Item.Largura);

        // Nem local nem periodo: so Nº e ITEM, e o nome usa a linha toda.
        var so = Dados with { Itens = [new ItemRelatorio("Lona"), new ItemRelatorio("Pintura") { Descricao = "Duas demãos." }] };
        plano = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, so);
        texto = TodoTexto(plano).ToList();
        Assert.DoesNotContain("PERÍODO", texto);
        Assert.DoesNotContain("LOCAL", texto);
        Assert.Contains("ITEM", texto);
        Assert.Contains("Duas demãos.", texto);
        k = plano.Paginas[0].Ficha!.OfType<CabecalhoDosItens>().Single().Colunas;
        Assert.Equal(GradeRelatorio.Largura, k.Item.X + k.Item.Largura, 3);

        // So periodo: some LOCAL. As colunas nunca passam da largura util nem se encavalam.
        foreach (var (local, periodo) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            var c = new ColunasDosItens(local, periodo);
            double fim = c.Item.X + c.Item.Largura;
            if (local)
            {
                Assert.True(c.Local.X >= fim);
                fim = c.Local.X + c.Local.Largura;
            }

            if (periodo)
            {
                Assert.True(c.Periodo.X >= fim);
                fim = c.Periodo.X + c.Periodo.Largura;
            }

            Assert.True(fim <= GradeRelatorio.Largura + 0.01);
        }
    }

    [Fact]
    public void Modelo_simples_continua_com_cabecalho_completo_e_ficha_nao_tem_limite_de_450()
    {
        string grande = "<p>" + new string('a', 20) + string.Concat(Enumerable.Repeat(" palavra", 80)) + "</p>";
        var ficha = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha }, Dados with { Observacoes = grande, Descricao = TextoRico.Plano(grande) });
        Assert.True(ficha.PodeGerar);
        var simples = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio(), Dados with { Observacoes = grande, Descricao = TextoRico.Plano(grande) });
        Assert.False(simples.PodeGerar); // no Fotografico, o limite de 450 continua
        var ok = PaginadorRelatorio.Paginar([Foto(1)], new OpcoesRelatorio(), Dados with { Observacoes = "", Descricao = "Visita" });
        Assert.False(ok.Paginas[0].DaFicha);
        Assert.Contains("UNIDADE EDUCACIONAL", TodoTexto(ok));
    }

    // ---------------- Faixas de item ----------------

    [Fact]
    public void Faixa_de_item_abre_cada_grupo_numa_linha_nova_e_o_nome_nao_se_repete()
    {
        var fotos = new List<FotoRelatorio> { Foto(1, "a", Equipamentos), Foto(2, "b", Equipamentos), Foto(3, "c", Equipamentos), Foto(4, "d", Cobertura), Foto(5, "e"), Foto(6, "f", Cobertura) };
        var plano = PaginadorRelatorio.Paginar(fotos, new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FaixaDeItem = true, FotosPorPagina = 8 }, Dados);
        var paginas = plano.Paginas.Where(p => !p.DaFicha).ToList();
        var faixas = paginas.SelectMany(p => p.FaixasOuVazio).ToList();
        Assert.Equal(["Instalação de equipamentos", "Cobertura metálica", "Cobertura metálica"], faixas.Select(f => f.Nome));
        Assert.Equal("Sala multiuso", faixas[0].Local);
        var todas = paginas.SelectMany(p => p.Fotos).ToList();
        Assert.All(todas, f => Assert.Empty(f.LinhasDoItemOuVazio));
        Assert.Equal(0, todas.Single(f => f.Numero == 4).Coluna); // grupo novo comeca numa linha nova
        Assert.Equal(0, todas.Single(f => f.Numero == 5).Coluna); // foto sem item tambem
        foreach (var p in paginas)
        {
            foreach (var faixa in p.FaixasOuVazio)
            {
                Assert.DoesNotContain(p.Fotos, f => f.Espaco.Y < faixa.Espaco.Base && f.Espaco.Base > faixa.Espaco.Y); // faixa nao encosta em foto
            }

            RelatorioTests.ConferirPagina(plano, p);
        }

        // sem a faixa (ou no modelo simples), nada de faixa
        Assert.All(PaginadorRelatorio.Paginar(fotos, new OpcoesRelatorio { FaixaDeItem = true, FotosPorPagina = 8 }, Dados).Paginas, p => Assert.Empty(p.FaixasOuVazio));
    }

    [Fact]
    public void Grupo_que_passa_de_pagina_continua_com_faixa_curta()
    {
        var fotos = Enumerable.Range(1, 7).Select(i => Foto(i, $"s{i}", Equipamentos)).ToList();
        var plano = PaginadorRelatorio.Paginar(fotos, new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FaixaDeItem = true, FotosPorPagina = 4 }, Dados);
        var paginas = plano.Paginas.Where(p => !p.DaFicha).ToList();
        Assert.True(paginas.Count >= 2);
        Assert.False(paginas[0].FaixasOuVazio.Single().Continuacao);
        Assert.True(paginas[1].FaixasOuVazio.Single().Continuacao);
        Assert.Empty(paginas[1].FaixasOuVazio.Single().LinhasDaDescricao);
        Assert.Contains(DesenhoRelatorio.Pagina(plano, paginas[1], false).OfType<TextoDesenho>().SelectMany(t => t.Linhas), t => t == "Instalação de equipamentos (continuação)");
        Assert.Equal(7, plano.TotalDeFotos);
    }

    // ---------------- Ordenacoes ----------------

    private sealed record F(string Nome, int Largura, int Altura, string? Item, string Legenda);

    [Fact]
    public void Ordenacoes_sao_estaveis_e_se_combinam()
    {
        var fotos = new List<F>
        {
            new("1", 4, 3, "i1", "a"), new("2", 3, 4, "i2", "b"), new("3", 4, 3, null, "Fachada"), new("4", 3, 4, "i1", "c"),
            new("5", 1, 1, "i2", "d"), new("6", 3, 4, null, " fachada "), new("7", 4, 3, null, ""),
        };
        var emPe = OrdemDasFotos.EmPePrimeiro(fotos, f => (f.Largura, f.Altura));
        Assert.Equal(["2", "4", "6", "1", "3", "5", "7"], emPe.Select(f => f.Nome)); // quadrada fica com as deitadas
        string Chave(F f) => OrdemDasFotos.ChaveDoGrupo(f.Item, f.Legenda);
        Assert.Equal(Chave(fotos[2]), Chave(fotos[5])); // mesma legenda, sem diferenca de caixa e espacos
        var grupos = OrdemDasFotos.Grupos(emPe, Chave);
        Assert.Equal(["item:i2", "item:i1", Chave(fotos[2]), "legenda:"], grupos);
        var porGrupo = OrdemDasFotos.PorGrupos(emPe, Chave, ["item:i1", "item:i2"]);
        Assert.Equal(["4", "1", "2", "5", "6", "3", "7"], porGrupo.Select(f => f.Nome)); // dentro do item, as em pe na frente
        var deitadas = OrdemDasFotos.DeitadasPrimeiro(porGrupo, f => (f.Largura, f.Altura));
        Assert.Equal(["1", "5", "3", "7", "4", "2", "6"], deitadas.Select(f => f.Nome));
    }

    // ---------------- Peso e estresse ----------------

    [Fact]
    public void Peso_500_fotos_com_itens_faixas_e_ficha_longa()
    {
        var itens = Enumerable.Range(1, 30).Select(i => new ItemRelatorio($"Item {i}") { Local = i % 2 == 0 ? $"Bloco {i}" : "", Descricao = string.Concat(Enumerable.Repeat("serviço conferido ", i % 7)) }).ToList();
        var fotos = Enumerable.Range(1, 500).Select(i => new FotoRelatorio($"f{i}.jpg", i % 3 == 0 ? 3000 : 4000, i % 3 == 0 ? 4000 : 3000) { Legenda = i % 5 == 0 ? "" : $"Legenda {i}", Item = i % 4 == 0 ? null : itens[i * 7 % 30] }).ToList();
        string obs = string.Concat(Enumerable.Range(1, 40).Select(i => $"<p>Observação {i} com <b>negrito</b> e <i>itálico</i>.</p>"));
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        foreach (bool faixa in new[] { false, true })
        {
            foreach (int porPagina in OpcoesRelatorio.Capacidades)
            {
                var plano = PaginadorRelatorio.Paginar(fotos, new OpcoesRelatorio { Tipo = TipoRelatorio.Ficha, FaixaDeItem = faixa, FotosPorPagina = porPagina, Assinaturas = true }, Dados with { Observacoes = obs, Itens = itens });
                Assert.True(plano.PodeGerar, string.Join(" ", plano.Avisos.Select(a => a.Mensagem)));
                Assert.Equal(500, plano.TotalDeFotos);
                foreach (var p in plano.Paginas)
                {
                    _ = DesenhoRelatorio.Pagina(plano, p, temLogo: true);
                }
            }
        }

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(20), $"Demorou {relogio.Elapsed}");
    }

    [Fact]
    public void Estresse_fichas_e_faixas_aleatorias_nunca_quebram()
    {
        var sorte = new Random(1127);
        string[] palavras = ["piso", "EXECUÇÃO", "da", "sala", "cobertura", "telhas", "WWWWMMMM", "SuperPalavraSemEspaçoQueNãoCabeNaLinhaDaFicha", "😀"];
        string Texto(int max) => string.Join(" ", Enumerable.Range(0, sorte.Next(max)).Select(_ => palavras[sorte.Next(palavras.Length)]));
        int rodadas = Environment.GetEnvironmentVariable("SPOBRAS_ESTRESSE") == "1" ? 2000 : 250;
        for (int r = 0; r < rodadas; r++)
        {
            var itens = Enumerable.Range(0, sorte.Next(6)).Select(i => new ItemRelatorio(Texto(6)) { Local = Texto(3), Descricao = Texto(40), Inicio = sorte.Next(2) == 0 ? null : new DateOnly(2026, 1, 1).AddDays(sorte.Next(300)) }).ToList();
            int n = sorte.Next(1, 25);
            var fotos = Enumerable.Range(1, n).Select(i => new FotoRelatorio($"f{i}.jpg", sorte.Next(500, 6000), sorte.Next(500, 6000))
            {
                Legenda = Texto(14), Descricao = Texto(40), Item = itens.Count == 0 || sorte.Next(3) == 0 ? null : itens[sorte.Next(itens.Count)],
            }).ToList();
            string obs = string.Concat(Enumerable.Range(0, sorte.Next(30)).Select(_ => sorte.Next(3) switch
            {
                0 => $"<p>{Texto(50)}</p>",
                1 => $"<ul><li><b>{Texto(10)}</b> {Texto(20)}</li></ul>",
                _ => $"<ol><li><span class=\"t-maior\">{Texto(10)}</span></li><li><i>{Texto(10)}</i></li></ol>",
            }));
            var dados = Dados with
            {
                Unidade = Texto(30), Contratada = Texto(25), Objeto = Texto(60), Observacoes = obs, Itens = itens,
                Abertura = sorte.Next(2) == 0 ? null : new FotoRelatorio("placa.jpg", sorte.Next(500, 6000), sorte.Next(500, 6000)), LegendaDaAbertura = Texto(8),
            };
            var opcoes = new OpcoesRelatorio
            {
                Tipo = sorte.Next(4) == 0 ? TipoRelatorio.Fotografico : TipoRelatorio.Ficha, FaixaDeItem = sorte.Next(2) == 0, ItemNaFoto = sorte.Next(4) != 0,
                FotosPorPagina = OpcoesRelatorio.Capacidades[sorte.Next(5)], Modo = sorte.Next(2) == 0 ? ModoLegenda.LegendaCurta : ModoLegenda.DescricaoServico,
                Assinaturas = sorte.Next(3) == 0,
            };
            var plano = PaginadorRelatorio.Paginar(fotos, opcoes, dados);
            if (!plano.PodeGerar)
            {
                continue; // cabecalho do modelo simples grande demais: o app avisa
            }

            Assert.Equal(n, plano.TotalDeFotos);
            Assert.Equal(Enumerable.Range(1, plano.Paginas.Count), plano.Paginas.Select(p => p.Numero));
            foreach (var p in plano.Paginas)
            {
                if (p.DaFicha)
                {
                    Assert.All(p.Ficha!, b => Assert.True(b.Y >= GradeRelatorio.MargemDeCima - 0.01 && (b.Base <= GradeRelatorio.FimDoConteudo + 0.01 || p.Ficha!.Count == 1 || b is EscolaDaFicha or DadosDaFicha), $"rodada {r}: bloco fora da página"));
                }
                else
                {
                    RelatorioTests.ConferirPagina(plano, p, $"rodada {r}:");
                    foreach (var faixa in p.FaixasOuVazio)
                    {
                        Assert.True(faixa.Espaco.Base <= GradeRelatorio.FimDoConteudo + 0.01, $"rodada {r}: faixa no rodapé");
                    }
                }

                var desenho = DesenhoRelatorio.Pagina(plano, p, temLogo: sorte.Next(2) == 0);
                Assert.DoesNotContain(desenho.OfType<TextoDesenho>().SelectMany(t => t.Linhas), l => l.Contains("😀", StringComparison.Ordinal));
            }
        }
    }
}
