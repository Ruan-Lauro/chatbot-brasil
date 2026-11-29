namespace Chatbot.Api.Models;

/// <summary>Mês no formato do CAGED (202510 = outubro de 2025).</summary>
public static class Competencia
{
    private static readonly string[] Meses = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    /// <summary>202510 → "out/2025".</summary>
    public static string Curta(int competencia) => $"{Meses[competencia % 100 - 1]}/{competencia / 100}";

    /// <summary>MesesAntes(202609, 11) → 202510.</summary>
    public static int MesesAntes(int competencia, int meses)
    {
        var total = competencia / 100 * 12 + competencia % 100 - 1 - meses;
        return total / 12 * 100 + total % 12 + 1;
    }
}

/// <summary>
/// Admissões e desligamentos com carteira assinada num período recente (Novo CAGED), para
/// responder "está contratando agora?" — a RAIS chega com cerca de um ano de atraso.
/// </summary>
/// <summary>Uma cidade no ranking de contratações com carteira dos últimos 12 meses.</summary>
public sealed record CidadeNoRanking(string CodigoIbge, string Nome, int Admissoes, int Desligamentos)
{
    public int Saldo => Admissoes - Desligamentos;
}

/// <summary>"Quais cidades mais contratam?": as cidades de uma área, da que mais contratou para a que menos.</summary>
public sealed record RankingCidades(string Periodo, IReadOnlyList<CidadeNoRanking> Cidades);

public sealed record MomentoEmprego(int CompetenciaInicial, int CompetenciaFinal, int Admissoes, int Desligamentos)
{
    public int Saldo => Admissoes - Desligamentos;
    public int Movimentacoes => Admissoes + Desligamentos;
    public string Periodo => $"{Competencia.Curta(CompetenciaInicial)} a {Competencia.Curta(CompetenciaFinal)}";
}
