namespace Chatbot.Api.Services.Analise;

/// <summary>
/// "Qual dos dois lugares vale mais a pena?": decidido pelo código, pelos pontos do veredito de
/// cada lugar (as mesmas regras da análise de um lugar só). A IA só explica a conclusão.
/// </summary>
public static class ConclusaoComparacao
{
    /// <summary>Diferença de pontos a partir da qual um lugar "parece melhor" (1 ponto: "um pouco à frente").</summary>
    public const int DiferencaClara = 2;

    public sealed record Resultado(string Frase, string? Vencedor, string? Perdedor);

    public static Resultado Decidir(string lugarA, int pontosA, string lugarB, int pontosB)
    {
        if (pontosA == pontosB) return new($"{lugarA} e {lugarB} estão parecidos", null, null);

        var (vencedor, perdedor) = pontosA > pontosB ? (lugarA, lugarB) : (lugarB, lugarA);
        var frase = Math.Abs(pontosA - pontosB) >= DiferencaClara
            ? $"{vencedor} parece melhor que {perdedor}"
            : $"{vencedor} está um pouco à frente de {perdedor}";
        return new(frase, vencedor, perdedor);
    }
}
