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

    // ---- Fase 4: população de estado, região e Brasil, e PIB ----

    [Theory]
    [InlineData("estado", "N3[31]")]
    [InlineData("regiao", "N2[3]")]
    [InlineData("brasil", "N1[all]")]
    public async Task Pede_a_populacao_no_nivel_certo(string nivel, string esperado)
    {
        var http = HttpFalso.ComArquivo("sidra_populacao_mg.json");
        var local = nivel switch
        {
            "estado" => Localidade.DoEstado("31", "MG"),
            "regiao" => Localidade.DoRegiao("3", "Sudeste"),
            _ => Localidade.Brasil,
        };

        await Criar(http).ObterPopulacaoAsync(local);

        Assert.Contains($"localidades={esperado}", Assert.Single(http.UrlsChamadas));
    }

    [Fact]
    public async Task PIB_vem_em_mil_reais_e_vira_reais()
    {
        var http = HttpFalso.ComArquivo("sidra_pib_jf.json");

        var resultado = await Criar(http).ObterPibAsync(JuizDeFora);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("agregados/5938", url);
        Assert.Contains("variaveis/37", url);
        Assert.Contains("N6[3136702]", url);
        Assert.Equal(new PontoSerie(2023, 23_271_627_000m), resultado.Dados!.Ultimo);
        Assert.Equal(SidraClient.NomeFontePib, resultado.Fonte);
    }

    // ---- CEMPRE (tabela 9528): estabelecimentos do setor por cidade ----

    private static readonly Localidade Picos = Localidade.DoMunicipio(new Municipio("2208007", "Picos", "PI"));

    private static HttpFalso Cempre() => HttpFalso.ComRotas(
        ("9528/metadados", "sidra_cempre_metadados.json"),
        ("N6[2208007]", "sidra_cempre_picos_47610.json"),
        ("N1[all]", "sidra_cempre_brasil_47610.json"));

    [Fact]
    public async Task CEMPRE_acha_a_categoria_da_classe_e_pede_estabelecimentos_e_pessoal()
    {
        var http = Cempre();

        await Criar(http).ObterEstabelecimentosAsync("47610", Picos);

        Assert.Contains(http.UrlsChamadas, u => u.Contains("agregados/9528/metadados"));
        var dados = Assert.Single(http.UrlsChamadas, u => u.Contains("variaveis/"));
        Assert.Contains("agregados/9528/periodos/", dados);
        Assert.Contains("variaveis/706|707|708", Uri.UnescapeDataString(dados));
        Assert.Contains("localidades=N6[2208007]", Uri.UnescapeDataString(dados));
        Assert.Contains("classificacao=12762[117467]", Uri.UnescapeDataString(dados));
    }

    [Fact]
    public async Task CEMPRE_converte_unidades_locais_pessoal_ocupado_e_assalariados()
    {
        var r = await Criar(Cempre()).ObterEstabelecimentosAsync("47610", Picos);

        Assert.Equal(StatusDado.Ok, r.Status);
        Assert.Equal([22m, 22m, 23m], r.Dados!.Unidades.Pontos.Select(p => p.Valor));
        Assert.Equal(new PontoSerie(2024, 54), r.Dados.PessoalOcupado.Ultimo);
        Assert.Equal(new PontoSerie(2024, 31), r.Dados.Assalariados.Ultimo);
        Assert.Equal("IBGE – Cadastro Central de Empresas (CEMPRE, SIDRA tabela 9528)", r.Fonte);
    }

    [Fact]
    public async Task CEMPRE_sem_a_classe_no_catalogo_e_sem_dado()
    {
        var r = await Criar(Cempre()).ObterEstabelecimentosAsync("99999", Picos);

        Assert.Equal(StatusDado.SemDado, r.Status);
    }

    [Fact]
    public void CEMPRE_traco_e_zero_e_sigilo_fica_de_fora()
    {
        const string corpo = """
            [{"id":"706","resultados":[{"series":[{"serie":{"2022":"-","2023":"X","2024":"5"}}]}]},
             {"id":"707","resultados":[{"series":[{"serie":{"2022":"..","2023":"3","2024":"9"}}]}]},
             {"id":"708","resultados":[{"series":[{"serie":{"2024":"4"}}]}]}]
            """;

        var dados = SidraClient.LerCempre(corpo);

        Assert.Equal([new PontoSerie(2022, 0), new PontoSerie(2024, 5)], dados.Unidades.Pontos);
        Assert.Equal([2023, 2024], dados.PessoalOcupado.Pontos.Select(p => p.Ano));
    }
}
