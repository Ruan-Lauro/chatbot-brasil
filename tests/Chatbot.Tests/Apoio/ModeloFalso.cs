using Chatbot.Api.Agent;

namespace Chatbot.Tests.Apoio;

/// <summary>
/// IA falsa para os testes de ponta a ponta: responde a extração com um JSON fixo e a
/// redação repetindo os fatos que recebeu (portanto sem inventar números).
/// </summary>
public sealed class ModeloFalso : IModeloLinguagem
{
    public string Nome => "Falso";

    public string JsonExtracao { get; set; } =
        """{"intencao":"carreira","ocupacoes":["Técnico de enfermagem"],"municipio":"Juiz de Fora","uf":"MG","anos":5}""";

    public Task<RespostaModelo> GerarAsync(PedidoModelo pedido, CancellationToken ct = default)
    {
        var texto = pedido.Esquema.HasValue
            ? JsonExtracao
            : "Resumo: " + pedido.Mensagens[^1].Texto.Split('\n').FirstOrDefault(l => l.StartsWith("- "), "");
        return Task.FromResult(new RespostaModelo(texto, 10, 10, TimeSpan.FromMilliseconds(1)));
    }
}
