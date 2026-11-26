using System.Net;
using System.Text.Json;
using Anthropic;
using Chatbot.Api.Agent;
using Chatbot.Api.Configuration;
using Chatbot.Tests.Apoio;
using Microsoft.Extensions.Options;

namespace Chatbot.Tests.Agent;

public class AnthropicModeloLinguagemTests
{
    private static AnthropicModeloLinguagem Criar(HttpFalso http) =>
        new(new AnthropicClient { ApiKey = "chave-de-teste", HttpClient = http.CriarCliente("https://api.anthropic.com/"), MaxRetries = 0 },
            Options.Create(new IaOptions { ModeloAnthropic = "claude-opus-5-5" }));

    private static PedidoModelo Pedido(JsonElement? esquema = null) =>
        new("Você é um extrator.", [new MensagemModelo("user", "Vale a pena ser técnico de enfermagem em Picos?")], esquema, MaxTokens: 200);

    private static JsonElement Esquema() =>
        JsonDocument.Parse("""{"type":"object","properties":{"intencao":{"type":"string"}},"required":["intencao"]}""").RootElement.Clone();

    [Fact]
    public async Task Envia_modelo_sistema_mensagem_e_esforco_baixo()
    {
        var http = HttpFalso.ComArquivo("anthropic_resposta.json");

        await Criar(http).GerarAsync(Pedido());

        using var corpo = JsonDocument.Parse(Assert.Single(http.CorposEnviados));
        var raiz = corpo.RootElement;
        Assert.Equal("claude-opus-5-5", raiz.GetProperty("model").GetString());
        Assert.Contains("extrator", raiz.GetProperty("system").ToString());
        Assert.Equal("user", raiz.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("low", raiz.GetProperty("output_config").GetProperty("effort").GetString());
        // O raciocínio conta no limite de tokens: o limite enviado é bem maior que o do pedido.
        Assert.True(raiz.GetProperty("max_tokens").GetInt32() >= 2000);
    }

    [Fact]
    public async Task Ativa_o_fallback_de_recusa_no_servidor()
    {
        var http = HttpFalso.ComArquivo("anthropic_resposta.json");

        await Criar(http).GerarAsync(Pedido());

        using var corpo = JsonDocument.Parse(http.CorposEnviados[0]);
        Assert.Equal("default", corpo.RootElement.GetProperty("fallbacks").GetString());
    }

    [Fact]
    public async Task Esquema_vira_saida_estruturada_json_schema()
    {
        var http = HttpFalso.ComArquivo("anthropic_resposta.json");

        await Criar(http).GerarAsync(Pedido(Esquema()));

        using var corpo = JsonDocument.Parse(http.CorposEnviados[0]);
        var formato = corpo.RootElement.GetProperty("output_config").GetProperty("format");
        Assert.Equal("json_schema", formato.GetProperty("type").GetString());
        Assert.Equal("object", formato.GetProperty("schema").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Le_o_texto_e_os_tokens_da_resposta()
    {
        var resposta = await Criar(HttpFalso.ComArquivo("anthropic_resposta.json")).GerarAsync(Pedido(Esquema()));

        Assert.Contains("\"Picos\"", resposta.Texto);
        Assert.Equal(412, resposta.TokensEntrada);
        Assert.Equal(38, resposta.TokensSaida);
    }

    [Fact]
    public async Task Recusa_do_modelo_vira_ModeloIndisponivel()
    {
        var recusa = Fixtures.Ler("anthropic_resposta.json").Replace("\"end_turn\"", "\"refusal\"");

        await Assert.ThrowsAsync<ModeloIndisponivelException>(
            () => Criar(HttpFalso.ComConteudo(recusa)).GerarAsync(Pedido()));
    }

    [Fact]
    public async Task Chave_invalida_vira_ModeloIndisponivel_com_mensagem_clara()
    {
        var erro = await Assert.ThrowsAsync<ModeloIndisponivelException>(
            () => Criar(HttpFalso.ComStatus(HttpStatusCode.Unauthorized)).GerarAsync(Pedido()));

        Assert.Contains("chave", erro.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Falha_de_rede_vira_ModeloIndisponivel()
    {
        await Assert.ThrowsAsync<ModeloIndisponivelException>(
            () => Criar(HttpFalso.ComExcecao(new HttpRequestException("sem internet"))).GerarAsync(Pedido()));
    }
}
