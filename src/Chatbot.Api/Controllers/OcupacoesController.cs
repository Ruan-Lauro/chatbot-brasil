using System.ComponentModel.DataAnnotations;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Chatbot.Api.Controllers;

[Route("api/v1/ocupacoes")]
public sealed class OcupacoesController(
    BuscaService busca, EmpregoOcupacaoService emprego, IAnaliseCarreiraService analise) : ApiControllerBase
{
    /// <summary>
    /// "Vale a pena?": veredito (verde/amarelo/vermelho), confiança, motivos e indicadores, com
    /// salários corrigidos pela inflação. Escolha um local: <c>municipio</c> (código IBGE),
    /// <c>uf</c> (PI, Piauí ou 22) ou <c>regiao</c> (nordeste…); sem nenhum, analisa o Brasil.
    /// A cidade é comparada com o estado e o Brasil; estado e região, com o Brasil.
    /// </summary>
    [HttpGet("{cbo}/analise")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AnaliseCarreiraResponse>> Analise(
        [FromRoute, RegularExpression(@"^\d{4}$", ErrorMessage = "A família CBO deve ter 4 dígitos.")] string cbo,
        [FromQuery] AnaliseQuery query,
        CancellationToken ct) =>
        Responder(await analise.ObterAsync(cbo, query, ct));

    /// <summary>Busca a família CBO pelo nome da profissão.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OcupacaoBuscaDto>>> Buscar([FromQuery] BuscaQuery query, CancellationToken ct) =>
        Ok(await busca.BuscarOcupacoesAsync(query, ct));

    /// <summary>Emprego formal da ocupação no município: séries e indicadores do período.</summary>
    [HttpGet("{cbo}/emprego")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<EmpregoOcupacaoResponse>> Emprego(
        [FromRoute, RegularExpression(@"^\d{4}$", ErrorMessage = "A família CBO deve ter 4 dígitos.")] string cbo,
        [FromQuery] EmpregoQuery query,
        CancellationToken ct) =>
        Responder(await emprego.ObterAsync(cbo, query, ct));
}
