using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Models;

public enum NivelVeredito
{
    Verde,
    Amarelo,
    Vermelho,
}

public enum Confianca
{
    Alta,
    Media,
    Baixa,
}

/// <summary>Conclusão da análise: semáforo, pontuação, confiança e os motivos em linguagem simples.</summary>
public sealed record Veredito(NivelVeredito Nivel, int Pontos, Confianca Confianca, IReadOnlyList<string> Motivos)
{
    public string Rotulo => Nivel switch
    {
        NivelVeredito.Verde => "Boa aposta",
        NivelVeredito.Amarelo => "Depende",
        _ => "Cuidado",
    };
}

/// <summary>
/// Um número calculado pela análise. <see cref="Pontos"/> é a contribuição para o veredito
/// (null quando o indicador é só informativo ou não tem dado).
/// </summary>
public sealed record Indicador(
    string Codigo,
    string Nome,
    decimal? Valor,
    string Unidade,
    StatusDado Status,
    string? Interpretacao,
    string Fonte,
    int? Pontos = null)
{
    /// <summary>
    /// A conta por trás do número, com numerador, denominador e anos (ex.: "15.361 formados em 2024 ÷
    /// 35.884 empregos formais em 2024 × 100"). Veio de uma revisão externa que não conseguia refazer
    /// as contas só com os números da tela.
    /// </summary>
    public string? Calculo { get; init; }

    public static Indicador Informativo(string codigo, string nome, decimal? valor, string unidade, string fonte, string? interpretacao = null) =>
        new(codigo, nome, valor, unidade, valor is null ? StatusDado.SemDado : StatusDado.Ok, interpretacao, fonte);

    public static Indicador SemDado(string codigo, string nome, string unidade, string fonte, string motivo) =>
        new(codigo, nome, null, unidade, StatusDado.SemDado, motivo, fonte);
}

/// <summary>Resultado de um avaliador: veredito (quando há dados suficientes), indicadores e avisos.</summary>
public sealed record Avaliacao(
    bool DadosSuficientes,
    Veredito? Veredito,
    IReadOnlyList<Indicador> Indicadores,
    IReadOnlyList<string> Avisos,
    string? MotivoSemDados = null);
