using System.Globalization;

namespace Spobras.Core.Relatorio;

/// <summary>
/// Distribui as fotos nas paginas A4, como no modelo aprovado em 17/11/2026:
/// - todas as fotos no mesmo quadro, alinhadas em linhas e colunas, inteiras e centralizadas;
/// - embaixo do quadro, so o que estiver preenchido: a legenda (com espaco de pelo menos 2 linhas quando alguma foto
///   tem legenda), a linha do item (nome e local) e a descricao; sem texto nenhum no relatorio, nao reserva espaco;
/// - no modelo com ficha, a ficha vem antes e as paginas de fotos levam so o cabecalho curto; com a faixa de item,
///   fotos seguidas do mesmo item abrem com uma faixa e comecam numa linha nova;
/// - com os limites de 100 (legenda) e 300 caracteres (descricao), o texto sempre cabe: nao existe continuacao;
/// - o cabecalho completo em todas as paginas (pedido em 18/11/2026);
/// - as assinaturas ficam na pagina da ultima foto, nunca sozinhas numa pagina: se a ultima pagina estiver cheia,
///   todas as fotos do relatorio diminuem um pouco (igual em todas), e as paginas continuam cheias.
/// </summary>
public static class PaginadorRelatorio
{
    /// <summary>Quadro deitado 4:3 no maximo: com 1, 2 ou 4 por pagina as fotos nao viram faixas altas e vazias.</summary>
    private const double ProporcaoMaxima = 0.75;

    /// <summary>Para as assinaturas caberem numa pagina unica, o quadro diminui no maximo ate 75% do normal.</summary>
    private const double MenorEncolhimento = 0.75;

    private sealed record Textos(IReadOnlyList<string> Legenda, IReadOnlyList<string> Item, IReadOnlyList<string> Descricao);

    /// <summary>Uma linha de fotos: as fotos (indices) e, se abre um grupo do mesmo item, a faixa.</summary>
    private sealed record Linha(IReadOnlyList<int> Fotos, ItemRelatorio? Faixa, bool PrimeiraDoGrupo);

    public static PlanoRelatorio Paginar(IReadOnlyList<FotoRelatorio> fotos, OpcoesRelatorio opcoes, DadosRelatorio? dados = null)
    {
        var avisos = new List<Aviso>();
        dados ??= new DadosRelatorio();
        var cabecalho = CabecalhoRelatorio.Montar(dados);
        PlanoRelatorio Vazio() => new([], avisos, opcoes, dados, cabecalho);

        if (fotos.Count == 0)
        {
            avisos.Add(Aviso.Impede("Escolha pelo menos uma foto."));
            return Vazio();
        }

        if (!OpcoesRelatorio.Capacidades.Contains(opcoes.FotosPorPagina))
        {
            avisos.Add(Aviso.Impede("Fotos por página deve ser 1, 2, 4, 6 ou 8."));
            return Vazio();
        }

        bool comDescricao = opcoes.ModoEfetivo == ModoLegenda.DescricaoServico;
        for (int i = 0; i < fotos.Count; i++)
        {
            int legenda = fotos[i].Legenda.Trim().Length, descricao = fotos[i].Descricao.Trim().Length;
            if (legenda > OpcoesRelatorio.MaximoDaLegenda)
            {
                avisos.Add(Aviso.Impede($"{Rotulo(i + 1, fotos.Count)}: a legenda tem {legenda} caracteres; o limite é {OpcoesRelatorio.MaximoDaLegenda}. Encurte para gerar."));
            }

            if (comDescricao && descricao > OpcoesRelatorio.MaximoDaDescricao)
            {
                avisos.Add(Aviso.Impede($"{Rotulo(i + 1, fotos.Count)}: a descrição do serviço tem {descricao} caracteres; o limite é {OpcoesRelatorio.MaximoDaDescricao}. Encurte para gerar."));
            }
        }

        if (OpcoesRelatorio.MaximoDoTexto(opcoes.Tipo) is { } maximo && CabecalhoRelatorio.CaracteresDaDescricao(dados) is var caracteres && caracteres > maximo)
        {
            avisos.Add(Aviso.Impede($"A descrição do relatório tem {caracteres} caracteres; o limite é {maximo}. Encurte para gerar."));
        }

        if (dados.Inicio is { } inicio && dados.Data is { } fimDoPeriodo && inicio > fimDoPeriodo)
        {
            avisos.Add(Aviso.Impede("O início do período é depois do fim. Confira as datas De e Até."));
        }
        else if (dados.Inicio is not null && dados.Data is null)
        {
            avisos.Add(Aviso.Impede("Falta a data final do período (Até)."));
        }

        if (avisos.Count > 0)
        {
            return Vazio();
        }

        bool simplificado = opcoes.Tipo == TipoRelatorio.Simplificado;
        int capacidade = opcoes.Capacidade;
        int colunas = capacidade <= 2 ? 1 : 2;
        int faixasPorPagina = capacidade / colunas;
        double largura = GradeRelatorio.LarguraDoQuadro(colunas);
        bool ficha = opcoes.Tipo == TipoRelatorio.Ficha;
        bool comFaixa = ficha && opcoes.FaixaDeItem;
        bool itemNaFoto = opcoes.ItemNaFoto && !comFaixa;
        double topoDasFotos = ficha ? CabecalhoCurto.TopoDoConteudo : cabecalho.TopoDasFotos;

        // Texto como sai no papel: um paragrafo so por campo e sem simbolos que a fonte nao tem (avisados abaixo).
        var semDesenho = new List<(int Foto, string Simbolos)>();
        var textos = fotos.Select((f, i) =>
        {
            var tirados = new List<string>();
            string legenda = TextoMedido.Limpar(f.Legenda, tirados);
            string descricao = comDescricao ? TextoMedido.Limpar(f.Descricao, tirados) : "";
            string item = itemNaFoto && f.Item is { } it ? it.LinhaDaFoto : "";
            if (tirados.Count > 0)
            {
                semDesenho.Add((i + 1, string.Join(" ", tirados.Distinct())));
            }

            return new Textos(
                legenda.Length == 0 ? [] : TextoMedido.Quebrar(legenda, largura, GradeRelatorio.LetraDaLegenda, negrito: true),
                item.Length == 0 ? [] : TextoMedido.Quebrar(item, largura, GradeRelatorio.LetraDaDescricao, negrito: false),
                descricao.Length == 0 ? [] : TextoMedido.Quebrar(descricao, largura, GradeRelatorio.LetraDaDescricao, negrito: false));
        }).ToList();

        // Linhas de fotos. Com a faixa de item, cada grupo de fotos seguidas do mesmo item comeca numa linha nova.
        var linhasDeFotos = new List<Linha>();
        for (int i = 0; i < fotos.Count;)
        {
            var grupo = fotos[i].Item;
            int fim = i;
            while (comFaixa && fim + 1 < fotos.Count && Equals(fotos[fim + 1].Item, grupo))
            {
                fim++;
            }

            if (!comFaixa)
            {
                fim = fotos.Count - 1;
            }

            for (int k = i; k <= fim; k += colunas)
            {
                var indices = Enumerable.Range(k, Math.Min(colunas, fim - k + 1)).ToList();
                linhasDeFotos.Add(new Linha(indices, comFaixa ? grupo : null, k == i));
            }

            i = fim + 1;
        }

        // Altura do texto de cada linha (o maior das fotos lado a lado) e a maior de todas.
        bool algumaLegenda = textos.Any(t => t.Legenda.Count > 0);
        var alturaDoTexto = linhasDeFotos.Select(l => AlturaDoTexto(l.Fotos.Select(i => textos[i]).ToList(), algumaLegenda)).ToList();
        double maiorTexto = alturaDoTexto.Max();
        double Quadro(double topo, int faixas) =>
            Math.Min((GradeRelatorio.FimDoConteudo - topo - faixas * maiorTexto - (faixas - 1) * GradeRelatorio.EspacoEntreLinhas) / faixas, largura * ProporcaoMaxima);

        // O quadro e o mesmo em todo o relatorio: o que cabe numa pagina com o maior texto. No Simplificado, a
        // primeira pagina (com o cabecalho) tem o seu e as outras (sem cabecalho, a partir da margem) o delas.
        double quadro = Quadro(topoDasFotos, faixasPorPagina);
        var layout = new Layout(topoDasFotos, faixasPorPagina, quadro, topoDasFotos, faixasPorPagina, quadro);
        if (simplificado)
        {
            int naPrimeira = opcoes.NaPrimeira / colunas;
            double q2 = Quadro(GradeRelatorio.MargemDeCima, faixasPorPagina);
            double q1 = naPrimeira > 0 ? Quadro(cabecalho.TopoDasFotos, naPrimeira) : q2;
            if (naPrimeira > 0 && q1 < MenorQuadroNaPrimeira)
            {
                int cabem = OpcoesRelatorio.CapacidadesNaPrimeira.Where(n => n > 0 && Quadro(cabecalho.TopoDasFotos, n / colunas) >= MenorQuadroNaPrimeira).DefaultIfEmpty(0).Max();
                avisos.Add(Aviso.Impede(cabem > 0
                    ? $"Com esta descrição, não cabem {opcoes.NaPrimeira} fotos na primeira página. Escolha {cabem} ou menos."
                    : $"Com esta descrição, não cabem fotos na primeira página. Escolha “Nenhuma” em fotos na 1ª página ou encurte a descrição."));
                return Vazio();
            }

            layout = new Layout(cabecalho.TopoDasFotos, naPrimeira, q1, GradeRelatorio.MargemDeCima, faixasPorPagina, q2);
            quadro = q2;
        }

        if (quadro < GradeRelatorio.MenorQuadro)
        {
            avisos.Add(Aviso.Impede("O cabeçalho ficou grande demais e não sobra espaço para as fotos. Encurte a descrição ou o objeto do relatório."));
            return Vazio();
        }

        List<PaginaRelatorio> Paginas(bool mover) => Montar(fotos, textos, linhasDeFotos, alturaDoTexto, colunas, layout, algumaLegenda, mover);

        // Encolher o quadro da pagina: todas as fotos iguais (no Simplificado, as da primeira ou as das outras).
        void Encolher(int pagina, double novo) => layout = !simplificado ? layout with { Quadro1 = novo, Quadro2 = novo }
            : pagina == 0 ? layout with { Quadro1 = novo } : layout with { Quadro2 = novo };

        var paginas = Paginas(false);
        if (opcoes.Assinaturas && !CabemAssinaturas(paginas[^1]))
        {
            // Todas as fotos diminuem so o necessario (o mesmo quadro em todas as paginas). So se precisassem ficar
            // pequenas demais, a ultima linha de fotos desce junto com as assinaturas.
            int ultimaPagina = paginas.Count - 1;
            double quadroDaUltima = layout.Do(ultimaPagina).Quadro;
            int faixasNaUltima = paginas[^1].Fotos.Select(f => f.Faixa).Distinct().Count();
            double falta = paginas[^1].BaseDasFotos + GradeRelatorio.BlocoDasAssinaturas - GradeRelatorio.FimDoConteudo;
            double menor = Math.Floor((quadroDaUltima - falta / faixasNaUltima - 0.5) * 100) / 100;
            if (menor >= Math.Max(GradeRelatorio.MenorQuadro, quadroDaUltima * MenorEncolhimento))
            {
                Encolher(ultimaPagina, menor);
                paginas = Paginas(false);
                avisos.Add(Aviso.Info("As fotos ficaram um pouco menores para as assinaturas caberem na página da última foto."));
            }
            else
            {
                bool mover = faixasNaUltima > 1 || paginas.Count > 1;
                if (mover)
                {
                    paginas = Paginas(true);
                }

                // Cabecalho muito grande: ainda falta espaco. As fotos diminuem o que for preciso, ate o menor quadro.
                if (!CabemAssinaturas(paginas[^1]))
                {
                    int ultima2 = paginas.Count - 1;
                    double quadro2 = layout.Do(ultima2).Quadro;
                    int faixas = paginas[^1].Fotos.Select(f => f.Faixa).Distinct().Count();
                    double falta2 = paginas[^1].BaseDasFotos + GradeRelatorio.BlocoDasAssinaturas - GradeRelatorio.FimDoConteudo;
                    double menor2 = Math.Floor((quadro2 - falta2 / Math.Max(1, faixas) - 0.5) * 100) / 100;
                    if (menor2 < GradeRelatorio.MenorQuadro)
                    {
                        avisos.Add(Aviso.Impede("O cabeçalho ficou grande demais para caber junto das fotos e das assinaturas. Encurte a descrição ou o objeto do relatório."));
                        return Vazio();
                    }

                    Encolher(ultima2, menor2);
                    paginas = Paginas(mover);
                }

                avisos.Add(Aviso.Info(mover
                    ? "A última linha de fotos foi para a página seguinte, junto com as assinaturas."
                    : "As fotos ficaram menores para as assinaturas caberem na página da última foto."));
            }
        }

        if (opcoes.Assinaturas)
        {
            var ultima = paginas[^1];
            var espaco = new Area(GradeRelatorio.MargemLateral, GradeRelatorio.FimDoConteudo - GradeRelatorio.AlturaDasAssinaturas,
                GradeRelatorio.Largura, GradeRelatorio.AlturaDasAssinaturas);
            paginas[^1] = ultima with { Assinaturas = new BlocoAssinaturas(espaco) };
            if (!CabemAssinaturas(ultima))
            {
                // Nao deveria acontecer (cada caso acima foi medido); se acontecer, nao gera nada torto.
                avisos.Add(Aviso.Impede("As assinaturas não couberam na página da última foto. Diminua as fotos por página."));
            }
        }

        // No Relatorio Fotografico a descricao se repete em todas as paginas: se ela come muito das fotos, sugere o
        // Simplificado (que a mostra so na primeira).
        if (opcoes.Tipo == TipoRelatorio.Fotografico && cabecalho.Campos.FirstOrDefault(c => c.Rico) is { } descricaoGeral)
        {
            double sem = Quadro(topoDasFotos - descricaoGeral.Altura, faixasPorPagina);
            if (layout.Quadro2 < sem * 0.85)
            {
                avisos.Add(Aviso.Conferir("A descrição se repete em todas as páginas e deixou as fotos bem menores. No Relatório Simplificado ela sai só na primeira página."));
            }
        }

        avisos.AddRange(FaltaTexto(fotos, comDescricao));
        foreach (var (foto, simbolos) in semDesenho.Take(5))
        {
            avisos.Add(Aviso.Conferir($"{Rotulo(foto, fotos.Count)}: {simbolos} não existe(m) na fonte do relatório e foi(ram) tirado(s) do texto (emoji ou letra de outro alfabeto)."));
        }

        if (semDesenho.Count > 5)
        {
            avisos.Add(Aviso.Conferir($"Mais {semDesenho.Count - 5} fotos tinham símbolos que a fonte do relatório não tem; eles foram tirados do texto."));
        }

        if (ficha)
        {
            // A ficha vem antes das fotos; as paginas sao numeradas na ordem.
            var daFicha = FichaRelatorio.Montar(dados);
            var todas = new List<PaginaRelatorio>();
            for (int i = 0; i < daFicha.Count; i++)
            {
                todas.Add(new PaginaRelatorio(i + 1, [], null, 0, Ficha: daFicha[i], ContinuacaoDaFicha: i > 0));
            }

            todas.AddRange(paginas.Select((p, i) => p with { Numero = daFicha.Count + i + 1 }));
            paginas = todas;
        }

        return new PlanoRelatorio(paginas, avisos, opcoes, dados, cabecalho);
    }

    /// <summary>Foto sem legenda (ou sem descricao, no modo com descricao) nao impede gerar, mas vale conferir.</summary>
    public static IEnumerable<Aviso> FaltaTexto(IReadOnlyList<FotoRelatorio> fotos, bool comDescricao)
    {
        static string Lista(List<int> numeros, int total)
        {
            var nomes = numeros.Take(6).Select(n => n.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(2, total.ToString(CultureInfo.InvariantCulture).Length), '0')).ToList();
            string texto = nomes.Count == 1 ? nomes[0] : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];
            return numeros.Count > 6 ? string.Join(", ", nomes) + $" e mais {numeros.Count - 6}" : texto;
        }

        var semLegenda = fotos.Select((f, i) => (f, i)).Where(x => x.f.Legenda.Trim().Length == 0).Select(x => x.i + 1).ToList();
        if (semLegenda.Count > 0)
        {
            yield return Aviso.Conferir(semLegenda.Count == 1 ? $"A foto {Lista(semLegenda, fotos.Count)} está sem legenda." : $"{semLegenda.Count} fotos estão sem legenda: {Lista(semLegenda, fotos.Count)}.");
        }

        if (comDescricao)
        {
            var semDescricao = fotos.Select((f, i) => (f, i)).Where(x => x.f.Descricao.Trim().Length == 0).Select(x => x.i + 1).ToList();
            if (semDescricao.Count > 0)
            {
                yield return Aviso.Conferir(semDescricao.Count == 1 ? $"A foto {Lista(semDescricao, fotos.Count)} está sem descrição do serviço." : $"{semDescricao.Count} fotos estão sem descrição do serviço: {Lista(semDescricao, fotos.Count)}.");
            }
        }
    }

    private static bool CabemAssinaturas(PaginaRelatorio pagina) =>
        pagina.BaseDasFotos + GradeRelatorio.BlocoDasAssinaturas <= GradeRelatorio.FimDoConteudo + 0.01;

    private const double LinhaDaLegenda = GradeRelatorio.LetraDaLegenda * GradeRelatorio.AlturaDaLinhaDaLegenda;
    private const double LinhaDaDescricao = GradeRelatorio.LetraDaDescricao * GradeRelatorio.AlturaDaLinhaDaDescricao;

    /// <summary>Legenda e linha do item, uma embaixo da outra.</summary>
    private static double Cabeca(Textos t) => t.Legenda.Count * LinhaDaLegenda + t.Item.Count * LinhaDaDescricao;

    /// <summary>Altura da legenda e do item da linha: o maior das fotos; pelo menos 2 linhas de legenda se alguma foto tiver legenda.</summary>
    private static double CabecaDaLinha(IReadOnlyList<Textos> t, bool algumaLegenda) =>
        Math.Max(t.Max(Cabeca), algumaLegenda ? GradeRelatorio.LinhasMinimasDaLegenda * LinhaDaLegenda : 0);

    private static double AlturaDaDescricao(int linhas) =>
        linhas == 0 ? 0 : GradeRelatorio.RespiroDaDescricao + linhas * LinhaDaDescricao;

    /// <summary>Texto da linha de fotos; zero quando nenhuma foto da linha tem texto (e nenhuma do relatorio tem legenda).</summary>
    private static double AlturaDoTexto(IReadOnlyList<Textos> t, bool algumaLegenda)
    {
        double texto = CabecaDaLinha(t, algumaLegenda) + t.Max(x => AlturaDaDescricao(x.Descricao.Count));
        return texto > 0 ? GradeRelatorio.RespiroDaLegenda + texto : 0;
    }

    /// <summary>Faixa de item: nome (e local) numa linha; a descricao embaixo, so na primeira pagina do grupo.</summary>
    private const double RespiroDaFaixa = 1.4 * GradeRelatorio.Mm, DepoisDaFaixa = 2.5 * GradeRelatorio.Mm, LetraDaFaixa = 10.5;

    public static IReadOnlyList<string> LinhasDaFaixa(ItemRelatorio item) =>
        TextoMedido.Limpar(item.Descricao).Trim() is { Length: > 0 } d ? TextoMedido.Quebrar(d, GradeRelatorio.Largura - 6 * GradeRelatorio.Mm, GradeRelatorio.LetraDaDescricao, false) : [];

    private static double AlturaDaFaixa(ItemRelatorio item, bool continuacao)
    {
        int linhas = continuacao ? 0 : LinhasDaFaixa(item).Count;
        return RespiroDaFaixa + LetraDaFaixa * 1.25 + (linhas > 0 ? 0.8 * GradeRelatorio.Mm + linhas * LinhaDaDescricao : 0) + RespiroDaFaixa;
    }

    /// <summary>Menor quadro das fotos da primeira pagina do Simplificado (abaixo disso, pede menos fotos nela).</summary>
    private const double MenorQuadroNaPrimeira = 40 * GradeRelatorio.Mm;

    /// <summary>
    /// Onde as fotos comecam, quantas linhas cabem e o tamanho do quadro: na primeira pagina (1) e nas outras (2).
    /// Iguais, menos no Simplificado (a primeira tem o cabecalho; as outras, nao). Zero linhas: pagina sem fotos.
    /// </summary>
    private sealed record Layout(double Topo1, int Faixas1, double Quadro1, double Topo2, int Faixas2, double Quadro2)
    {
        public (double Topo, int Faixas, double Quadro) Do(int pagina) => pagina == 0 ? (Topo1, Faixas1, Quadro1) : (Topo2, Faixas2, Quadro2);
    }

    private static List<PaginaRelatorio> Montar(
        IReadOnlyList<FotoRelatorio> fotos, List<Textos> textos, List<Linha> linhas, List<double> alturaDoTexto, int colunas, Layout layout,
        bool algumaLegenda, bool moverUltimaFaixa)
    {
        var paginas = new List<PaginaRelatorio>();
        var naPagina = new List<FotoNaPagina>();
        var faixas = new List<FaixaNaPagina>();
        double largura = GradeRelatorio.LarguraDoQuadro(colunas);
        int totalDeFaixas = linhas.Count;
        var (topo, faixasPorPagina, quadro) = layout.Do(0);
        double y = topo;
        int faixasNaPagina = 0;

        void Fechar()
        {
            paginas.Add(new PaginaRelatorio(paginas.Count + 1, [.. naPagina], null, topo, faixas.Count > 0 ? [.. faixas] : null));
            naPagina.Clear();
            faixas.Clear();
            faixasNaPagina = 0;
            (topo, faixasPorPagina, quadro) = layout.Do(paginas.Count);
            y = topo;
        }

        // Pagina sem fotos (a primeira do Simplificado, so com o cabecalho e a descricao).
        while (faixasPorPagina == 0 && paginas.Count < 2)
        {
            Fechar();
        }

        for (int faixa = 0; faixa < totalDeFaixas; faixa++)
        {
            var linha = linhas[faixa];
            double altura = quadro + alturaDoTexto[faixa];
            double alturaDaFaixa = linha.Faixa is { } it && linha.PrimeiraDoGrupo ? AlturaDaFaixa(it, false) + DepoisDaFaixa : 0;
            bool ultimaQueDesce = moverUltimaFaixa && faixa == totalDeFaixas - 1;
            if (faixasNaPagina > 0 && (faixasNaPagina >= faixasPorPagina || y + alturaDaFaixa + altura > GradeRelatorio.FimDoConteudo + 0.01 || ultimaQueDesce))
            {
                Fechar();
                altura = quadro + alturaDoTexto[faixa]; // o quadro da pagina nova (no Simplificado, muda da 1a para a 2a)
            }

            // Grupo que continua no alto de outra pagina: faixa curta com "(continuacao)".
            bool continua = linha.Faixa is not null && !linha.PrimeiraDoGrupo && naPagina.Count == 0;
            if (linha.Faixa is { } grupo && (linha.PrimeiraDoGrupo || continua))
            {
                double h = AlturaDaFaixa(grupo, continua);
                faixas.Add(new FaixaNaPagina(new Area(GradeRelatorio.MargemLateral, y, GradeRelatorio.Largura, h), TextoMedido.Limpar(grupo.Nome).Trim(),
                    TextoMedido.Limpar(grupo.Local).Trim(), continua ? [] : LinhasDaFaixa(grupo), continua));
                y += h + DepoisDaFaixa;
            }

            var daLinha = linha.Fotos.Select(i => textos[i]).ToList();
            double cabeca = CabecaDaLinha(daLinha, algumaLegenda);
            for (int c = 0; c < linha.Fotos.Count; c++)
            {
                int i = linha.Fotos[c];
                double x = GradeRelatorio.MargemLateral + GradeRelatorio.XDoQuadro(c, colunas);
                var caixa = new Area(x, y, largura, quadro);
                var t = textos[i];
                double yLegenda = y + quadro + (alturaDoTexto[faixa] > 0 ? GradeRelatorio.RespiroDaLegenda : 0);
                var legenda = new Area(x, yLegenda, largura, t.Legenda.Count * LinhaDaLegenda);
                var item = new Area(x, legenda.Base, largura, t.Item.Count * LinhaDaDescricao);
                var descricao = new Area(x, yLegenda + cabeca + (t.Descricao.Count > 0 ? GradeRelatorio.RespiroDaDescricao : 0), largura,
                    t.Descricao.Count * LinhaDaDescricao);

                // A foto encaixada por dentro da borda fina do quadro.
                var dentro = new Area(caixa.X + 0.5, caixa.Y + 0.5, caixa.Largura - 1, caixa.Altura - 1);
                naPagina.Add(new FotoNaPagina(fotos[i], i + 1, new Area(x, y, largura, altura), caixa,
                    Encaixar(fotos[i].Largura, fotos[i].Altura, dentro), legenda, t.Legenda, descricao, t.Descricao, c, colunas, faixa, item, t.Item));
            }

            y += altura + GradeRelatorio.EspacoEntreLinhas;
            faixasNaPagina++;
        }

        Fechar();
        return paginas;
    }

    /// <summary>"Foto 01", "Foto 02"... com a largura do maior numero.</summary>
    public static string Rotulo(int numero, int total) =>
        "Foto " + numero.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(2, total.ToString(CultureInfo.InvariantCulture).Length), '0');

    /// <summary>
    /// Maior tamanho que cabe na caixa mantendo a proporcao (sem cortar nem distorcer), centralizado.
    /// Com <paramref name="encostarEmbaixo"/>, a sobra de altura fica toda em cima.
    /// </summary>
    public static Area Encaixar(int largura, int altura, Area caixa, bool encostarEmbaixo = false)
    {
        if (largura <= 0 || altura <= 0)
        {
            return caixa;
        }

        double escala = Math.Min(caixa.Largura / largura, caixa.Altura / altura);
        double l = largura * escala, a = altura * escala;
        double y = encostarEmbaixo ? caixa.Base - a : caixa.Y + (caixa.Altura - a) / 2;
        return new Area(caixa.X + (caixa.Largura - l) / 2, y, l, a);
    }
}
