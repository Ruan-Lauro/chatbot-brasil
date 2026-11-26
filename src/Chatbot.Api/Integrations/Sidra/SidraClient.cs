using System.Globalization;
using System.Text.Json;
using Chatbot.Api.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chatbot.Api.Integrations.Sidra;

/// <summary>
/// Cliente da API de agregados do IBGE (a mesma base do SIDRA).
/// Tabela 6579 = estimativa de população residente; variável 9324.
/// </summary>
public sealed class SidraClient(HttpClient http, TimeProvider relogio, ILogger<SidraClient>? logger = null)
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteDemografia
{
    public const string NomeFonte = "IBGE – estimativa de população (SIDRA, tabela 6579)";
    private const int AnosDeHistorico = 20;

    protected override string Fonte => NomeFonte;

    public Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Municipio municipio, CancellationToken ct = default) =>
        ConsultarAsync(
            $"api/v3/agregados/6579/periodos/-{AnosDeHistorico}/variaveis/9324?localidades=N6[{municipio.CodigoIbge}]",
            ConverterPopulacao,
            ct);

    private ResultadoFonte<SerieTemporal> ConverterPopulacao(string corpo)
    {
        using var json = JsonDocument.Parse(corpo);
        var pontos = new List<PontoSerie>();

        foreach (var variavel in json.RootElement.EnumerateArray())
        foreach (var resultado in variavel.GetProperty("resultados").EnumerateArray())
        foreach (var serie in resultado.GetProperty("series").EnumerateArray())
        foreach (var valor in serie.GetProperty("serie").EnumerateObject())
        {
            // O SIDRA usa "...", "-" e "X" para valores ausentes ou sigilosos.
            if (int.TryParse(valor.Name, out var ano) &&
                decimal.TryParse(valor.Value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var pessoas))
            {
                pontos.Add(new PontoSerie(ano, pessoas));
            }
        }

        return pontos.Count == 0
            ? SemDado<SerieTemporal>("O IBGE não tem estimativa de população para esse município.")
            : Sucesso(new SerieTemporal("População estimada", "pessoas", pontos));
    }
}
