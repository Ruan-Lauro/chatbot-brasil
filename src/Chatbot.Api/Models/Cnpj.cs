using System.Text.RegularExpressions;

namespace Chatbot.Api.Models;

/// <summary>CNPJ: 14 dígitos, os dois últimos são dígitos verificadores (módulo 11).</summary>
public static partial class Cnpj
{
    /// <summary>Só os 14 dígitos, ou null se o CNPJ for inválido. Aceita com ou sem máscara.</summary>
    public static string? Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        if (texto.Any(c => !char.IsAsciiDigit(c) && c is not ('.' or '/' or '-' or ' '))) return null;

        var digitos = new string(texto.Where(char.IsAsciiDigit).ToArray());
        return Valido(digitos) ? digitos : null;
    }

    public static bool Valido(string digitos)
    {
        if (digitos.Length != 14 || !digitos.All(char.IsAsciiDigit)) return false;
        if (digitos.Distinct().Count() == 1) return false; // 11111111111111 passa no cálculo, mas não existe

        return digitos[12] - '0' == Digito(digitos[..12]) && digitos[13] - '0' == Digito(digitos[..13]);
    }

    /// <summary>"00000000000191" → "00.000.000/0001-91".</summary>
    public static string Formatar(string digitos) =>
        $"{digitos[..2]}.{digitos[2..5]}.{digitos[5..8]}/{digitos[8..12]}-{digitos[12..]}";

    /// <summary>Primeiro CNPJ válido escrito na pergunta (com ou sem máscara).</summary>
    public static string? NaPergunta(string pergunta) =>
        RegexCnpj().Matches(pergunta).Select(m => Normalizar(m.Value)).FirstOrDefault(c => c is not null);

    private static int Digito(string base_)
    {
        // Pesos de 2 a 9, da direita para a esquerda, recomeçando depois do 9.
        var soma = 0;
        for (var i = 0; i < base_.Length; i++)
            soma += (base_[base_.Length - 1 - i] - '0') * (i % 8 + 2);
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    [GeneratedRegex(@"\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}")]
    private static partial Regex RegexCnpj();
}
