using System.ComponentModel.DataAnnotations;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Chatbot.Api.Controllers;

[Route("api/v1/setores")]
public sealed class SetoresController(BuscaService busca, IAnaliseSetorService analise) : ApiControllerBase
{
    /// <summary>Busca a classe CNAE pelo tipo de negócio ("padaria", "cabeleireiro", "restaurante").</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<SetorBuscaDto>>> Buscar([FromQuery] BuscaQuery query, CancellationToken ct) =>
        Ok(await busca.BuscarSetoresAsync(query, ct));

    /// <summary>
    /// "Vale a pena abrir esse negócio aqui?": tendência do emprego no setor, habitantes por
    /// emprego e renda (comércio e serviços) ou concentração (indústria e outros), comparados com
    /// o Brasil. Lugar: <c>municipio</c>, <c>uf</c> ou <c>regiao</c>; sem nenhum, o Brasil.
    /// Análise educativa do mercado, não é recomendação de investimento.
    /// </summary>
    [HttpGet("{cnae}/analise")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AnaliseSetorResponse>> Analise(
        [FromRoute, RegularExpression(@"^\d{5}$", ErrorMessage = "A classe CNAE deve ter 5 dígitos (ex.: 47211).")] string cnae,
        [FromQuery] AnaliseQuery query,
        CancellationToken ct) =>
        Responder(await analise.ObterAsync(cnae, query, ct));
}
