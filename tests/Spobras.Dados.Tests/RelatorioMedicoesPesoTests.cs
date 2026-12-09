using System.Diagnostics;
using Spobras.Core.Base;
using Spobras.Testes;

namespace Spobras.Dados.Tests;

/// <summary>Teste de peso do relatorio de medicoes: contratada sintetica grande montada rapido e com o resultado certo.</summary>
public class RelatorioMedicoesPesoTests
{
    private static (List<ObraLida> Obras, List<MedicaoLida> Medicoes) Contratada(int contratos, int escolasPorContrato, int medicoesPorEscola)
    {
        var obras = new List<ObraLida>();
        var medicoes = new List<MedicaoLida>();
        for (int c = 0; c < contratos; c++)
        {
            for (int e = 0; e < escolasPorContrato; e++)
            {
                string contrato = $"{c + 1:000}/EX/2026", escola = $"EMEF - Escola Exemplo Número {c}-{e}, Profª";
                obras.Add(MedicoesFicticias.Obra(c * 1000 + e, contrato, escola, "PORTARIA CONJUNTA EX Nº 03 (2021)", "LOTE 12", 1_000_000m, 0m,
                    1_000m, new(2026, 1, 1), new(2027, 1, 1), "VIGENTE"));
                for (int m = 1; m <= medicoesPorEscola; m++)
                {
                    bool paga = m <= medicoesPorEscola - 2;
                    medicoes.Add(MedicoesFicticias.M(contrato, escola, m.ToString(System.Globalization.CultureInfo.InvariantCulture), new(2026, 1, 1),
                        new(2026, 1, 31), new(2026, 2, 1), 1_000m, paga ? 1_000m : null, paga ? "PAGAMENTO EFETUADO" : "ANÁLISE GEC",
                        paga ? new(2026, 3, 1) : null));
                }
            }
        }

        return (obras, medicoes);
    }

    [Fact]
    public void Contratada_grande_monta_rapido_com_e_sem_filtro()
    {
        bool estresse = Environment.GetEnvironmentVariable("SPOBRAS_ESTRESSE") == "1";
        int contratos = estresse ? 40 : 20;
        var (obras, medicoes) = Contratada(contratos, 8, 30); // 20 contratos: 160 escolas e 4.800 medicoes
        var tudo = new FiltroMedicoes { Contratada = MedicoesFicticias.Contratada };
        var filtrado = tudo with { Escola = [obras[3].Empreendimento, obras[17].Empreendimento], Status = ["Pago"] };

        RelatorioMedicoes.Montar(obras, medicoes, tudo, MedicoesFicticias.Hoje); // aquece
        var relogio = Stopwatch.StartNew();
        var r = RelatorioMedicoes.Montar(obras, medicoes, tudo, MedicoesFicticias.Hoje);
        var f = RelatorioMedicoes.Montar(obras, medicoes, filtrado, MedicoesFicticias.Hoje);
        relogio.Stop();

        Assert.Equal(medicoes.Count, r.Historico.Count);
        Assert.Equal(contratos * 8, r.Situacao.Count);
        Assert.Equal(contratos * 8 * 2 * 1_000m, r.Total.Tramite);
        Assert.Equal(2 * 28, f.Historico.Count);
        Assert.All(r.Situacao, s => Assert.Equal("PORTARIA CONJUNTA EX Nº 03 (2021)", s.Portaria)); // o Core nao mexe no texto
        // Folga larga para o CI do Windows; no Linux leva poucas dezenas de milissegundos.
        Assert.True(relogio.ElapsedMilliseconds < (estresse ? 3000 : 1500), $"{relogio.ElapsedMilliseconds} ms");
    }
}
