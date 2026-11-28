using System.Text.RegularExpressions;

namespace Chatbot.Api.Models;

/// <summary>
/// Período da análise quando a pessoa cita anos ("de 2020 a 2026", "desde 2018"). Os anos são
/// lidos da pergunta pelo código e o recorte é calculado aqui, não pela IA. Caso real: para
/// "De 2020 a 2026" a IA devolveu anos = 6, e a análise foi de 2019 a 2025.
/// </summary>
public static partial class Periodo
{
    public const int MinimoAnos = 2;
    public const int MaximoAnos = 15;

    /// <summary>Quantos anos antes do último dado começa a análise.</summary>
    public static int Anos(int? desde, int anosPadrao, int ultimoAno) =>
        desde is { } d ? Math.Clamp(ultimoAno - d, MinimoAnos, MaximoAnos) : anosPadrao;

    /// <summary>Aviso quando o período analisado não é exatamente o pedido; null quando é.</summary>
    public static string? Aviso(int? desde, int? ate, int ultimoAno)
    {
        if (desde is not { } d) return null;

        var inicio = ultimoAno - Anos(d, 0, ultimoAno);
        var pedido = ate is { } a ? $"de {d} a {a}" : $"desde {d}";

        if (inicio != d)
        {
            var motivo = inicio < d ? "para ter tendência" : $"a análise cobre no máximo {MaximoAnos} anos e";
            return $"Você pediu {pedido}; {motivo}, a análise vai de {inicio} a {ultimoAno}."
                .Replace(" e,", " e");
        }

        return ate switch
        {
            { } x when x > ultimoAno =>
                $"Você pediu {pedido}, mas os dados mais recentes da RAIS são de {ultimoAno}: a análise vai de {d} a {ultimoAno}.",
            { } x when x < ultimoAno =>
                $"Você pediu {pedido}; a análise vai de {d} até o dado mais recente da RAIS ({ultimoAno}).",
            _ => null,
        };
    }

    /// <summary>Ano inicial (e final, se houver) escritos na pergunta; null se não há ano inicial.</summary>
    public static (int Desde, int? Ate)? NaPergunta(string pergunta)
    {
        var m = RegexPeriodo().Match(pergunta);
        if (!m.Success) return null;
        int? ate = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : null;
        return (int.Parse(m.Groups[1].Value), ate);
    }

    [GeneratedRegex(@"\b(?:de|desde|a partir de|entre)\s+((?:19|20)\d{2})\b(?:\s*(?:a|até|ate|e|-|–)\s*((?:19|20)\d{2})\b)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex RegexPeriodo();
}
