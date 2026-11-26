using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Tests.Models;

public class LocalidadeTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    [Fact]
    public void Municipio_vira_localidade_automaticamente()
    {
        Localidade local = JuizDeFora;

        Assert.Equal(NivelLocalidade.Municipio, local.Nivel);
        Assert.Equal("3136702", local.Codigo);
        Assert.Equal("Juiz de Fora (MG)", local.Nome);
    }

    [Fact]
    public void Estado_do_municipio_usa_os_2_primeiros_digitos_do_codigo_IBGE()
    {
        var estado = JuizDeFora.Estado;

        Assert.Equal(NivelLocalidade.Estado, estado.Nivel);
        Assert.Equal("31", estado.Codigo);
        Assert.Equal("MG", estado.Nome);
    }

    [Fact]
    public void Brasil_e_uma_localidade_unica()
    {
        Assert.Equal(NivelLocalidade.Brasil, Localidade.Brasil.Nivel);
        Assert.Equal("Brasil", Localidade.Brasil.Nome);
    }

    [Fact]
    public void Chave_diferencia_nivel_e_codigo()
    {
        Assert.NotEqual(Localidade.DoMunicipio(JuizDeFora).Chave, JuizDeFora.Estado.Chave);
        Assert.Equal("brasil", Localidade.Brasil.Chave);
    }
}
