using System.Net;
using System.Text.Json;
using Chatbot.Api.Integrations.BrasilApi;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Integrations;

public class BrasilApiClientTests
{
    private static BrasilApiClient Criar(HttpFalso http) =>
        new(http.CriarCliente("https://brasilapi.com.br/"), RelogioFixo.Padrao());

    [Fact]
    public async Task Le_os_dados_publicos_do_CNPJ()
    {
        var http = HttpFalso.ComArquivo("brasilapi_cnpj.json");

        var resultado = await Criar(http).ObterEmpresaAsync("00000000000191");

        Assert.Contains("api/cnpj/v1/00000000000191", Assert.Single(http.UrlsChamadas));
        var e = resultado.Dados!;
        Assert.Equal("BANCO DO BRASIL SA", e.RazaoSocial);
        Assert.Equal("6422100", e.CnaeSubclasse);
        Assert.Equal("64221", e.CnaeClasse);
        Assert.Equal("5300108", e.CodigoMunicipioIbge);
        Assert.Equal("DF", e.Uf);
        Assert.Equal("ATIVA", e.Situacao);
        Assert.Equal(new DateOnly(1966, 8, 1), e.Abertura);
        Assert.True(e.Matriz);
    }

    [Fact]
    public async Task Socios_nunca_saem_do_cliente()
    {
        var resultado = await Criar(HttpFalso.ComArquivo("brasilapi_cnpj.json")).ObterEmpresaAsync("00000000000191");

        var json = JsonSerializer.Serialize(resultado.Dados);
        Assert.DoesNotContain("FICTICIA", json); // o nome do sócio está na fixture
        Assert.DoesNotContain("qsa", json, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task CNPJ_que_nao_existe_e_SemDado_e_nao_erro(HttpStatusCode status)
    {
        var resultado = await Criar(HttpFalso.ComStatus(status)).ObterEmpresaAsync("00000000000191");

        Assert.Equal(StatusDado.SemDado, resultado.Status);
        Assert.Contains("CNPJ", resultado.Motivo);
    }

    [Fact]
    public async Task Fora_do_ar_e_erro()
    {
        var resultado = await Criar(HttpFalso.ComStatus(HttpStatusCode.ServiceUnavailable)).ObterEmpresaAsync("00000000000191");

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }
}
