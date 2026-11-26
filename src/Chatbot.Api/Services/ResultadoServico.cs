namespace Chatbot.Api.Services;

public enum StatusServico
{
    Ok,
    /// <summary>O município ou a ocupação pedida não existe (HTTP 404).</summary>
    NaoEncontrado,
    /// <summary>Uma fonte externa está fora do ar e não há cache (HTTP 503).</summary>
    Indisponivel,
}

/// <summary>Resultado de um caso de uso; o controller traduz o status em código HTTP.</summary>
public sealed record ResultadoServico<T>(StatusServico Status, T? Valor, string? Mensagem)
{
    public static ResultadoServico<T> Ok(T valor) => new(StatusServico.Ok, valor, null);
    public static ResultadoServico<T> NaoEncontrado(string mensagem) => new(StatusServico.NaoEncontrado, default, mensagem);
    public static ResultadoServico<T> Indisponivel(string mensagem) => new(StatusServico.Indisponivel, default, mensagem);
}
