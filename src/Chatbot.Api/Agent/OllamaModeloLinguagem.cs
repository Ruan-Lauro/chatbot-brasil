using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Chatbot.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Chatbot.Api.Agent;

/// <summary>
/// Modelo local via Ollama (<c>POST /api/chat</c>). Sem custo; roda na CPU da máquina.
/// Temperatura 0 para respostas estáveis e raciocínio desligado para ficar mais rápido.
/// </summary>
public sealed class OllamaModeloLinguagem(HttpClient http, IOptions<IaOptions> opcoes) : IModeloLinguagem
{
    private readonly IaOptions _opcoes = opcoes.Value;

    public string Nome => $"Ollama/{_opcoes.ModeloOllama}";

    public async Task<RespostaModelo> GerarAsync(PedidoModelo pedido, CancellationToken ct = default)
    {
        var mensagens = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = pedido.Sistema } };
        foreach (var m in pedido.Mensagens)
            mensagens.Add(new JsonObject { ["role"] = m.Papel, ["content"] = m.Texto });

        var corpo = new JsonObject
        {
            ["model"] = _opcoes.ModeloOllama,
            ["stream"] = false,
            ["think"] = _opcoes.Raciocinio,
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_predict"] = pedido.MaxTokens },
            ["messages"] = mensagens,
        };
        if (pedido.Esquema is { } esquema)
            corpo["format"] = JsonNode.Parse(esquema.GetRawText());

        try
        {
            using var resposta = await http.PostAsJsonAsync("api/chat", corpo, ct);
            if (!resposta.IsSuccessStatusCode)
            {
                var detalhe = await resposta.Content.ReadAsStringAsync(ct);
                throw new ModeloIndisponivelException(
                    $"O Ollama respondeu HTTP {(int)resposta.StatusCode}. O modelo '{_opcoes.ModeloOllama}' está instalado? ({detalhe})");
            }

            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));
            var raiz = json.RootElement;
            return new RespostaModelo(
                raiz.GetProperty("message").GetProperty("content").GetString() ?? "",
                Inteiro(raiz, "prompt_eval_count"),
                Inteiro(raiz, "eval_count"),
                TimeSpan.FromMilliseconds(Inteiro64(raiz, "total_duration") / 1_000_000.0));
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ModeloIndisponivelException("O modelo de IA demorou demais para responder.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ModeloIndisponivelException("Não foi possível conectar ao Ollama. Ele está aberto?", ex);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ModeloIndisponivelException("O Ollama respondeu em um formato inesperado.", ex);
        }
    }

    private static int Inteiro(JsonElement raiz, string campo) =>
        raiz.TryGetProperty(campo, out var v) && v.TryGetInt32(out var n) ? n : 0;

    private static long Inteiro64(JsonElement raiz, string campo) =>
        raiz.TryGetProperty(campo, out var v) && v.TryGetInt64(out var n) ? n : 0;
}
