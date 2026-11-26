using System.Globalization;
using System.Text.RegularExpressions;

namespace Chatbot.Api.Agent;

/// <summary>
/// Garante a regra "a IA não inventa números": todo número no texto da IA precisa existir
/// nos fatos que entregamos a ela (aceitando arredondamentos e os formatos 3.448,52 / 3448.52).
/// </summary>
public static partial class ValidadorNumeros
{
    /// <summary>Contagens pequenas ("3 motivos", "1 ponto") são aceitas sem conferência.</summary>
    private const decimal LimiteContagem = 10;

    public static IReadOnlyList<string> NumerosNaoAutorizados(string texto, string fatos)
    {
        var autorizados = RegexNumero().Matches(fatos).Select(m => Converter(m.Value)).ToList();

        return RegexNumero().Matches(texto)
            .Select(m => m.Value)
            .Where(n => !Autorizado(Converter(n), autorizados))
            .ToList();
    }

    private static bool Autorizado(decimal valor, List<decimal> autorizados) =>
        valor <= LimiteContagem ||
        autorizados.Any(a => a == valor || Math.Round(a, 0) == valor || Math.Round(a, 1) == valor);

    /// <summary>
    /// "3.448,52" → 3448,52 · "5.958" → 5958 · "4,9" e "4.9" → 4,9.
    /// Com vírgula, o ponto é separador de milhar; sem vírgula, ponto seguido de grupos
    /// de 3 dígitos é milhar e qualquer outro ponto é decimal.
    /// </summary>
    public static decimal Converter(string numero)
    {
        string normalizado;
        if (numero.Contains(','))
            normalizado = numero.Replace(".", "").Replace(',', '.');
        else if (RegexMilhar().IsMatch(numero))
            normalizado = numero.Replace(".", "");
        else
            normalizado = numero;

        return decimal.Parse(normalizado, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)*")]
    private static partial Regex RegexNumero();

    [GeneratedRegex(@"^\d{1,3}(?:\.\d{3})+$")]
    private static partial Regex RegexMilhar();
}
