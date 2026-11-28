using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Chatbot.Api.Controllers;

[Route("api/v1/empresas")]
public sealed class EmpresasController(IAnaliseEmpresaService analise) : ApiControllerBase
{
    /// <summary>
    /// Mercado do setor de uma empresa: lê o cadastro público do CNPJ (atividade principal e
    /// cidade) e analisa o setor nessa cidade. Informe só os 14 dígitos. Os sócios não são
    /// exibidos (LGPD) e a análise não avalia a empresa nem recomenda investimento.
    /// </summary>
    [HttpGet("{cnpj}/analise")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AnaliseEmpresaResponse>> Analise([FromRoute, CnpjValido] string cnpj, CancellationToken ct) =>
        Responder(await analise.ObterAsync(cnpj, ct));
}
