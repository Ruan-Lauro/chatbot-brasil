using System.Net;
using Chatbot.Api.Integrations.Sidra;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Integrations;

public class SidraClientTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    private static SidraClient Criar(HttpFalso http) =>
        new(http.CriarCliente("https://servicodados.ibge.gov.br/"), RelogioFixo.Padrao());

    [Fact]
    public async Task Pede_a_tabela_6579_de_populacao_com_o_codigo_de_7_digitos()
    {
        var http = HttpFalso.ComArquivo("sidra_populacao_jf.json");

        await Criar(http).ObterPopulacaoAsync(JuizDeFora);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("api/v3/agregados/6579/periodos/", url);
        Assert.Contains("variaveis/9324", url);
        Assert.Contains("localidades=N6[3136702]", url);
    }

    [Fact]
    public async Task Converte_em_serie_de_populacao_respeitando_os_anos_que_faltam()
    {
        var http = HttpFalso.ComArquivo("sidra_populacao_jf.json");

        var resultado = await Criar(http).ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(StatusDado.Ok, resultado.Status);
        var serie = resultado.Dados!;
        Assert.Equal([2019, 2020, 2021, 2024, 2025, 2026], serie.Pontos.Select(p => p.Ano));
        Assert.Equal(new PontoSerie(2026, 569588), serie.Ultimo);
        Assert.Equal("pessoas", serie.Unidade);
    }

    [Fact]
    public async Task Valores_nao_numericos_do_SIDRA_sao_ignorados()
    {
        const string json = """
            [{"id":"9324","variavel":"População","unidade":"Pessoas","resultados":[{"classificacoes":[],
              "series":[{"localidade":{"id":"3136702"},"serie":{"2024":"...","2025":"-","2026":"569588"}}]}]}]
            """;

        var resultado = await Criar(HttpFalso.ComConteudo(json)).ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal([2026], resultado.Dados!.Pontos.Select(p => p.Ano));
    }

    [Fact]
    public async Task Serie_vazia_e_SemDado()
    {
        const string json = """
            [{"id":"9324","resultados":[{"series":[{"localidade":{"id":"3136702"},"serie":{}}]}]}]
            """;

        var resultado = await Criar(HttpFalso.ComConteudo(json)).ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(StatusDado.SemDado, resultado.Status);
    }

    [Fact]
    public async Task IPCA_pede_a_tabela_1737_para_o_Brasil()
    {
        var http = HttpFalso.ComArquivo("sidra_ipca.json");

        await Criar(http).ObterIpcaAnualAsync();

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("api/v3/agregados/1737/periodos/-300/variaveis/2266", url);
        Assert.Contains("localidades=N1[all]", url);
    }

    [Fact]
    public async Task IPCA_anual_e_a_media_dos_12_meses_e_ignora_ano_incompleto()
    {
        var http = HttpFalso.ComArquivo("sidra_ipca.json");

        var resultado = await Criar(http).ObterIpcaAnualAsync();

        var serie = resultado.Dados!;
        Assert.Equal(7300.8417m, serie.Pontos.Single(p => p.Ano == 2025).Valor, precision: 4);
        Assert.Equal(2581.0342m, serie.Pontos.Single(p => p.Ano == 2006).Valor, precision: 4);
        Assert.DoesNotContain(serie.Pontos, p => p.Ano == 2026); // só 10 meses
        Assert.Equal(SidraClient.NomeFonteIpca, resultado.Fonte);
    }

    [Fact]
    public async Task Falha_HTTP_vira_Erro()
    {
        var resultado = await Criar(HttpFalso.ComStatus(HttpStatusCode.ServiceUnavailable))
            .ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }
}
