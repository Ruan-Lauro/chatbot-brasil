using System.Text.RegularExpressions;

namespace Chatbot.Api.Models;

/// <summary>
/// "Quais cidades do Nordeste mais contratam…?": a pessoa quer um ranking de cidades, não a análise
/// de um lugar. Reconhecido pelo código, no texto da pergunta. Caso real: essa pergunta era respondida
/// com o Nordeste inteiro, sem dizer que o sistema não ordenava cidades.
/// </summary>
public static partial class PedidoDeRanking
{
    public static bool Pede(string pergunta) => RegexRanking().IsMatch(TextoBusca.Normalizar(pergunta));

    [GeneratedRegex(@"\b(quais|que)\s+(as\s+)?cidades\b|\bmelhores\s+cidades\b|\bcidades\s+(que|com|onde)\s+mais\b|\bonde\s+(tem|ha|existem?)\s+mais\b|\branking\b")]
    private static partial Regex RegexRanking();
}
