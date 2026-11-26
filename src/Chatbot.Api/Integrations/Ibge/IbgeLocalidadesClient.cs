using System.Text.Json;
using System.Text.Json.Serialization;
using Chatbot.Api.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chatbot.Api.Integrations.Ibge;

/// <summary>API de Localidades do IBGE: lista oficial dos municípios com código de 7 dígitos.</summary>
public sealed class IbgeLocalidadesClient(HttpClient http, TimeProvider relogio, ILogger<IbgeLocalidadesClient>? logger = null)
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteMunicipios
{
    public const string NomeFonte = "IBGE – API de Localidades";

    protected override string Fonte => NomeFonte;

    public Task<ResultadoFonte<IReadOnlyList<Municipio>>> ListarMunicipiosAsync(CancellationToken ct = default) =>
        ConsultarAsync("api/v1/localidades/municipios?view=nivelado", ConverterMunicipios, ct);

    private ResultadoFonte<IReadOnlyList<Municipio>> ConverterMunicipios(string corpo)
    {
        var itens = JsonSerializer.Deserialize<List<MunicipioJson>>(corpo) ?? [];
        IReadOnlyList<Municipio> municipios = itens
            .Select(m => new Municipio(m.Id.ToString(), m.Nome, m.Uf))
            .DistinctBy(m => m.CodigoIbge)
            .ToList();

        return municipios.Count == 0
            ? SemDado<IReadOnlyList<Municipio>>("A lista de municípios veio vazia.")
            : Sucesso(municipios);
    }

    private sealed record MunicipioJson(
        [property: JsonPropertyName("municipio-id")] int Id,
        [property: JsonPropertyName("municipio-nome")] string Nome,
        [property: JsonPropertyName("UF-sigla")] string Uf);
}
