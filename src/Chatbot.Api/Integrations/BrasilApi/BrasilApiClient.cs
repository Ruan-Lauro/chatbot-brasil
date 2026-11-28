using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chatbot.Api.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chatbot.Api.Integrations.BrasilApi;

/// <summary>
/// Cliente da BrasilAPI (brasilapi.com.br), que repassa o cadastro público de CNPJ da Receita
/// Federal. Só lê o que a análise de mercado usa: a lista de sócios (QSA) nem é desserializada,
/// por ser dado pessoal (LGPD).
/// </summary>
public sealed class BrasilApiClient(HttpClient http, TimeProvider relogio, ILogger<BrasilApiClient>? logger = null)
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteEmpresas
{
    public const string NomeFonte = "Receita Federal – cadastro de CNPJ (via BrasilAPI)";

    protected override string Fonte => NomeFonte;

    private static readonly Dictionary<HttpStatusCode, string> NaoExiste = new()
    {
        [HttpStatusCode.NotFound] = "O CNPJ não foi encontrado no cadastro da Receita Federal.",
        [HttpStatusCode.BadRequest] = "A Receita Federal não reconhece esse número de CNPJ.",
    };

    public Task<ResultadoFonte<Empresa>> ObterEmpresaAsync(string cnpj, CancellationToken ct = default) =>
        ConsultarAsync($"api/cnpj/v1/{cnpj}", Converter, ct, semDadoQuando: NaoExiste);

    private ResultadoFonte<Empresa> Converter(string corpo)
    {
        var j = JsonSerializer.Deserialize<CnpjJson>(corpo)
                ?? throw new JsonException("Resposta vazia da BrasilAPI.");

        return Sucesso(new Empresa(
            j.Cnpj,
            j.RazaoSocial,
            string.IsNullOrWhiteSpace(j.NomeFantasia) ? null : j.NomeFantasia,
            j.Situacao ?? "",
            Empresa.SubclasseCnae(j.CnaeFiscal),
            j.CnaeDescricao ?? "",
            j.CodigoMunicipioIbge is > 0 ? j.CodigoMunicipioIbge.Value.ToString(CultureInfo.InvariantCulture) : null,
            j.Municipio ?? "",
            j.Uf ?? "",
            string.IsNullOrWhiteSpace(j.Porte) ? null : j.Porte,
            DateOnly.TryParse(j.InicioAtividade, CultureInfo.InvariantCulture, out var abertura) ? abertura : null,
            j.MatrizFilial == 1));
    }

    /// <summary>Só os campos usados; "qsa" (sócios) fica de fora de propósito.</summary>
    private sealed record CnpjJson(
        [property: JsonPropertyName("cnpj")] string Cnpj,
        [property: JsonPropertyName("razao_social")] string RazaoSocial,
        [property: JsonPropertyName("nome_fantasia")] string? NomeFantasia,
        [property: JsonPropertyName("descricao_situacao_cadastral")] string? Situacao,
        [property: JsonPropertyName("cnae_fiscal")] long CnaeFiscal,
        [property: JsonPropertyName("cnae_fiscal_descricao")] string? CnaeDescricao,
        [property: JsonPropertyName("codigo_municipio_ibge")] long? CodigoMunicipioIbge,
        [property: JsonPropertyName("municipio")] string? Municipio,
        [property: JsonPropertyName("uf")] string? Uf,
        [property: JsonPropertyName("porte")] string? Porte,
        [property: JsonPropertyName("data_inicio_atividade")] string? InicioAtividade,
        [property: JsonPropertyName("identificador_matriz_filial")] int? MatrizFilial);
}
