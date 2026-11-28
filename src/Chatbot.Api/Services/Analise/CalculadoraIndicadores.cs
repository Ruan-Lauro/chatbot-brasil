using System.Globalization;
using Chatbot.Api.Models;

namespace Chatbot.Api.Services.Analise;

/// <summary>Fórmulas de economia usadas pelos avaliadores. Funções puras: mesma entrada, mesma saída.</summary>
public static class CalculadoraIndicadores
{
    /// <summary>
    /// Quociente locacional: peso da ocupação no emprego da cidade dividido pelo peso dela no Brasil.
    /// Acima de 1 = a cidade concentra mais essa profissão que a média do país.
    /// </summary>
    public static decimal? QuocienteLocacional(decimal? ocupacaoLocal, decimal? totalLocal, decimal? ocupacaoBrasil, decimal? totalBrasil)
    {
        if (ocupacaoLocal is null || totalLocal is null or 0 || ocupacaoBrasil is null or 0 || totalBrasil is null or 0)
            return null;

        return ocupacaoLocal.Value / totalLocal.Value / (ocupacaoBrasil.Value / totalBrasil.Value);
    }

    /// <summary>
    /// Converte valores de cada ano para reais do último ano da série, usando o índice de preços.
    /// Anos sem índice ficam de fora.
    /// </summary>
    public static SerieTemporal CorrigirPelaInflacao(SerieTemporal valores, SerieTemporal indice)
    {
        var indicePorAno = indice.Pontos.ToDictionary(p => p.Ano, p => p.Valor);
        var comIndice = valores.Pontos.Where(p => indicePorAno.ContainsKey(p.Ano)).ToList();
        if (comIndice.Count == 0) return new SerieTemporal(valores.Nome, valores.Unidade, []);

        var anoBase = comIndice[^1].Ano;
        var indiceBase = indicePorAno[anoBase];

        return new SerieTemporal(
            $"{valores.Nome} (em R$ de {anoBase})",
            valores.Unidade,
            comIndice.Select(p => new PontoSerie(p.Ano, Math.Round(p.Valor * indiceBase / indicePorAno[p.Ano], 2))));
    }

    public static decimal? ValorNoAno(SerieTemporal? serie, int ano) =>
        serie?.Pontos.FirstOrDefault(p => p.Ano == ano)?.Valor;
}

/// <summary>Formatação no padrão brasileiro para os textos que o usuário lê.</summary>
public static class Formatar
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Taxa 0,049 → "4,9%".</summary>
    public static string Percentual(decimal taxa) => (Math.Round(taxa * 100, 1)).ToString("0.0", PtBr) + "%";

    public static string Numero(decimal valor) => valor.ToString("#,##0", PtBr);

    public static string Dinheiro(decimal valor) => "R$ " + valor.ToString("#,##0.00", PtBr);

    /// <summary>Valores grandes, sem centavos: "R$ 41.133".</summary>
    public static string DinheiroInteiro(decimal valor) => "R$ " + Math.Round(valor).ToString("#,##0", PtBr);

    public static string Decimal1(decimal valor) => valor.ToString("0.0", PtBr);
}
