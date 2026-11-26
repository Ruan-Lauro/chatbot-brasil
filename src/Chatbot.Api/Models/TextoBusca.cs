using System.Globalization;
using System.Text;

namespace Chatbot.Api.Models;

/// <summary>Normaliza textos para busca: sem acento, minúsculo e sem espaços extras.</summary>
public static class TextoBusca
{
    private static readonly HashSet<string> PalavrasIgnoradas =
        ["de", "da", "do", "das", "dos", "e", "em", "a", "o", "as", "os"];

    public static string Normalizar(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";

        var decomposto = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var semAcento = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                semAcento.Append(c);
        }

        var partes = semAcento.ToString().Normalize(NormalizationForm.FormC)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', partes);
    }

    /// <summary>Palavras relevantes do texto normalizado (sem "de", "da", "e"…).</summary>
    public static IReadOnlyList<string> Termos(string texto) =>
        Normalizar(texto)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !PalavrasIgnoradas.Contains(p))
            .ToList();
}
