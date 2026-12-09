using System.Globalization;
using Spobras.Core.Nomes;

namespace Spobras.Core.Base;

/// <summary>Quais medicoes entram no historico: todas (pagas e em tramite), so as pagas ou so as em tramite.</summary>
public enum RecorteMedicoes
{
    Todas,
    Pagas,
    EmTramite,
}

/// <summary>Filtros do relatorio de medicoes. A contratada e obrigatoria (um relatorio por contratada).</summary>
public sealed record FiltroMedicoes
{
    public string Contratada { get; init; } = "";
    public IReadOnlyList<string> Escola { get; init; } = [];
    public IReadOnlyList<string> Portaria { get; init; } = [];
    public IReadOnlyList<string> Contrato { get; init; } = [];

    /// <summary>Status da medicao como aparece no relatorio ("Pago" no lugar de "PAGAMENTO EFETUADO").</summary>
    public IReadOnlyList<string> Status { get; init; } = [];

    /// <summary>Periodo da medicao: entra a que comeca (ou, sem inicio, termina) dentro dele.</summary>
    public DateOnly? De { get; init; }
    public DateOnly? Ate { get; init; }
    public RecorteMedicoes Recorte { get; init; } = RecorteMedicoes.Todas;
}

/// <summary>Uma linha do historico de medicoes.</summary>
public sealed record LinhaMedicao(
    string Portaria, string Contrato, string? Lote, string Escola, string Numero, DateOnly? Inicio, DateOnly? Fim, DateOnly? Protocolo,
    decimal Valor, decimal? Pago, string Status, DateOnly? Pagamento, bool Paga);

/// <summary>
/// Uma escola do quadro "Contratos" (obra = escola + contrato). Valor P0 = valor do empreendimento; Valor Total = contratado com
/// aditamento; Pago = valor pago da mestra; Saldo a pagar = Valor Total menos Pago; Em tramite = soma das medicoes nao pagas do recorte.
/// </summary>
public sealed record SituacaoObra(
    string Escola, string Portaria, string Contrato, string? Lote, decimal? Original, decimal? Aditivo, decimal? Contratado, decimal? Pago,
    decimal Tramite, DateOnly? DataOs, DateOnly? Termino, string? StatusContrato, string Prazo, bool Vencido)
{
    public decimal? Saldo => Contratado is { } c && Pago is { } p ? c - p : null;
    public decimal? PercentualAditado => RelatorioMedicoes.Percentual(Aditivo, Original);
}

/// <summary>Numeros de um contrato no recorte (soma das escolas dele) e, sem contrato, o total geral.</summary>
public sealed record ResumoMedicoes(
    string Contrato, string Portaria, string? Lote, int Escolas, decimal Original, decimal Aditivo, decimal Contratado, decimal Pago,
    decimal Tramite)
{
    public decimal Saldo => Contratado - Pago;
    public decimal? PercentualAditado => RelatorioMedicoes.Percentual(Aditivo, Original);
    public decimal? PercentualPago => RelatorioMedicoes.Percentual(Pago, Contratado);
}

/// <summary>Um campo da identificacao do PDF (rotulo e valor).</summary>
public sealed record CampoIdentificacao(string Rotulo, string Valor);

/// <summary>
/// Relatorio de medicoes de uma contratada (docs/ARQUITETURA.md, secao 13.8): quadro "Contratos" (escolas agrupadas por
/// contrato, so com o total no fim) e historico em ordem de portaria, contrato e numero da medicao. Nada e lido da planilha aqui:
/// recebe as obras e as medicoes ja lidas.
/// </summary>
public sealed record RelatorioMedicoes(
    string Contratada, FiltroMedicoes Filtro, DateOnly Hoje, IReadOnlyList<LinhaMedicao> Historico, IReadOnlyList<SituacaoObra> Situacao,
    IReadOnlyList<ResumoMedicoes> Contratos)
{
    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");
    private const string PagamentoEfetuado = "pagamento efetuado";
    public const string Pago = "Pago";

    public ResumoMedicoes Total => new("", "", null, Situacao.Count, Contratos.Sum(c => c.Original), Contratos.Sum(c => c.Aditivo),
        Contratos.Sum(c => c.Contratado), Contratos.Sum(c => c.Pago), Contratos.Sum(c => c.Tramite));

    public decimal TotalValor => Historico.Sum(l => l.Valor);
    public decimal TotalPago => Historico.Sum(l => l.Pago ?? 0);
    public bool Vazio => Situacao.Count == 0;

    /// <summary>Uma so escola no recorte: o PDF sai "por escola".</summary>
    public bool UmaEscola => Situacao.Count == 1;

    /// <summary>Um so contrato no recorte: o PDF sai "por contrato".</summary>
    public bool UmContrato => Contratos.Count == 1;

    /// <summary>Linha abaixo do titulo: o recorte (contrato, escola ou quantos) e, se houver, o filtro de pagas/tramite e periodo.</summary>
    public string Subtitulo
    {
        get
        {
            var partes = new List<string>();
            if (UmaEscola)
            {
                var s = Situacao[0];
                partes.Add(s.Escola);
                partes.Add("Contrato " + s.Contrato);
            }
            else if (UmContrato)
            {
                var c = Contratos[0];
                partes.Add("Contrato " + c.Contrato);
                if (c.Portaria.Length > 0) partes.Add((c.Portaria.Contains(',') || c.Portaria.Contains(" e ") ? "Portarias " : "Portaria ") + c.Portaria);
                if (!string.IsNullOrWhiteSpace(c.Lote)) partes.Add(OpcaoContratoResumo.NomeLote(c.Lote));
            }
            else
            {
                partes.Add(Contratos.Count == 1 ? "1 contrato" : $"{Contratos.Count} contratos");
                partes.Add(Situacao.Count == 1 ? "1 escola" : $"{Situacao.Count} escolas");
            }

            if (Filtro.Recorte == RecorteMedicoes.Pagas) partes.Add("Medições pagas");
            if (Filtro.Recorte == RecorteMedicoes.EmTramite) partes.Add("Medições em trâmite");
            if (Filtro.De is { } de && Filtro.Ate is { } ate) partes.Add($"Período de {Data(de)} a {Data(ate)}");
            else if (Filtro.De is { } d) partes.Add($"A partir de {Data(d)}");
            else if (Filtro.Ate is { } a) partes.Add($"Até {Data(a)}");
            return string.Join(" · ", partes);
        }
    }

    /// <summary>Recorte em poucas palavras, para o nome do arquivo e o rodape.</summary>
    public string Recorte => UmaEscola ? Situacao[0].Escola : UmContrato ? "Contrato " + Contratos[0].Contrato : Contratada;

    /// <summary>Campos da identificacao: so os que valem para o recorte inteiro (os do contrato, so com um contrato).</summary>
    public IReadOnlyList<CampoIdentificacao> Identificacao
    {
        get
        {
            var campos = new List<CampoIdentificacao>();
            void Somar(string rotulo, string? valor)
            {
                if (!string.IsNullOrWhiteSpace(valor)) campos.Add(new(rotulo, valor));
            }

            string? Comum(Func<SituacaoObra, string?> campo)
            {
                var valores = Situacao.Select(campo).Distinct().ToList();
                return valores.Count == 1 ? valores[0] : null;
            }

            if (UmaEscola) Somar("Escola", Situacao[0].Escola);
            if (UmContrato || UmaEscola)
            {
                Somar("Contrato", Contratos[0].Contrato);
                Somar("Portaria", Contratos[0].Portaria);
                Somar("Lote", Contratos[0].Lote is { } lote ? OpcaoContratoResumo.NomeLote(lote) : null);
                if (!UmaEscola) Somar("Escolas", Situacao.Count.ToString(Brasil));
            }
            else
            {
                Somar("Contratada", Contratada);
                Somar("Contratos", Contratos.Count.ToString(Brasil));
                Somar("Escolas", Situacao.Count.ToString(Brasil));
                var portarias = Situacao.Select(s => s.Portaria).Where(p => p.Length > 0).Distinct().Order(OrdemNatural.Instancia).ToList();
                Somar(portarias.Count == 1 ? "Portaria" : "Portarias", Lista(portarias));
            }

            // Datas, status e prazo sao do contrato: com mais de um contrato ficam so na tabela Contratos.
            if (UmContrato || UmaEscola)
            {
                Somar("Data da OS", Comum(s => s.DataOs is { } d ? Data(d) : null));
                Somar("Término", Comum(s => s.Termino is { } d ? Data(d) : null));
                Somar("Status do contrato", Comum(s => s.StatusContrato));
                Somar("Prazo restante", Comum(s => s.Prazo == "—" ? null : s.Prazo));
            }
            return campos;
        }
    }

    /// <summary>"3", "3 e 4", "2 (2025), 3 e 4".</summary>
    public static string Lista(IReadOnlyList<string> itens) =>
        itens.Count <= 1 ? string.Concat(itens) : string.Join(", ", itens.Take(itens.Count - 1)) + " e " + itens[^1];

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static decimal? Percentual(decimal? parte, decimal? todo) =>
        parte is { } p && todo is { } t && t != 0 ? Math.Round(p / t * 100m, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>"PAGAMENTO EFETUADO" vira "Pago" (economiza coluna); os outros status saem como vem da fonte.</summary>
    public static string StatusExibido(string? status) =>
        Chave(status) == PagamentoEfetuado ? Pago : string.IsNullOrWhiteSpace(status) ? "Sem status" : status.Trim();

    /// <summary>
    /// Prazo ate o termino: "54 dias", "1 dia", "Vence hoje" ou "Vencido há N dias". Contrato concluido mostra "Encerrado".
    /// Sem termino, "—".
    /// </summary>
    public static (string Texto, bool Vencido) Prazo(DateOnly? termino, string? statusContrato, DateOnly hoje)
    {
        if (MedicoesEmTramite.Classificar(statusContrato) == SituacaoContrato.Concluido) return ("Encerrado", false);
        if (termino is not { } fim) return ("—", false);
        int dias = fim.DayNumber - hoje.DayNumber;
        return dias switch
        {
            < 0 => ($"Vencido há {Dias(-dias)}", true),
            0 => ("Vence hoje", false),
            _ => (Dias(dias), false),
        };
    }

    private static string Dias(int n) => n == 1 ? "1 dia" : $"{n} dias";

    private static string Chave(string? texto) =>
        string.Join(" ", Normalizacao.Busca(texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Contratadas distintas das obras (para escolher o relatorio), em ordem alfabetica.</summary>
    public static IReadOnlyList<string> Contratadas(IEnumerable<ObraLida> obras) =>
        [.. obras.Where(o => !string.IsNullOrWhiteSpace(o.Contratada)).GroupBy(o => Chave(o.Contratada))
            .Select(g => g.First().Contratada!.Trim()).Order(StringComparer.Create(Brasil, true))];

    /// <summary>
    /// Monta o relatorio. Obras: as da contratada (as ocultas ja ficaram de fora na consulta). Medicoes: as dos contratos
    /// dessas obras. A medicao entra pela obra (contrato + escola), e o nome da escola vem sempre da obra.
    /// Pagas = status "PAGAMENTO EFETUADO". Em tramite = as outras, de contrato em andamento (regra de
    /// <see cref="MedicoesEmTramite"/>). Medicao nao paga de contrato concluido nao entra.
    /// </summary>
    public static RelatorioMedicoes Montar(IEnumerable<ObraLida> obras, IEnumerable<MedicaoLida> medicoes, FiltroMedicoes filtro, DateOnly hoje)
    {
        string contratada = Chave(filtro.Contratada);
        var daContratada = obras.Where(o => Chave(o.Contratada) == contratada).ToList();
        var todas = medicoes.ToList();
        var porContrato = todas.GroupBy(m => m.Contrato.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        // Indices montados uma vez: medicoes por contrato + escola (nome sem acento calculado uma vez por medicao) e os
        // filtros ja normalizados. Antes, cada escola percorria todas as medicoes do contrato tirando acentos de novo.
        var porObra = todas.GroupBy(m => (m.Contrato.Trim().ToUpperInvariant(), Chave(m.Empreendimento)))
            .ToDictionary(g => g.Key, g => g.ToList());
        var escolas = Conjunto(filtro.Escola);
        var contratosFiltro = Conjunto(filtro.Contrato);
        var portarias = Conjunto(filtro.Portaria);
        var statusFiltro = Conjunto(filtro.Status);
        // Poucos status distintos se repetem em milhares de medicoes: normaliza cada um uma vez.
        var statusLido = new Dictionary<string, (bool Paga, string Exibido)>();
        var contratoLido = new Dictionary<string, SituacaoContrato>();

        var escolhidas = daContratada
            .Where(o => MedicoesEmTramite.Situacao(o, porContrato.GetValueOrDefault(o.Contrato.Trim()) ?? []) != SituacaoContrato.Ignorado)
            .Where(o => Contem(escolas, o.Empreendimento) && Contem(contratosFiltro, o.Contrato) && Contem(portarias, o.Portaria))
            .ToList();

        var historico = new List<LinhaMedicao>();
        var situacao = new List<SituacaoObra>();
        foreach (var obra in escolhidas)
        {
            var doContrato = porContrato.GetValueOrDefault(obra.Contrato.Trim()) ?? [];
            bool andamento = MedicoesEmTramite.Situacao(obra, doContrato) is not (SituacaoContrato.Concluido or SituacaoContrato.Ignorado);
            var (prazo, vencido) = Prazo(obra.Termino, obra.StatusContrato, hoje);
            int antes = historico.Count;
            foreach (var m in porObra.GetValueOrDefault((obra.Contrato.Trim().ToUpperInvariant(), Chave(obra.Empreendimento))) ?? [])
            {
                string statusContrato = m.StatusContrato ?? "";
                if (!contratoLido.TryGetValue(statusContrato, out var situacaoMedicao))
                {
                    contratoLido[statusContrato] = situacaoMedicao = MedicoesEmTramite.Classificar(m.StatusContrato);
                }

                if (situacaoMedicao == SituacaoContrato.Ignorado) continue;
                string bruto = m.Status ?? "";
                if (!statusLido.TryGetValue(bruto, out var lido)) statusLido[bruto] = lido = (Chave(m.Status) == PagamentoEfetuado, StatusExibido(m.Status));
                bool paga = lido.Paga;
                if (!paga && !andamento) continue;
                if (filtro.Recorte == RecorteMedicoes.Pagas && !paga) continue;
                if (filtro.Recorte == RecorteMedicoes.EmTramite && paga) continue;
                string status = lido.Exibido;
                if (!Contem(statusFiltro, status)) continue;
                var data = m.Inicio ?? m.Fim;
                if (filtro.De is { } de && (data is null || data < de)) continue;
                if (filtro.Ate is { } ate && (data is null || data > ate)) continue;
                string portaria = string.IsNullOrWhiteSpace(m.Portaria) ? obra.Portaria?.Trim() ?? "" : m.Portaria.Trim();
                historico.Add(new LinhaMedicao(portaria, obra.Contrato.Trim(), obra.Lote?.Trim(), obra.Empreendimento.Trim(),
                    m.Numero?.Trim() ?? "", m.Inicio, m.Fim, m.Protocolo, (m.ValorConsiderado ?? 0) + (m.ValorReajuste ?? 0),
                    paga ? m.ValorPago : null, status, paga ? m.Pagamento : null, paga));
            }

            decimal tramite = historico.Skip(antes).Where(l => !l.Paga).Sum(l => l.Valor);
            situacao.Add(new SituacaoObra(obra.Empreendimento.Trim(), obra.Portaria?.Trim() ?? "", obra.Contrato.Trim(), obra.Lote?.Trim(),
                obra.ValorEmpreendimento, obra.ValorAditado, obra.ValorContratadoComAditamento, obra.ValorPago, tramite, obra.DataOs, obra.Termino,
                obra.StatusContrato?.Trim(), prazo, vencido));
        }

        var ordemTexto = StringComparer.Create(Brasil, true);
        historico = [.. historico
            .OrderBy(l => l.Portaria, OrdemNatural.Instancia)
            .ThenBy(l => l.Contrato, OrdemNatural.Instancia)
            .ThenBy(l => l.Numero, OrdemNatural.Instancia)
            .ThenBy(l => l.Escola, ordemTexto)
            .ThenBy(l => l.Inicio)];
        situacao = [.. situacao
            .OrderBy(s => s.Portaria, OrdemNatural.Instancia)
            .ThenBy(s => s.Contrato, OrdemNatural.Instancia)
            .ThenBy(s => s.Escola, ordemTexto)];

        var contratos = situacao.GroupBy(s => s.Contrato, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var portarias = g.Select(s => s.Portaria).Where(p => p.Length > 0).Distinct().Order(OrdemNatural.Instancia).ToList();
            return new ResumoMedicoes(g.Key, Lista(portarias), g.Select(s => s.Lote).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)),
                g.Count(), g.Sum(s => s.Original ?? 0), g.Sum(s => s.Aditivo ?? 0), g.Sum(s => s.Contratado ?? 0), g.Sum(s => s.Pago ?? 0),
                g.Sum(s => s.Tramite));
        }).ToList();

        string nome = daContratada.Select(o => o.Contratada?.Trim()).FirstOrDefault(c => !string.IsNullOrEmpty(c)) ?? filtro.Contratada.Trim();
        return new RelatorioMedicoes(nome, filtro, hoje, historico, situacao, contratos);
    }

    private static HashSet<string>? Conjunto(IReadOnlyList<string> escolhidos) =>
        escolhidos.Count == 0 ? null : [.. escolhidos.Select(e => Chave(e))];

    /// <summary>Sem escolha (null), tudo entra.</summary>
    private static bool Contem(HashSet<string>? escolhidos, string? valor) => escolhidos is null || escolhidos.Contains(Chave(valor));
}
