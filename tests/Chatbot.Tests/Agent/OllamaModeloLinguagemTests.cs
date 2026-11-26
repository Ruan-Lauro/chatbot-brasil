using System.Net;
using System.Text.Json;
using Chatbot.Api.Agent;
using Chatbot.Api.Configuration;
using Chatbot.Tests.Apoio;
using Microsoft.Extensions.Options;

namespace Chatbot.Tests.Agent;

public class OllamaModeloLinguagemTests
{
    private static OllamaModeloLinguagem Criar(HttpFalso http, bool raciocinio = false) =>
        new(http.CriarCliente("http://localhost:11434/"),
            Options.Create(new IaOptions { ModeloOllama = "qwen3.5:4b", Raciocinio = raciocinio }));

    private static PedidoModelo Pedido(JsonElement? esquema = null) =>
        new("Você é um extrator.", [new MensagemModelo("user", "Vale a pena ser caixa em BH?")], esquema, MaxTokens: 200);

    [Fact]
    public async Task Envia_modelo_mensagens_e_desliga_raciocinio_e_streaming()
    {
        var http = HttpFalso.ComArquivo("ollama_extracao.json");

        await Criar(http).GerarAsync(Pedido());

        Assert.Contains("api/chat", Assert.Single(http.UrlsChamadas));
        using var corpo = JsonDocument.Parse(Assert.Single(http.CorposEnviados));
        var raiz = corpo.RootElement;
        Assert.Equal("qwen3.5:4b", raiz.GetProperty("model").GetString());
        Assert.False(raiz.GetProperty("stream").GetBoolean());
        Assert.False(raiz.GetProperty("think").GetBoolean());
        Assert.Equal(0, raiz.GetProperty("options").GetProperty("temperature").GetDouble());
        Assert.Equal(200, raiz.GetProperty("options").GetProperty("num_predict").GetInt32());
        var mensagens = raiz.GetProperty("messages");
        Assert.Equal("system", mensagens[0].GetProperty("role").GetString());
        Assert.Equal("user", mensagens[1].GetProperty("role").GetString());
        Assert.False(raiz.TryGetProperty("format", out _));
    }

    [Fact]
    public async Task Envia_o_esquema_JSON_no_campo_format_quando_informado()
    {
        var http = HttpFalso.ComArquivo("ollama_extracao.json");
        using var esquema = JsonDocument.Parse("""{"type":"object","properties":{"a":{"type":"string"}}}""");

        await Criar(http).GerarAsync(Pedido(esquema.RootElement.Clone()));

        using var corpo = JsonDocument.Parse(http.CorposEnviados[0]);
        Assert.Equal("object", corpo.RootElement.GetProperty("format").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Le_o_texto_e_os_tokens_da_resposta_real()
    {
        var resposta = await Criar(HttpFalso.ComArquivo("ollama_extracao.json")).GerarAsync(Pedido());

        Assert.Contains("\"Belo Horizonte\"", resposta.Texto);
        Assert.Equal(122, resposta.TokensEntrada);
        Assert.Equal(57, resposta.TokensSaida);
        Assert.True(resposta.Duracao > TimeSpan.Zero);
    }

    [Fact]
    public async Task Ollama_fora_do_ar_vira_ModeloIndisponivel()
    {
        var http = HttpFalso.ComExcecao(new HttpRequestException("conexão recusada"));

        await Assert.ThrowsAsync<ModeloIndisponivelException>(() => Criar(http).GerarAsync(Pedido()));
    }

    [Fact]
    public async Task Erro_HTTP_vira_ModeloIndisponivel()
    {
        await Assert.ThrowsAsync<ModeloIndisponivelException>(
            () => Criar(HttpFalso.ComStatus(HttpStatusCode.NotFound)).GerarAsync(Pedido()));
    }

    [Fact]
    public async Task Tempo_esgotado_vira_ModeloIndisponivel()
    {
        var http = HttpFalso.ComExcecao(new TaskCanceledException("timeout"));

        await Assert.ThrowsAsync<ModeloIndisponivelException>(() => Criar(http).GerarAsync(Pedido()));
    }
}
