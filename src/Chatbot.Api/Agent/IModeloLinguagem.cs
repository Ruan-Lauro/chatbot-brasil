using System.Text.Json;

namespace Chatbot.Api.Agent;

/// <summary>Uma mensagem da conversa enviada ao modelo. Papel: "user" ou "assistant".</summary>
public sealed record MensagemModelo(string Papel, string Texto);

/// <summary>
/// Pedido ao modelo de linguagem. Quando <see cref="Esquema"/> é informado, o modelo é
/// obrigado a responder um JSON nesse formato (saída estruturada).
/// </summary>
public sealed record PedidoModelo(
    string Sistema,
    IReadOnlyList<MensagemModelo> Mensagens,
    JsonElement? Esquema = null,
    int MaxTokens = 400);

public sealed record RespostaModelo(string Texto, int TokensEntrada, int TokensSaida, TimeSpan Duracao);

/// <summary>
/// Contrato com o modelo de IA. O agente depende só disto: a implementação pode ser o
/// Ollama local (desenvolvimento) ou a API da Anthropic (versão pública), trocada na configuração.
/// </summary>
public interface IModeloLinguagem
{
    /// <summary>Nome do modelo, para registro e transparência.</summary>
    string Nome { get; }

    /// <exception cref="ModeloIndisponivelException">O modelo não respondeu.</exception>
    Task<RespostaModelo> GerarAsync(PedidoModelo pedido, CancellationToken ct = default);
}

/// <summary>O modelo de IA está fora do ar, demorou demais ou respondeu com erro.</summary>
public class ModeloIndisponivelException(string mensagem, Exception? interna = null)
    : Exception(mensagem, interna);

/// <summary>O gasto do dia com a IA paga chegou ao teto configurado (<c>Ia:TetoDiarioUsd</c>).</summary>
public sealed class TetoDeGastoAtingidoException(decimal tetoUsd)
    : ModeloIndisponivelException($"Teto diário de gasto com IA atingido (US$ {tetoUsd:0.00}).")
{
    public decimal TetoUsd { get; } = tetoUsd;
}
