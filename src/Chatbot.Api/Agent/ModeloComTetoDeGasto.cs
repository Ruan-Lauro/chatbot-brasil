using Chatbot.Api.Data;

namespace Chatbot.Api.Agent;

/// <summary>
/// Preços oficiais da API da Anthropic, em dólares por milhão de tokens (entrada, saída).
/// A IA local (Ollama) não tem custo. Modelo desconhecido usa o preço mais alto da tabela,
/// para o teto errar para o lado seguro.
/// </summary>
public static class PrecosIa
{
    private static readonly (string Prefixo, decimal Entrada, decimal Saida)[] Tabela =
    [
        ("Anthropic/claude-opus-5-5", 4m, 20m),
        ("Anthropic/claude-sonnet-5-5", 2m, 10m),
        ("Anthropic/claude-haiku-5-5", 0.10m, 0.50m),
    ];

    public static (decimal Entrada, decimal Saida) PorMilhao(string modelo)
    {
        if (modelo.StartsWith("Ollama/", StringComparison.OrdinalIgnoreCase)) return (0m, 0m);
        var preco = Tabela.FirstOrDefault(p => modelo.StartsWith(p.Prefixo, StringComparison.OrdinalIgnoreCase));
        return preco.Prefixo is null ? (Tabela.Max(p => p.Entrada), Tabela.Max(p => p.Saida)) : (preco.Entrada, preco.Saida);
    }

    public static decimal Custo(string modelo, int tokensEntrada, int tokensSaida)
    {
        var (entrada, saida) = PorMilhao(modelo);
        return (tokensEntrada * entrada + tokensSaida * saida) / 1_000_000m;
    }
}

/// <summary>
/// Decorator do modelo de IA: antes de cada chamada confere o gasto do dia e, acima do teto,
/// não chama a IA (o chat responde indisponível e as rotas de análise continuam funcionando).
/// Depois de cada chamada, registra os tokens e o custo estimado. O agente não sabe que existe teto.
/// </summary>
public sealed class ModeloComTetoDeGasto(IModeloLinguagem interno, IRegistroUsoIa registro, decimal tetoDiarioUsd, TimeProvider relogio)
    : IModeloLinguagem
{
    /// <summary>O "dia" do teto é o de Brasília (UTC−3), não o do servidor.</summary>
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    public string Nome => interno.Nome;

    /// <summary>O modelo de verdade (Ollama ou Anthropic), sem o teto.</summary>
    public IModeloLinguagem Interno => interno;

    public async Task<RespostaModelo> GerarAsync(PedidoModelo pedido, CancellationToken ct = default)
    {
        var dia = DateOnly.FromDateTime(relogio.GetUtcNow().ToOffset(Brasilia).DateTime);
        if (await registro.GastoDoDiaAsync(dia, ct) >= tetoDiarioUsd)
            throw new TetoDeGastoAtingidoException(tetoDiarioUsd);

        var resposta = await interno.GerarAsync(pedido, ct);
        await registro.RegistrarAsync(dia, interno.Nome, resposta.TokensEntrada, resposta.TokensSaida,
            PrecosIa.Custo(interno.Nome, resposta.TokensEntrada, resposta.TokensSaida), ct);
        return resposta;
    }
}
