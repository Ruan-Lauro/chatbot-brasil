using System.Text.RegularExpressions;

namespace Chatbot.Api.Models;

/// <summary>
/// Nomes populares de profissão → família CBO (4 dígitos), para quando o nome do dia a dia cai
/// numa família pequena do catálogo oficial. Caso real: "desenvolvedor" só aparece na CBO em
/// Técnicos de desenvolvimento de sistemas (3171, 104 mil empregos), mas a maior parte de quem
/// desenvolve software está registrada como Analista de TI (2124, 490 mil empregos).
/// Montada à mão a partir de erros reais; consultada antes da busca no catálogo.
/// </summary>
public static class NomesDeProfissao
{
    /// <summary>Chaves sem acento, minúsculas e no singular.</summary>
    public static readonly IReadOnlyDictionary<string, string> Todos = new Dictionary<string, string>
    {
        ["desenvolvedor"] = "2124", ["programador"] = "2124", ["dev"] = "2124",
        ["engenheiro de software"] = "2124", ["desenvolvedor de software"] = "2124",
        // Avaliação: "eletricista" no catálogo caía em 3413 (técnicos marítimos de máquinas).
        ["eletricista"] = "7156",
        // Caso real: "analista de TI" caía em analista de logística ("ti" dentro de "logística").
        ["ti"] = "2124", ["analista de ti"] = "2124", ["tecnologia da informacao"] = "2124",
    };

    private static readonly Dictionary<string, string> Avisos = new()
    {
        ["2124"] = "Na CBO, quem desenvolve software aparece em duas famílias: Analistas de tecnologia da informação " +
                   "(2124), usada aqui por concentrar a maior parte dos empregos, e Técnicos de desenvolvimento de " +
                   "sistemas e aplicações (3171). Para ver a outra, pergunte por \"técnico de desenvolvimento de sistemas\".",
    };

    /// <summary>A família do nome mais específico (mais longo) citado no texto, ou null.</summary>
    public static string? Familia(string texto)
    {
        var normalizado = " " + string.Join(' ', TextoBusca.Normalizar(texto).Replace('-', ' ').Split(' ')
            .Select(Singular)) + " ";
        return Todos
            .Where(par => Regex.IsMatch(normalizado, $@"\b{Regex.Escape(par.Key)}\b"))
            .OrderByDescending(par => par.Key.Length)
            .Select(par => par.Value)
            .FirstOrDefault();
    }

    /// <summary>Explicação da escolha da família, quando ela não é óbvia.</summary>
    public static string? Aviso(string cboFamilia) => Avisos.GetValueOrDefault(cboFamilia);

    /// <summary>"desenvolvedores" → "desenvolvedor"; "programadores" → "programador".</summary>
    private static string Singular(string palavra) =>
        palavra.EndsWith("ores") ? palavra[..^2] : NomesDeNegocio.Singular(palavra);
}
