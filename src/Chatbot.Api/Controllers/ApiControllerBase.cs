using Chatbot.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Chatbot.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Traduz o status do caso de uso para HTTP (200, 404 ou 503 com ProblemDetails).</summary>
    protected ActionResult<T> Responder<T>(ResultadoServico<T> resultado) => resultado.Status switch
    {
        StatusServico.Ok => Ok(resultado.Valor),
        StatusServico.NaoEncontrado => Problem(resultado.Mensagem, statusCode: StatusCodes.Status404NotFound, title: "Não encontrado"),
        _ => Problem(resultado.Mensagem, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Fonte de dados indisponível"),
    };
}
