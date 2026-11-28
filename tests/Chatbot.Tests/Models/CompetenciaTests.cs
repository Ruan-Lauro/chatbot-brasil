using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class CompetenciaTests
{
    [Theory]
    [InlineData(202510, "out/2025")]
    [InlineData(202601, "jan/2026")]
    [InlineData(202609, "set/2026")]
    public void Curta(int competencia, string esperado) => Assert.Equal(esperado, Competencia.Curta(competencia));

    [Theory]
    [InlineData(202609, 11, 202510)]
    [InlineData(202601, 1, 202512)]
    [InlineData(202512, 0, 202512)]
    public void Meses_antes(int competencia, int meses, int esperado) => Assert.Equal(esperado, Competencia.MesesAntes(competencia, meses));

    [Fact]
    public void Momento_calcula_saldo_e_periodo()
    {
        var m = new MomentoEmprego(202510, 202609, 1200, 1000);

        Assert.Equal(200, m.Saldo);
        Assert.Equal(2200, m.Movimentacoes);
        Assert.Equal("out/2025 a set/2026", m.Periodo);
    }
}
