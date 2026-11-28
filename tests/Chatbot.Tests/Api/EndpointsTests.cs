using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Api;

public class EndpointsTests : IClassFixture<ApiDeTeste>, IAsyncLifetime
{
    private readonly ApiDeTeste _api;
    private readonly HttpClient _http;

    public EndpointsTests(ApiDeTeste api)
    {
        _api = api;
        _http = api.CreateClient();
    }

    public Task InitializeAsync() => _api.PopularReferenciasAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Busca_de_municipio_pelo_nome()
    {
        var resposta = await _http.GetFromJsonAsync<List<MunicipioDto>>("/api/v1/municipios?busca=juiz de fora");

        Assert.Equal("3136702", resposta![0].Codigo);
        Assert.Equal("MG", resposta[0].Uf);
    }

    [Fact]
    public async Task Busca_muito_curta_devolve_400_com_ProblemDetails()
    {
        var resposta = await _http.GetAsync("/api/v1/municipios?busca=a");

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Busca_de_ocupacao_devolve_a_familia_CBO()
    {
        var resposta = await _http.GetFromJsonAsync<List<OcupacaoBuscaDto>>("/api/v1/ocupacoes?busca=tecnico enfermagem");

        Assert.Equal("3222", resposta![0].CboFamilia);
        Assert.Equal("Técnico de enfermagem", resposta[0].TituloEncontrado);
    }

    [Fact]
    public async Task Emprego_da_ocupacao_na_cidade()
    {
        var resposta = await _http.GetFromJsonAsync<EmpregoOcupacaoResponse>(
            "/api/v1/ocupacoes/3222/emprego?municipio=3136702&anos=5");

        Assert.True(resposta!.DadosSuficientes);
        var vinculos = Assert.Single(resposta.Series, s => s.Nome == "Empregos formais");
        Assert.Equal([2020, 2021, 2022, 2023, 2024, 2025], vinculos.Pontos.Select(p => p.Ano));
        Assert.Equal(5958, vinculos.Pontos[^1].Valor);
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("RAIS"));
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("IBGE"));
    }

    [Fact]
    public async Task Analise_da_carreira_com_dados_reais_salvos()
    {
        var resposta = await _http.GetFromJsonAsync<AnaliseCarreiraResponse>(
            "/api/v1/ocupacoes/3222/analise?municipio=3136702&anos=5");

        Assert.True(resposta!.DadosSuficientes);
        Assert.NotNull(resposta.Veredito);
        Assert.Equal("alta", resposta.Veredito.Confianca);
        var indicadores = resposta.Indicadores.ToDictionary(i => i.Codigo);
        Assert.Equal(4.9m, indicadores["crescimento_anual_emprego"].Valor);
        Assert.Equal("ok", indicadores["quociente_locacional"].Status);
        Assert.Equal("ok", indicadores["crescimento_real_salario"].Status);
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("IPCA"));
    }

    [Fact]
    public async Task Analise_do_estado_inteiro_pela_sigla()
    {
        var resposta = await _http.GetFromJsonAsync<AnaliseCarreiraResponse>("/api/v1/ocupacoes/3222/analise?uf=MG");

        Assert.True(resposta!.DadosSuficientes);
        Assert.Equal("estado", resposta.Local.Nivel);
        Assert.Equal("ok", resposta.Indicadores.Single(i => i.Codigo == "quociente_locacional").Status);
    }

    [Fact]
    public async Task Analise_sem_local_e_do_Brasil()
    {
        var resposta = await _http.GetFromJsonAsync<AnaliseCarreiraResponse>("/api/v1/ocupacoes/3222/analise");

        Assert.True(resposta!.DadosSuficientes);
        Assert.Equal("brasil", resposta.Local.Nivel);
        Assert.DoesNotContain(resposta.Indicadores, i => i.Codigo == "quociente_locacional");
    }

    [Fact]
    public async Task Chat_responde_pergunta_livre_com_veredito()
    {
        var resposta = await _http.PostAsJsonAsync("/api/v1/chat",
            new { pergunta = "Vale a pena ser técnico de enfermagem em Juiz de Fora?" });

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await resposta.Content.ReadFromJsonAsync<ChatResponse>();
        Assert.True(corpo!.DadosSuficientes);
        Assert.NotNull(corpo.Veredito);
        Assert.Equal("3136702", corpo.Entendimento!.CodigoMunicipio);
        Assert.False(string.IsNullOrWhiteSpace(corpo.Resposta));
    }

    [Theory]
    [InlineData("")]
    [InlineData("oi")]
    public async Task Chat_com_pergunta_vazia_ou_curta_devolve_400(string pergunta)
    {
        var resposta = await _http.PostAsJsonAsync("/api/v1/chat", new { pergunta });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Analise_sem_dados_e_200_sem_veredito()
    {
        var resposta = await _http.GetFromJsonAsync<AnaliseCarreiraResponse>("/api/v1/ocupacoes/2124/analise?municipio=3136702");

        Assert.False(resposta!.DadosSuficientes);
        Assert.Null(resposta.Veredito);
        Assert.NotNull(resposta.Sugestao);
    }

    [Fact]
    public async Task Ocupacao_sem_dados_na_cidade_e_200_com_sugestao()
    {
        var resposta = await _http.GetAsync("/api/v1/ocupacoes/2124/emprego?municipio=3136702");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await resposta.Content.ReadFromJsonAsync<EmpregoOcupacaoResponse>();
        Assert.False(corpo!.DadosSuficientes);
        Assert.NotNull(corpo.Sugestao);
    }

    [Theory]
    [InlineData("/api/v1/ocupacoes/3222/emprego?municipio=313670")]
    [InlineData("/api/v1/ocupacoes/322205/emprego?municipio=3136702")]
    [InlineData("/api/v1/ocupacoes/3222/emprego?municipio=3136702&anos=30")]
    [InlineData("/api/v1/municipios/313670/perfil")]
    [InlineData("/api/v1/ocupacoes/3222/analise?municipio=31")]
    [InlineData("/api/v1/ocupacoes/3222/analise?municipio=3136702&uf=MG")]
    public async Task Parametros_invalidos_devolvem_400(string url)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/ocupacoes/0000/emprego?municipio=3136702")]
    [InlineData("/api/v1/ocupacoes/3222/emprego?municipio=1100015")]
    [InlineData("/api/v1/municipios/1100015/perfil")]
    public async Task Ocupacao_ou_municipio_inexistente_devolve_404(string url)
    {
        var resposta = await _http.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Perfil_do_municipio_traz_populacao_e_emprego_total()
    {
        var resposta = await _http.GetFromJsonAsync<PerfilMunicipioResponse>("/api/v1/municipios/3136702/perfil");

        var indicadores = resposta!.Indicadores.ToDictionary(i => i.Codigo);
        Assert.Equal(569588, indicadores["populacao"].Valor);
        Assert.Equal(177593, indicadores["empregos_formais"].Valor);
    }

    [Fact]
    public async Task JSON_usa_camelCase()
    {
        var json = await _http.GetStringAsync("/api/v1/municipios?busca=juiz");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement[0].TryGetProperty("codigo", out _));
    }

    [Fact]
    public async Task Health_check_responde()
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/health")).StatusCode);
    }

    // ---- Fase 4: setores e empresas ----

    [Fact]
    public async Task Busca_de_setor_pelo_nome_do_negocio()
    {
        var resposta = await _http.GetFromJsonAsync<List<SetorBuscaDto>>("/api/v1/setores?busca=padaria");

        Assert.Equal("47211", resposta![0].CnaeClasse);
        Assert.Contains("Padaria", resposta[0].TituloEncontrado);
    }

    [Fact]
    public async Task Analise_do_setor_na_cidade_com_dados_reais_salvos()
    {
        var resposta = await _http.GetFromJsonAsync<AnaliseSetorResponse>("/api/v1/setores/47211/analise?municipio=3136702");

        Assert.True(resposta!.DadosSuficientes);
        Assert.NotNull(resposta.Veredito);
        Assert.Equal("47211", resposta.Setor.CnaeClasse);
        Assert.Contains(resposta.Indicadores, i => i.Codigo == "habitantes_por_emprego" && i.Status == "ok");
        Assert.Contains(resposta.Indicadores, i => i.Codigo == "pib_per_capita" && i.Status == "ok");
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("PIB"));
    }

    [Theory]
    [InlineData("/api/v1/setores/4721/analise")]               // classe CNAE com 4 dígitos
    [InlineData("/api/v1/empresas/11222333000182/analise")]    // dígito verificador errado
    [InlineData("/api/v1/empresas/123/analise")]
    public async Task Codigos_invalidos_de_setor_ou_CNPJ_devolvem_400(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync(url)).StatusCode);

    [Fact]
    public async Task Setor_inexistente_devolve_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/v1/setores/99999/analise")).StatusCode);

    [Fact]
    public async Task Analise_de_empresa_mostra_o_mercado_do_setor_sem_socios()
    {
        var resposta = await _http.GetAsync("/api/v1/empresas/11222333000181/analise");
        var json = await resposta.Content.ReadAsStringAsync();
        var analise = JsonSerializer.Deserialize<AnaliseEmpresaResponse>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("11.222.333/0001-81", analise.Empresa.Cnpj);
        Assert.Equal("47211", analise.Mercado.Setor.CnaeClasse);
        Assert.Equal("municipio", analise.Mercado.Local.Nivel);
        Assert.DoesNotContain("FICTICIA", json); // nome do sócio na fixture
        Assert.DoesNotContain("qsa", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CNPJ_que_a_Receita_nao_conhece_devolve_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/v1/empresas/00000000000191/analise")).StatusCode);

    [Fact]
    public async Task Chat_responde_pergunta_de_negocio_com_o_mercado_do_setor()
    {
        var jsonAnterior = _api.Modelo.JsonExtracao;
        _api.Modelo.JsonExtracao =
            """{"intencao":"negocio","ocupacoes":[],"setor":"padaria","municipio":"Juiz de Fora","uf":"MG","regiao":null,"anos":5}""";
        try
        {
            var resposta = await _http.PostAsJsonAsync("/api/v1/chat",
                new { pergunta = "Vale a pena abrir uma padaria em Juiz de Fora?" });

            var corpo = await resposta.Content.ReadFromJsonAsync<ChatResponse>();
            Assert.True(corpo!.DadosSuficientes);
            Assert.Equal("negocio", corpo.Entendimento!.Intencao);
            Assert.Equal("47211", corpo.Entendimento.CnaeClasse);
            Assert.Contains(corpo.Avisos, a => a.Contains("não é recomendação de investimento"));
        }
        finally
        {
            _api.Modelo.JsonExtracao = jsonAnterior;
        }
    }

    // ---- Fase 6: tela ----

    [Fact]
    public async Task Raiz_abre_a_tela_do_chat()
    {
        var resposta = await _http.GetAsync("/");

        resposta.EnsureSuccessStatusCode();
        Assert.Equal("text/html", resposta.Content.Headers.ContentType!.MediaType);
        var html = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("<title>Vale a pena?</title>", html);
        Assert.Contains("app.js", html);
    }

    [Theory]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/estilo.css", "text/css")]
    public async Task Arquivos_da_tela_sao_servidos(string caminho, string tipo)
    {
        var resposta = await _http.GetAsync(caminho);

        resposta.EnsureSuccessStatusCode();
        Assert.Equal(tipo, resposta.Content.Headers.ContentType!.MediaType);
    }
}
