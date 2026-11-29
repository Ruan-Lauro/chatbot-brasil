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
    : ClienteHttpBase(http, relogio, (ILogger?)logger ?? NullLogger.Instance), IFonteDemografia, IFonteInflacao, IFonteRenda, IFonteEstabelecimentos
{
    public const string NomeFonte = "IBGE – estimativa de população (SIDRA, tabela 6579)";
    public const string NomeFonteIpca = "IBGE – IPCA (SIDRA, tabela 1737)";
    public const string NomeFontePib = "IBGE – PIB dos municípios (SIDRA, tabela 5938)";
    public const string NomeFonteCempre = "IBGE – Cadastro Central de Empresas (CEMPRE, SIDRA tabela 9528)";
    private const int AnosDeHistorico = 20;
    private const int MesesDeIpca = 300; // 25 anos: cobre toda a RAIS do DataViva (desde 2006)

    protected override string Fonte => NomeFonte;

    public Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Localidade local, CancellationToken ct = default) =>
        ConsultarAsync(
            $"api/v3/agregados/6579/periodos/-{AnosDeHistorico}/variaveis/9324?localidades={Nivel(local)}",
            ConverterPopulacao,
            ct);

    /// <summary>Tabela 5938, variável 37: PIB a preços correntes, em mil reais (vira reais).</summary>
    public Task<ResultadoFonte<SerieTemporal>> ObterPibAsync(Localidade local, CancellationToken ct = default) =>
        ConsultarAsync(
            $"api/v3/agregados/5938/periodos/-{AnosDeHistorico}/variaveis/37?localidades={Nivel(local)}",
            ConverterPib,
            ct,
            NomeFontePib);

    // ---- CEMPRE: tabela 9528 (2022 em diante), unidades locais por classe CNAE e município ----

    private const int ClassificacaoCnae = 12762;

    /// <summary>Classe CNAE de 5 dígitos ("47610") → id da categoria na tabela 9528 ("117467"). Lido uma vez por cliente.</summary>
    private Dictionary<string, string>? _categoriasCempre;

    public async Task<ResultadoFonte<DadosEstabelecimentos>> ObterEstabelecimentosAsync(
        string cnaeClasse, Localidade area, CancellationToken ct = default)
    {
        if (_categoriasCempre is null)
        {
            var metadados = await ConsultarAsync("api/v3/agregados/9528/metadados", LerCategoriasCempre, ct, NomeFonteCempre);
            if (!metadados.TemDados)
                return metadados.Status == Models.Enums.StatusDado.Erro
                    ? Erro<DadosEstabelecimentos>(metadados.Motivo!, NomeFonteCempre)
                    : SemDado<DadosEstabelecimentos>(metadados.Motivo!, NomeFonteCempre);
            _categoriasCempre = metadados.Dados;
        }

        if (!_categoriasCempre!.TryGetValue(cnaeClasse, out var categoria))
            return SemDado<DadosEstabelecimentos>($"O CEMPRE não traz a atividade {cnaeClasse}.", NomeFonteCempre);

        return await ConsultarAsync(
            $"api/v3/agregados/9528/periodos/-6/variaveis/706|707|708?localidades={Nivel(area)}&classificacao={ClassificacaoCnae}[{categoria}]",
            corpo =>
            {
                var dados = LerCempre(corpo);
                return dados.Unidades.Vazia
                    ? SemDado<DadosEstabelecimentos>("O CEMPRE não tem estabelecimentos dessa atividade nesse lugar.", NomeFonteCempre)
                    : Sucesso(dados, NomeFonteCempre);
            },
            ct,
            NomeFonteCempre);
    }

    private ResultadoFonte<Dictionary<string, string>> LerCategoriasCempre(string corpo)
    {
        using var doc = JsonDocument.Parse(corpo);
        var mapa = new Dictionary<string, string>();
        foreach (var c in doc.RootElement.GetProperty("classificacoes")[0].GetProperty("categorias").EnumerateArray())
        {
            // "47.61-0 Comércio varejista de livros…" → "47610" (só as classes, que têm o formato 99.99-9).
            var nome = c.GetProperty("nome").GetString() ?? "";
            var codigo = nome.Split(' ')[0];
            if (codigo.Length != 7 || codigo[2] != '.' || codigo[5] != '-') continue;
            mapa[codigo.Replace(".", "").Replace("-", "")] = c.GetProperty("id").ToString();
        }
        return mapa.Count == 0 ? SemDado<Dictionary<string, string>>("A tabela 9528 veio sem categorias.", NomeFonteCempre) : Sucesso(mapa, NomeFonteCempre);
    }

    /// <summary>Variáveis 706 (unidades locais), 707 (pessoal ocupado total) e 708 (assalariados). "-" é zero; "X" (sigilo) e ".." ficam de fora.</summary>
    public static DadosEstabelecimentos LerCempre(string corpo)
    {
        using var doc = JsonDocument.Parse(corpo);
        var series = new Dictionary<string, List<PontoSerie>> { ["706"] = [], ["707"] = [], ["708"] = [] };
        foreach (var variavel in doc.RootElement.EnumerateArray())
        {
            if (!series.TryGetValue(variavel.GetProperty("id").GetString() ?? "", out var pontos)) continue;
            foreach (var resultado in variavel.GetProperty("resultados").EnumerateArray())
            foreach (var serie in resultado.GetProperty("series").EnumerateArray())
            foreach (var ano in serie.GetProperty("serie").EnumerateObject())
            {
                var texto = ano.Value.GetString();
                decimal? valor = texto == "-" ? 0
                    : decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
                if (valor is not null && int.TryParse(ano.Name, out var a)) pontos.Add(new PontoSerie(a, valor.Value));
            }
        }
        return new DadosEstabelecimentos(
            new SerieTemporal("Estabelecimentos", "unidades", series["706"]),
            new SerieTemporal("Pessoal ocupado total", "pessoas", series["707"]),
            new SerieTemporal("Pessoal assalariado", "pessoas", series["708"]));
    }

    /// <summary>Níveis territoriais do IBGE: N6 município, N3 estado, N2 região, N1 Brasil.</summary>
    private static string Nivel(Localidade local) => local.Nivel switch
    {
        Models.Enums.NivelLocalidade.Municipio => $"N6[{local.Codigo}]",
        Models.Enums.NivelLocalidade.Estado => $"N3[{local.Codigo}]",
        Models.Enums.NivelLocalidade.Regiao => $"N2[{local.Codigo}]",
        _ => "N1[all]",
    };

    private ResultadoFonte<SerieTemporal> ConverterPib(string corpo)
    {
        var pontos = LerValores(corpo)
            .Where(v => v.Periodo.Length == 4)
            .Select(v => new PontoSerie(int.Parse(v.Periodo), v.Valor * 1000))
            .ToList();

        return pontos.Count == 0
            ? SemDado<SerieTemporal>("O IBGE não tem o PIB desse lugar.", NomeFontePib)
            : Sucesso(new SerieTemporal("PIB a preços correntes", "R$", pontos), NomeFontePib);
    }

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
            ? SemDado<SerieTemporal>("O IBGE não tem estimativa de população para esse lugar.")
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
