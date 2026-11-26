using System.Diagnostics;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Chatbot.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Chatbot.Api.Agent;

/// <summary>
/// Modelo na nuvem via API da Anthropic (SDK oficial <c>Anthropic</c>). Mais rápido e preciso
/// que a IA local, mas pago por uso. Usa esforço baixo (tarefas simples), saída estruturada
/// quando há esquema e o fallback de recusa no servidor.
/// </summary>
public sealed class AnthropicModeloLinguagem(
    AnthropicClient cliente, IOptions<IaOptions> opcoes, ILogger<AnthropicModeloLinguagem>? logger = null) : IModeloLinguagem
{
    /// <summary>O raciocínio do modelo conta no limite de tokens; um limite apertado cortaria a resposta.</summary>
    private const int MaxTokensMinimo = 4000;

    private readonly IaOptions _opcoes = opcoes.Value;

    public string Nome => $"Anthropic/{_opcoes.ModeloAnthropic}";

    public async Task<RespostaModelo> GerarAsync(PedidoModelo pedido, CancellationToken ct = default)
    {
        var mensagens = new List<BetaMessageParam>();
        foreach (var m in pedido.Mensagens)
        {
            if (m.Papel == "assistant")
                mensagens.Add(new BetaAssistantMessageParam { Content = m.Texto });
            else
                mensagens.Add(new BetaUserMessageParam { Content = m.Texto });
        }

        var parametros = new MessageCreateParams
        {
            Model = _opcoes.ModeloAnthropic,
            MaxTokens = Math.Max(pedido.MaxTokens * 4, MaxTokensMinimo),
            // Se o modelo recusar por política de segurança, a API refaz a chamada em outro modelo.
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            System = pedido.Sistema,
            Messages = mensagens,
            OutputConfig = pedido.Esquema is { } esquema
                ? new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = ParaDicionario(esquema) } }
                : new BetaOutputConfig { Effort = Effort.Low },
        };

        var relogio = Stopwatch.StartNew();
        try
        {
            var resposta = await cliente.Beta.Messages.Create(parametros, ct);

            if (resposta.StopReason == "refusal")
                throw new ModeloIndisponivelException("O modelo recusou responder a esta pergunta.");

            var texto = string.Concat(resposta.Content
                .Select(b => b.TryPickText(out var t) ? t.Text : ""));

            var (entrada, saida) = ((int)resposta.Usage.InputTokens, (int)resposta.Usage.OutputTokens);
            logger?.LogInformation("{Modelo}: {Entrada} tokens de entrada, {Saida} de saída, {Ms} ms",
                Nome, entrada, saida, relogio.ElapsedMilliseconds);

            return new RespostaModelo(texto, entrada, saida, relogio.Elapsed);
        }
        catch (AnthropicUnauthorizedException ex)
        {
            throw new ModeloIndisponivelException(
                "A chave da API da Anthropic é inválida ou não foi configurada (Ia:ChaveAnthropic).", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new ModeloIndisponivelException("Limite de uso da API da Anthropic atingido. Tente de novo em instantes.", ex);
        }
        catch (AnthropicApiException ex)
        {
            throw new ModeloIndisponivelException($"A API da Anthropic respondeu com erro: {ex.Message}", ex);
        }
        catch (AnthropicIOException ex)
        {
            throw new ModeloIndisponivelException("Não foi possível conectar à API da Anthropic.", ex);
        }
        catch (AnthropicException ex)
        {
            throw new ModeloIndisponivelException($"Falha ao chamar a API da Anthropic: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ModeloIndisponivelException("A API da Anthropic demorou demais para responder.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ModeloIndisponivelException("Não foi possível conectar à API da Anthropic.", ex);
        }
    }

    private static Dictionary<string, JsonElement> ParaDicionario(JsonElement esquema) =>
        esquema.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
}
