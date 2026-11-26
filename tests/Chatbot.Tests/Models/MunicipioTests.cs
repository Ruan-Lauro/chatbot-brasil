using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class MunicipioTests
{
    [Fact]
    public void Cria_municipio_com_codigo_de_7_digitos()
    {
        var municipio = new Municipio("3136702", "Juiz de Fora", "MG");

        Assert.Equal("3136702", municipio.CodigoIbge);
        Assert.Equal("Juiz de Fora", municipio.Nome);
        Assert.Equal("MG", municipio.Uf);
    }

    [Fact]
    public void Codigo_do_DataViva_e_o_codigo_IBGE_sem_o_digito_verificador()
    {
        var municipio = new Municipio("3136702", "Juiz de Fora", "MG");

        Assert.Equal("313670", municipio.CodigoDataViva);
    }

    [Theory]
    [InlineData("313670")]     // 6 dígitos
    [InlineData("31367020")]   // 8 dígitos
    [InlineData("31367AB")]    // letras
    [InlineData("")]
    public void Rejeita_codigo_invalido(string codigo)
    {
        Assert.Throws<ArgumentException>(() => new Municipio(codigo, "Juiz de Fora", "MG"));
    }

    [Theory]
    [InlineData("3136702", true)]
    [InlineData("313670", false)]
    [InlineData(null, false)]
    public void Valida_codigo_sem_criar_objeto(string? codigo, bool esperado)
    {
        Assert.Equal(esperado, Municipio.CodigoValido(codigo));
    }

    [Fact]
    public void NomeCompleto_junta_cidade_e_UF()
    {
        Assert.Equal("Juiz de Fora (MG)", new Municipio("3136702", "Juiz de Fora", "MG").NomeCompleto);
    }
}
