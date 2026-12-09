using Microsoft.Data.Sqlite;
using Spobras.Core.Base;

namespace Spobras.Dados.Base;

public sealed partial class BaseRepositorio
{
    private static IReadOnlyList<OpcaoContratoResumo> LerOpcoesContrato(SqliteConnection conexao, FiltroObras filtro)
    {
        using var cmd = conexao.CreateCommand();
        string compativeis = Onde(filtro, cmd, "contrato");
        string visiveis = Onde(new FiltroObras { OcultarStatusContrato = filtro.OcultarStatusContrato }, cmd, null, "visivel");
        cmd.CommandText = $"""
            select trim(contrato), min(lote), min(modalidade), min(portaria), count(*)
            from Obra where trim(contrato) collate nocase in (
                select trim(contrato) from Obra where {compativeis}
            ) and trim(contrato) <> '' and {visiveis} group by trim(contrato) collate nocase
            order by trim(contrato) collate nocase
            """;
        using var r = cmd.ExecuteReader();
        var opcoes = new List<OpcaoContratoResumo>();
        while (r.Read()) opcoes.Add(new(r.GetString(0), Txt(r, 1), Txt(r, 2), Txt(r, 3), r.GetInt32(4)));
        return opcoes;
    }

    public IReadOnlyList<ResumoContrato> ResumosDosContratos(IReadOnlyList<string> contratos, IReadOnlyList<string>? ocultos = null)
    {
        if (contratos.Count == 0) return [];
        var obras = Buscar(new FiltroObras { Contrato = contratos, OcultarStatusContrato = ocultos ?? [] }, int.MaxValue).Obras;
        var medicoes = Medicoes(contratos.Select(c => c.Trim()));
        return [.. obras.GroupBy(o => o.Contrato.Trim(), StringComparer.OrdinalIgnoreCase).Select(g =>
            new ResumoContrato(g.First() with { Contrato = g.Key },
                g.OrderBy(o => o.Empreendimento, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
                    .Select(o => new EscolaResumo(o, MedicoesEmTramite.DaObra(o, medicoes.GetValueOrDefault(g.Key) ?? []))).ToArray()))];
    }

    public EscolaResumo ResumoDaEscola(ObraLida obra) => new(obra with { Contrato = obra.Contrato.Trim() },
        MedicoesEmTramite.DaObra(obra, Medicoes(obra.Contrato.Trim())));

    /// <summary>Contratadas das obras em andamento (sem as ocultas), para o relatorio de medicoes.</summary>
    public IReadOnlyList<string> Contratadas(IReadOnlyList<string>? ocultos = null) =>
        RelatorioMedicoes.Contratadas(Buscar(new FiltroObras { OcultarStatusContrato = ocultos ?? [] }, int.MaxValue).Obras);

    /// <summary>Obras de uma contratada e as medicoes dos contratos dessas obras (o relatorio de medicoes e montado em cima delas).</summary>
    public (IReadOnlyList<ObraLida> Obras, IReadOnlyList<MedicaoLida> Medicoes) DadosDeMedicoes(string contratada, IReadOnlyList<string>? ocultos = null)
    {
        if (string.IsNullOrWhiteSpace(contratada))
        {
            return ([], []);
        }

        var obras = Buscar(new FiltroObras { Empresa = [contratada], OcultarStatusContrato = ocultos ?? [] }, int.MaxValue).Obras;
        var medicoes = Medicoes(obras.Select(o => o.Contrato.Trim())).Values.SelectMany(m => m).ToList();

        // Portaria na forma resumida da Dotações ("3", "2 (2025)"); sem a coluna na Dotações, fica como a mestra escreve.
        var resumidas = new PortariasResumidas(Portarias(), Apelidos());
        if (resumidas.Vazio)
        {
            return (obras, medicoes);
        }

        return ([.. obras.Select(o => o with { Portaria = resumidas.Resumir(o.Portaria) })],
            [.. medicoes.Select(m => m with { Portaria = resumidas.Resumir(m.Portaria) })]);
    }

    /// <summary>Relatorio de medicoes de uma contratada, com os filtros.</summary>
    public RelatorioMedicoes RelatorioDeMedicoes(FiltroMedicoes filtro, DateOnly hoje, IReadOnlyList<string>? ocultos = null)
    {
        var (obras, medicoes) = DadosDeMedicoes(filtro.Contratada, ocultos);
        return RelatorioMedicoes.Montar(obras, medicoes, filtro, hoje);
    }
}
