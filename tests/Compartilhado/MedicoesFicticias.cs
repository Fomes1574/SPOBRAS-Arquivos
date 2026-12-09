using Spobras.Core.Base;

namespace Spobras.Testes;

/// <summary>Obras e medicoes ficticias do relatorio de medicoes (as mesmas do prototipo em docs/interface).</summary>
public static class MedicoesFicticias
{
    public const string Contratada = "Construtora Alfa Ltda";
    public static readonly DateOnly Hoje = new(2026, 12, 8);

    public static ObraLida[] Obras =>
    [
        Obra(1, "010/EX/2024", "EMEF Alfa", "3", "LOTE 12", 1_250_000m, -65.60m, 532_504.50m, new(2025, 2, 10), new(2027, 1, 31), "VIGENTE"),
        Obra(2, "010/EX/2024", "EMEI Beta", "3", "LOTE 12", 980_000m, 49_000m, 175_500m, new(2025, 2, 10), new(2027, 1, 31), "VIGENTE"),
        Obra(3, "027/EX/2024", "CEI Gama", "4", "LOTE 15", 760_000m, -0.68m, 152_960m, new(2025, 1, 3), new(2026, 10, 31), "VENCIDO"),

        // Outra contratada: nunca entra no relatorio da Alfa.
        Obra(4, "099/EX/2024", "EMEF Delta", "3", "LOTE 20", 500_000m, 0m, 10_000m, new(2025, 1, 3), new(2027, 1, 31), "VIGENTE", "Construtora Beta S.A."),
    ];

    public static ObraLida Obra(long id, string contrato, string escola, string portaria, string lote, decimal original, decimal aditivo,
        decimal pago, DateOnly os, DateOnly termino, string status, string contratada = Contratada) => new()
    {
        Id = id, Contrato = contrato, Empreendimento = escola, Contratada = contratada, Portaria = portaria, Lote = lote,
        ValorEmpreendimento = original, ValorAditado = aditivo, ValorContratadoComAditamento = original + aditivo, ValorPago = pago,
        ValorMedido = pago + 10_000m, // medido diferente de proposito: o relatorio usa o pago
        SaldoAPagar = 1m, // valor da fonte de proposito errado: o relatorio calcula o saldo
        DataOs = os, Termino = termino, StatusContrato = status,
    };

    public static MedicaoLida[] Medicoes =>
    [
        M("010/EX/2024", "EMEF Alfa", "1", new(2025, 3, 1), new(2025, 3, 31), new(2025, 4, 10), 121_800m, 121_800m, "PAGAMENTO EFETUADO", new(2025, 6, 20)),
        M("010/EX/2024", "EMEI Beta", "1", new(2025, 3, 1), new(2025, 3, 31), new(2025, 4, 10), 95_000m, 95_000m, "PAGAMENTO EFETUADO", new(2025, 6, 20)),
        M("010/EX/2024", "EMEF Alfa", "2", new(2025, 4, 1), new(2025, 4, 30), new(2025, 5, 12), 213_150m, 213_150m, "PAGAMENTO EFETUADO", new(2025, 8, 20)),
        M("010/EX/2024", "EMEI Beta", "2", new(2025, 4, 1), new(2025, 4, 30), new(2025, 5, 12), 80_500m, 80_500m, "PAGAMENTO EFETUADO", new(2025, 8, 20)),
        M("010/EX/2024", "EMEF Alfa", "0003C", new(2025, 5, 1), new(2025, 5, 31), new(2025, 6, 9), 45_000m, 45_000m, "PAGAMENTO EFETUADO", new(2025, 10, 15)),
        M("010/EX/2024", "EMEF Alfa", "4", new(2026, 10, 1), new(2026, 10, 31), new(2026, 11, 12), 98_000m, null, "Protocolada", null, reajuste: 1_470m),
        M("010/EX/2024", "EMEF Alfa", "3", new(2025, 5, 1), new(2025, 5, 31), new(2025, 6, 9), 150_000m, 152_554.50m, "PAGAMENTO EFETUADO", new(2025, 10, 15), reajuste: 2_554.50m),
        M("010/EX/2024", "EMEI BETA", "3", new(2026, 10, 1), new(2026, 10, 31), null, 76_000m, null, "Em análise fiscal", null),
        // Medicao antiga, paga sem data de protocolo (de antes do sistema): o protocolo sai "—".
        M("027/EX/2024", "CEI Gama", "1", new(2025, 2, 1), new(2025, 2, 28), null, 88_000m, 88_000m, "PAGAMENTO EFETUADO", new(2025, 5, 30)),
        M("027/EX/2024", "CEI Gama", "2", new(2025, 3, 1), new(2025, 3, 31), new(2025, 4, 10), 64_960m, 64_960m, "PAGAMENTO EFETUADO", new(2025, 7, 18)),
        M("027/EX/2024", "CEI Gama", "3", new(2026, 11, 1), new(2026, 11, 30), new(2026, 12, 5), 41_000m, null, "Liberada para pagamento", null),
        M("027/EX/2024", "CEI Gama", "9", new(2026, 11, 1), new(2026, 11, 30), null, 5_000m, null, "Análise fiscal", null, statusContrato: "SOB GESTÃO DA SIURB"),
        M("099/EX/2024", "EMEF Delta", "1", new(2025, 2, 1), new(2025, 2, 28), new(2025, 3, 11), 10_000m, 10_000m, "PAGAMENTO EFETUADO", new(2025, 5, 30)),
    ];

    public static MedicaoLida M(string contrato, string escola, string numero, DateOnly inicio, DateOnly fim, DateOnly? protocolo, decimal considerado,
        decimal? pago, string status, DateOnly? pagamento, decimal? reajuste = null, string? statusContrato = "VIGENTE", string? portaria = null) =>
        new(contrato, numero, escola, inicio, fim, considerado, considerado, considerado, pago, status, null, pagamento, reajuste, statusContrato, protocolo, portaria);
}
