using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Services.Analise;

/// <summary>
/// Regra da tendência do emprego, usada pela carreira e pelo setor: crescimento por ano (CAGR),
/// comparado com o Brasil, e pontos pelo ritmo típico quando um único ano distorce o período.
/// </summary>
public static class TendenciaEmprego
{
    /// <param name="Valor">Crescimento por ano no período, em %.</param>
    /// <param name="Tipico">Ritmo típico (mediana das variações anuais, em %) quando há um salto que distorce.</param>
    public sealed record Resultado(decimal Valor, int Pontos, string Frase, Salto? Salto, decimal? Tipico);

    /// <returns>null quando a série é curta demais para medir a tendência.</returns>
    public static Resultado? Avaliar(
        SerieTemporal serie, decimal? cagrBrasil, Localidade lugar,
        decimal crescimentoForte, decimal saltoMinimo, decimal participacaoMinima)
    {
        var cagr = serie.CalcularCagr();
        if (cagr is null) return null;

        var valor = Mapeamento.Percentual(cagr)!.Value;
        var frase = (valor >= 0
            ? $"Empregos crescendo {Formatar.Percentual(cagr.Value)} ao ano {lugar.Em}"
            : $"Empregos diminuindo {Formatar.Percentual(-cagr.Value)} ao ano {lugar.Em}") + CompararComBrasil(cagr.Value, cagrBrasil) + ".";

        // Um ano fora da curva distorce o CAGR: nesse caso os pontos usam o ritmo típico.
        var (salto, tipico) = SaltoQueDistorce(serie, cagr.Value, saltoMinimo, participacaoMinima);
        decimal? tipicoPercentual = null;
        if (salto is not null && tipico is not null)
        {
            frase += salto.Taxa > 0
                ? $" Mas quase todo esse crescimento veio de {salto.Ano} (+{Formatar.Percentual(salto.Taxa)} em um ano), " +
                  "o que pode ser algo pontual, como uma contratação em massa; "
                : $" Mas essa queda se concentra em {salto.Ano} ({Formatar.Percentual(salto.Taxa)} em um ano), " +
                  "o que pode ser algo pontual, como um fechamento; ";
            frase += $"no ritmo típico dos anos, a variação é de {Formatar.Percentual(tipico.Value)} ao ano.";
            tipicoPercentual = Mapeamento.Percentual(tipico);
        }

        var pontuado = tipicoPercentual ?? valor;
        var pontos = pontuado > crescimentoForte ? 2 : pontuado >= 0 ? 1 : -2;
        return new Resultado(valor, pontos, frase, salto is null ? null : salto, tipicoPercentual);
    }

    /// <summary>
    /// Um salto só distorce o resultado quando empurra a média do período para longe do ritmo
    /// típico: salto para cima com mediana abaixo da média, ou para baixo com mediana acima.
    /// Uma série que sobe vários anos e depois cai (ex.: salário em Picos) não é salto.
    /// </summary>
    public static (Salto? Salto, decimal? Tipico) SaltoQueDistorce(
        SerieTemporal serie, decimal cagr, decimal variacaoMinima, decimal participacaoMinima)
    {
        var salto = serie.DetectarSalto(variacaoMinima, participacaoMinima);
        var tipico = salto is null ? null : serie.MedianaVariacaoAnual();
        if (salto is null || tipico is null) return (null, null);

        var distorce = salto.Taxa > 0 ? tipico < cagr : tipico > cagr;
        return distorce ? (salto, tipico) : (null, null);
    }

    /// <summary>
    /// Comparação escrita por extenso ("mais que", "enquanto no Brasil diminuem"…).
    /// Versões curtas como "(abaixo do Brasil: 7,7%)" foram lidas ao contrário pela IA local.
    /// </summary>
    public static string CompararComBrasil(decimal local, decimal? brasil)
    {
        if (brasil is null) return "";
        var b = brasil.Value;
        var taxaBrasil = Formatar.Percentual(Math.Abs(b));

        // "1,6% mais que 1,6%" confunde: iguais depois de arredondar, diz que é igual.
        if (Math.Round(local, 3) == Math.Round(b, 3)) return $", igual à média do Brasil ({taxaBrasil} ao ano)";

        return (local >= 0, b >= 0) switch
        {
            (true, true) => $", {(local >= b ? "mais" : "menos")} que a média do Brasil ({taxaBrasil} ao ano)",
            (true, false) => $", enquanto no Brasil diminuem {taxaBrasil} ao ano",
            (false, true) => $", enquanto no Brasil crescem {taxaBrasil} ao ano",
            (false, false) => $", {(local <= b ? "mais rápido" : "mais devagar")} que no Brasil ({taxaBrasil} ao ano)",
        };
    }

    /// <summary>Comparar o Brasil com ele mesmo não diz nada.</summary>
    public static bool ComparaComBrasil(Localidade lugar) => lugar.Nivel != NivelLocalidade.Brasil;
}
