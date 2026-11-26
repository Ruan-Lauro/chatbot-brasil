using System.ComponentModel.DataAnnotations;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Chatbot.Api.Controllers;

[Route("api/v1/municipios")]
public sealed class MunicipiosController(BuscaService busca, PerfilMunicipioService perfil) : ApiControllerBase
{
    /// <summary>Busca municípios pelo nome (sem acento e sem diferenciar maiúsculas).</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<MunicipioDto>>> Buscar([FromQuery] BuscaQuery query, CancellationToken ct) =>
        Ok(await busca.BuscarMunicipiosAsync(query, ct));

    /// <summary>População e mercado de trabalho formal do município.</summary>
    [HttpGet("{codigo}/perfil")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PerfilMunicipioResponse>> Perfil(
        [FromRoute, RegularExpression(@"^\d{7}$", ErrorMessage = "O código IBGE deve ter 7 dígitos.")] string codigo,
        CancellationToken ct) =>
        Responder(await perfil.ObterAsync(codigo, ct));
}
