using System.Text.Json;
using System.Text.Json.Serialization;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chatbot.Api.Integrations.DataViva;

/// <summary>
/// Cliente da API do DataViva (api.dataviva.info). Os dados de emprego são a RAIS
/// do Ministério do Trabalho, desde 2006.
/// </summary>
public sealed class DataVivaClient(HttpClient http, TimeProvider relogio, ILogger<DataVivaClient>? logger = null)
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteEmprego, IFonteOcupacoes, IFonteSetores
{
    public const string NomeFonte = "RAIS (Ministério do Trabalho) via DataViva";

    protected override string Fonte => NomeFonte;

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieOcupacaoAsync(
        string cboFamilia, Localidade local, CancellationToken ct = default) =>
        ConsultarAsync(
            $"v1/chart_screen/raisEvolucao?{Recorte(local)}&cbo={cboFamilia}&group_by=cbo",
            corpo => ConverterSerie(corpo, $"A RAIS não registra empregos formais dessa ocupação em {local.Nome}."),
            ct);

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieTotalAsync(Localidade local, CancellationToken ct = default) =>
        ConsultarAsync(
            $"v1/chart_screen/raisEvolucao?{Recorte(local)}&group_by=loc",
            corpo => ConverterSerie(corpo, $"A RAIS não tem dados de emprego formal para {local.Nome}."),
            ct);

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieSetorAsync(
        string cnaeClasse, Localidade local, CancellationToken ct = default) =>
        ConsultarAsync(
            $"v1/chart_screen/raisEvolucao?{Recorte(local)}&cnae={cnaeClasse}&group_by=cnae",
            corpo => ConverterSerie(corpo, $"A RAIS não registra empregos formais nesse setor {local.Em}."),
            ct);

    public Task<ResultadoFonte<IReadOnlyList<SetorCatalogo>>> ListarSetoresAsync(CancellationToken ct = default) =>
        ConsultarAsync("v1/metadados_cnae_classe/traducao/pt", ConverterSetores, ct);

    /// <summary>
    /// Parâmetros de localidade do DataViva: município com 6 dígitos, estado com o código
    /// IBGE da UF, região com o código IBGE (1 a 5) e Brasil como "regiao" sem localidade (a resposta traz as 5 regiões, que somamos).
    /// </summary>
    private static string Recorte(Localidade local) => local.Nivel switch
    {
        NivelLocalidade.Municipio => $"nivel=municipio&loc={local.Codigo[..6]}",
        NivelLocalidade.Estado => $"nivel=estado&loc={local.Codigo}",
        NivelLocalidade.Regiao => $"nivel=regiao&loc={local.Codigo}",
        _ => "nivel=regiao",
    };

    public Task<ResultadoFonte<IReadOnlyList<OcupacaoCatalogo>>> ListarOcupacoesAsync(CancellationToken ct = default) =>
        ConsultarAsync("v1/metadados_ocupacao/traducao/pt", ConverterOcupacoes, ct);

    /// <summary>
    /// O endpoint responde em Server-Sent Events: uma linha <c>data: {"ano": 2024, "itens": [...]}</c> por ano.
    /// </summary>
    private ResultadoFonte<SerieEmprego> ConverterSerie(string corpo, string motivoSemDado)
    {
        var vinculos = new List<PontoSerie>();
        var salarios = new List<PontoSerie>();

        foreach (var linha in corpo.Split('\n'))
        {
            if (!linha.StartsWith("data:", StringComparison.Ordinal)) continue;

            using var json = JsonDocument.Parse(linha["data:".Length..]);
            if (!json.RootElement.TryGetProperty("ano", out var anoJson)) continue; // eventos "start"/"done"

            decimal totalVinculos = 0, totalRemuneracao = 0;
            foreach (var item in json.RootElement.GetProperty("itens").EnumerateArray())
            {
                totalVinculos += item.GetProperty("vinc").GetDecimal();
                totalRemuneracao += item.GetProperty("remun").GetDecimal();
            }

            if (totalVinculos <= 0) continue;

            var ano = anoJson.GetInt32();
            vinculos.Add(new PontoSerie(ano, totalVinculos));
            salarios.Add(new PontoSerie(ano, Math.Round(totalRemuneracao / totalVinculos, 2)));
        }

        if (vinculos.Count == 0) return SemDado<SerieEmprego>(motivoSemDado);

        return Sucesso(new SerieEmprego(
            new SerieTemporal("Empregos formais", "vínculos", vinculos),
            new SerieTemporal("Salário médio mensal", "R$", salarios)));
    }

    private ResultadoFonte<IReadOnlyList<OcupacaoCatalogo>> ConverterOcupacoes(string corpo)
    {
        var itens = JsonSerializer.Deserialize<List<OcupacaoJson>>(corpo) ?? [];
        IReadOnlyList<OcupacaoCatalogo> ocupacoes = itens
            .Where(o => Ocupacao.FamiliaValida(o.CodigoFamilia))
            .Select(o => new OcupacaoCatalogo(o.CodigoOcupacao, o.NomeOcupacao, o.CodigoFamilia, o.NomeFamilia))
            .ToList();

        return ocupacoes.Count == 0
            ? SemDado<IReadOnlyList<OcupacaoCatalogo>>("O catálogo de ocupações veio vazio.")
            : Sucesso(ocupacoes);
    }

    /// <summary>Uma linha por subclasse: a busca acha "padaria" no nome da subclasse e usa a classe.</summary>
    private ResultadoFonte<IReadOnlyList<SetorCatalogo>> ConverterSetores(string corpo)
    {
        var classes = JsonSerializer.Deserialize<List<ClasseCnaeJson>>(corpo) ?? [];
        IReadOnlyList<SetorCatalogo> setores = classes
            .Where(c => Setor.ClasseValida(c.IdClasse))
            .SelectMany(c => (c.Subclasses is { Count: > 0 } subs ? subs : [new SubclasseCnaeJson(c.IdClasse + "00", c.DescricaoClasse)])
                .Select(s => new SetorCatalogo(s.Id, s.Descricao, c.IdClasse, c.DescricaoClasse, c.Secao)))
            .ToList();

        return setores.Count == 0
            ? SemDado<IReadOnlyList<SetorCatalogo>>("O catálogo de setores (CNAE) veio vazio.")
            : Sucesso(setores);
    }

    private sealed record ClasseCnaeJson(
        [property: JsonPropertyName("id_classe")] string IdClasse,
        [property: JsonPropertyName("descricao_classe")] string DescricaoClasse,
        [property: JsonPropertyName("id_secao")] string Secao,
        [property: JsonPropertyName("subclasses")] List<SubclasseCnaeJson>? Subclasses);

    private sealed record SubclasseCnaeJson(
        [property: JsonPropertyName("id_subclasse")] string Id,
        [property: JsonPropertyName("descricao_subclasse")] string Descricao);

    private sealed record OcupacaoJson(
        [property: JsonPropertyName("cd_ocupacao")] string CodigoOcupacao,
        [property: JsonPropertyName("ds_ocupacao")] string NomeOcupacao,
        [property: JsonPropertyName("cd_familia")] string CodigoFamilia,
        [property: JsonPropertyName("ds_familia")] string NomeFamilia);
}
