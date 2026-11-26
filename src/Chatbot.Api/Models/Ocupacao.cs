namespace Chatbot.Api.Models;

/// <summary>
/// Ocupação no nível de família da CBO (4 dígitos), que é o nível em que
/// a RAIS do DataViva publica os dados.
/// </summary>
public sealed record Ocupacao
{
    public string CboFamilia { get; }
    public string Nome { get; }

    public Ocupacao(string cboFamilia, string nome)
    {
        if (!FamiliaValida(cboFamilia))
            throw new ArgumentException("A família CBO deve ter 4 dígitos.", nameof(cboFamilia));

        CboFamilia = cboFamilia;
        Nome = nome;
    }

    public static bool FamiliaValida(string? cbo) =>
        cbo is { Length: 4 } && cbo.All(char.IsAsciiDigit);
}
