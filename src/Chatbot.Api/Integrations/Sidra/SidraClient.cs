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
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteDemografia, IFonteInflacao
{
    public const string NomeFonte = "IBGE – estimativa de população (SIDRA, tabela 6579)";
    public const string NomeFonteIpca = "IBGE – IPCA (SIDRA, tabela 1737)";
    private const int AnosDeHistorico = 20;
    private const int MesesDeIpca = 300; // 25 anos: cobre toda a RAIS do DataViva (desde 2006)

    protected override string Fonte => NomeFonte;

    public Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Municipio municipio, CancellationToken ct = default) =>
        ConsultarAsync(
            $"api/v3/agregados/6579/periodos/-{AnosDeHistorico}/variaveis/9324?localidades=N6[{municipio.CodigoIbge}]",
            ConverterPopulacao,
            ct);

    public Task<ResultadoFonte<SerieTemporal>> ObterIpcaAnualAsync(CancellationToken ct = default) =>
        ConsultarAsync(
            $"api/v3/agregados/1737/periodos/-{MesesDeIpca}/variaveis/2266?localidades=N1[all]",
            ConverterIpca,
            ct,
            NomeFonteIpca);

    private ResultadoFonte<SerieTemporal> ConverterPopulacao(string corpo)
    {
        var pontos = LerValores(corpo)
            .Where(v => v.Periodo.Length == 4)
            .Select(v => new PontoSerie(int.Parse(v.Periodo), v.Valor))
            .ToList();

        return pontos.Count == 0
            ? SemDado<SerieTemporal>("O IBGE não tem estimativa de população para esse município.")
            : Sucesso(new SerieTemporal("População estimada", "pessoas", pontos));
    }

    /// <summary>Períodos mensais (AAAAMM) viram a média anual; anos incompletos ficam de fora.</summary>
    private ResultadoFonte<SerieTemporal> ConverterIpca(string corpo)
    {
        var pontos = LerValores(corpo)
            .Where(v => v.Periodo.Length == 6)
            .GroupBy(v => int.Parse(v.Periodo[..4]))
            .Where(ano => ano.Count() == 12)
            .Select(ano => new PontoSerie(ano.Key, ano.Average(v => v.Valor)))
            .ToList();

        return pontos.Count == 0
            ? SemDado<SerieTemporal>("O IBGE não retornou o IPCA.", NomeFonteIpca)
            : Sucesso(new SerieTemporal("IPCA (média anual do número-índice)", "índice", pontos), NomeFonteIpca);
    }

    /// <summary>Lê todos os pares período → valor da resposta da API de agregados.</summary>
    private static List<(string Periodo, decimal Valor)> LerValores(string corpo)
    {
        using var json = JsonDocument.Parse(corpo);
        var valores = new List<(string, decimal)>();

        foreach (var variavel in json.RootElement.EnumerateArray())
        foreach (var resultado in variavel.GetProperty("resultados").EnumerateArray())
        foreach (var serie in resultado.GetProperty("series").EnumerateArray())
        foreach (var item in serie.GetProperty("serie").EnumerateObject())
        {
            // O SIDRA usa "...", "-" e "X" para valores ausentes ou sigilosos.
            if (item.Name.All(char.IsAsciiDigit) &&
                decimal.TryParse(item.Value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var valor))
            {
                valores.Add((item.Name, valor));
            }
        }

        return valores;
    }
}
