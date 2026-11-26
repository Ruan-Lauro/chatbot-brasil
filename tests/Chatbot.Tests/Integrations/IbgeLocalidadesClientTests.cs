using System.Net;
using Chatbot.Api.Integrations.Ibge;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Integrations;

public class IbgeLocalidadesClientTests
{
    private static IbgeLocalidadesClient Criar(HttpFalso http) =>
        new(http.CriarCliente("https://servicodados.ibge.gov.br/"), RelogioFixo.Padrao());

    [Fact]
    public async Task Lista_municipios_com_codigo_nome_e_UF()
    {
        var http = HttpFalso.ComArquivo("ibge_municipios_amostra.json");

        var resultado = await Criar(http).ListarMunicipiosAsync();

        Assert.Contains("api/v1/localidades/municipios?view=nivelado", Assert.Single(http.UrlsChamadas));
        Assert.Equal(StatusDado.Ok, resultado.Status);
        Assert.Equal(5, resultado.Dados!.Count);
        var sp = Assert.Single(resultado.Dados, m => m.CodigoIbge == "3550308");
        Assert.Equal("São Paulo", sp.Nome);
        Assert.Equal("SP", sp.Uf);
    }

    [Fact]
    public async Task Falha_HTTP_vira_Erro()
    {
        var resultado = await Criar(HttpFalso.ComStatus(HttpStatusCode.BadGateway)).ListarMunicipiosAsync();

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }
}
