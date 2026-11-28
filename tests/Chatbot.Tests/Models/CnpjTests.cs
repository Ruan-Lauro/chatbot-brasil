using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class CnpjTests
{
    [Theory]
    [InlineData("00000000000191", "00000000000191")]
    [InlineData("00.000.000/0001-91", "00000000000191")]
    [InlineData(" 00 000 000 0001 91 ", "00000000000191")]
    public void Aceita_com_ou_sem_mascara(string digitado, string esperado) =>
        Assert.Equal(esperado, Cnpj.Normalizar(digitado));

    [Theory]
    [InlineData("00000000000192")]     // dígito verificador errado
    [InlineData("11111111111111")]     // todos os dígitos iguais
    [InlineData("0000000000019")]      // 13 dígitos
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    public void Recusa_CNPJ_invalido(string? digitado) => Assert.Null(Cnpj.Normalizar(digitado));

    [Fact]
    public void Formata_com_a_mascara_oficial() =>
        Assert.Equal("00.000.000/0001-91", Cnpj.Formatar("00000000000191"));

    [Fact]
    public void Acha_o_CNPJ_escrito_numa_pergunta()
    {
        Assert.Equal("00000000000191", Cnpj.NaPergunta("Como está o mercado da empresa 00.000.000/0001-91?"));
        Assert.Equal("00000000000191", Cnpj.NaPergunta("cnpj 00000000000191 vale a pena?"));
        Assert.Null(Cnpj.NaPergunta("Vale a pena abrir uma padaria em Juiz de Fora?"));
    }
}
