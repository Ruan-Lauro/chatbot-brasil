using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Models;

/// <summary>
/// Resposta de uma fonte externa. Em vez de lançar exceção quando falta dado,
/// a fonte devolve o status e o motivo, que viram mensagem para o usuário.
/// </summary>
public sealed record ResultadoFonte<T>
{
    public StatusDado Status { get; private init; }
    public T? Dados { get; private init; }
    public string? Motivo { get; private init; }
    public string Fonte { get; private init; } = "";
    public DateTimeOffset ConsultadoEm { get; private init; }
    public bool DoCache { get; private init; }

    public bool TemDados => Status == StatusDado.Ok;

    private ResultadoFonte() { }

    public static ResultadoFonte<T> Sucesso(T dados, string fonte, DateTimeOffset consultadoEm) =>
        new() { Status = StatusDado.Ok, Dados = dados, Fonte = fonte, ConsultadoEm = consultadoEm };

    public static ResultadoFonte<T> SemDado(string motivo, string fonte, DateTimeOffset consultadoEm) =>
        new() { Status = StatusDado.SemDado, Motivo = motivo, Fonte = fonte, ConsultadoEm = consultadoEm };

    public static ResultadoFonte<T> Erro(string motivo, string fonte, DateTimeOffset consultadoEm) =>
        new() { Status = StatusDado.Erro, Motivo = motivo, Fonte = fonte, ConsultadoEm = consultadoEm };

    /// <summary>Mesmo resultado, marcado como vindo do cache.</summary>
    public ResultadoFonte<T> ComoCache() => this with { DoCache = true };
}
