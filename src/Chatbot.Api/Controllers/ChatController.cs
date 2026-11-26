using Chatbot.Api.Agent;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Chatbot.Api.Controllers;

[Route("api/v1/chat")]
public sealed class ChatController(AgenteChat agente) : ApiControllerBase
{
    public const string PoliticaLimite = "chat";

    /// <summary>
    /// Pergunta livre, ex.: "Vale a pena ser técnico de enfermagem em Juiz de Fora?".
    /// A IA entende a pergunta, o sistema calcula a análise e a IA explica o resultado.
    /// Com a IA local (CPU), a resposta leva de 20 a 60 segundos.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(PoliticaLimite)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ChatResponse>> Perguntar([FromBody] ChatRequest pedido, CancellationToken ct) =>
        Responder(await agente.ResponderAsync(pedido, ct));
}
