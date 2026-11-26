using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class OcupacaoTests
{
    [Fact]
    public void Cria_ocupacao_pela_familia_CBO_de_4_digitos()
    {
        var ocupacao = new Ocupacao("3222", "Técnicos e auxiliares de enfermagem");

        Assert.Equal("3222", ocupacao.CboFamilia);
        Assert.Equal("Técnicos e auxiliares de enfermagem", ocupacao.Nome);
    }

    [Theory]
    [InlineData("322205")]  // código de ocupação (6 dígitos), não de família
    [InlineData("322")]
    [InlineData("32A2")]
    [InlineData("")]
    public void Rejeita_familia_CBO_invalida(string cbo)
    {
        Assert.Throws<ArgumentException>(() => new Ocupacao(cbo, "Qualquer"));
    }

    [Theory]
    [InlineData("3222", true)]
    [InlineData("0212", true)]
    [InlineData("322205", false)]
    [InlineData(null, false)]
    public void Valida_familia_sem_criar_objeto(string? cbo, bool esperado)
    {
        Assert.Equal(esperado, Ocupacao.FamiliaValida(cbo));
    }
}
