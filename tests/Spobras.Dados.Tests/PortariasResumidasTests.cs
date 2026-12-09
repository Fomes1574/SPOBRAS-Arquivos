using Spobras.Core.Base;

namespace Spobras.Dados.Tests;

/// <summary>Portaria da mestra trocada pela forma resumida da Dotações (dados sinteticos).</summary>
public class PortariasResumidasTests
{
    private static readonly PortariaBase[] Portarias =
    [
        new(1, "Portaria 2 (2024)", 2, 2024, "PORTARIA CONJUNTA EX Nº 02 (2024)", "2 (2024)"),
        new(2, "Portaria 2 (2025)", 2, 2025, "PORTARIA CONJUNTA EX Nº 02 (2025)", "2 (2025)"),
        new(3, "Portaria 3", 3, null, "PORTARIA CONJUNTA EX Nº 03 (2021)", "3"),
        new(4, "Portaria 4", 4, null, "PORTARIA CONJUNTA EX Nº 04 (2022)", "4"),
        new(5, "Portaria 6", 6, null),
    ];

    [Theory]
    [InlineData("PORTARIA CONJUNTA EX Nº 03 (2021)", "3")]
    [InlineData("portaria conjunta ex nº 03 (2021)", "3")]
    [InlineData("PORTARIA CONJUNTA EX N° 03 (2021)", "3")]
    [InlineData("PORTARIA 3", "3")]
    [InlineData("Portaria 4", "4")]
    [InlineData("PORTARIA CONJUNTA EX Nº 02 (2025)", "2 (2025)")]
    [InlineData("Portaria 2 (2024)", "2 (2024)")]
    [InlineData("3", "3")]
    public void Resume_pelo_texto_completo_rotulo_ou_numero(string texto, string esperado) =>
        Assert.Equal(esperado, new PortariasResumidas(Portarias).Resumir(texto));

    [Theory]
    [InlineData("PORTARIA 2")] // duas portarias 2 e sem ano: nao adivinha
    [InlineData("Portaria 6")] // sem resumida na Dotações
    [InlineData("SEM PORTARIA - 96 Quadras")]
    [InlineData("Portaria 9")]
    public void Sem_resposta_unica_fica_como_veio(string texto) =>
        Assert.Equal(texto, new PortariasResumidas(Portarias).Resumir(texto));

    [Fact]
    public void Apelido_do_usuario_vale_antes_e_sem_resumida_nada_muda()
    {
        var apelidos = new Dictionary<string, string> { ["P2 CEU"] = "Portaria 2 (2024)" };
        Assert.Equal("2 (2024)", new PortariasResumidas(Portarias, apelidos).Resumir("P2 CEU"));
        Assert.Null(new PortariasResumidas(Portarias).Resumir(null));

        var antiga = new PortariasResumidas([new PortariaBase(1, "Portaria 3", 3, null)]);
        Assert.True(antiga.Vazio);
        Assert.Equal("PORTARIA CONJUNTA EX Nº 03 (2021)", antiga.Resumir("PORTARIA CONJUNTA EX Nº 03 (2021)"));
    }

    [Theory]
    [InlineData("Constru", new[] { "Construtora Alfa Ltda", "Construbeta Engenharia Ltda", "Gama Construções e Reformas", "Reconstruir Zeta" })]
    [InlineData("construcoes", new[] { "Gama Construções e Reformas" })]
    [InlineData("  ALFA ", new[] { "Construtora Alfa Ltda" })]
    [InlineData("", new[] { "Construtora Alfa Ltda", "Gama Construções e Reformas", "Construbeta Engenharia Ltda", "Engenharia Ômega", "Reconstruir Zeta" })]
    [InlineData("xyz", new string[0])]
    public void Busca_por_trecho_sem_acento_comecando_primeiro(string trecho, string[] esperado)
    {
        string[] contratadas = ["Construtora Alfa Ltda", "Gama Construções e Reformas", "Construbeta Engenharia Ltda", "Engenharia Ômega", "Reconstruir Zeta"];
        // Os que comecam com o trecho vem antes (na ordem original), depois os que so contem.
        Assert.Equal(esperado, BuscaPorTrecho.Filtrar(contratadas, trecho));
    }
}
