using System.Text.Json;
using Chatbot.Api.Models;

namespace Chatbot.Api.Integrations;

/// <summary>
/// Base dos clientes de APIs externas: faz o GET e transforma qualquer falha
/// (rede, HTTP de erro, tempo esgotado, JSON inválido) em <see cref="ResultadoFonte{T}"/>
/// com status Erro, em vez de deixar a exceção derrubar a requisição.
/// </summary>
public abstract class ClienteHttpBase(HttpClient http, TimeProvider relogio, ILogger logger)
{
    /// <summary>Nome da fonte usado quando a consulta não informa outro.</summary>
    protected abstract string Fonte { get; }

    protected DateTimeOffset Agora => relogio.GetUtcNow();

    protected ResultadoFonte<T> Sucesso<T>(T dados, string? fonte = null) =>
        ResultadoFonte<T>.Sucesso(dados, fonte ?? Fonte, Agora);

    protected ResultadoFonte<T> SemDado<T>(string motivo, string? fonte = null) =>
        ResultadoFonte<T>.SemDado(motivo, fonte ?? Fonte, Agora);

    protected ResultadoFonte<T> Erro<T>(string motivo, string? fonte = null) =>
        ResultadoFonte<T>.Erro(motivo, fonte ?? Fonte, Agora);

    protected async Task<ResultadoFonte<T>> ConsultarAsync<T>(
        string url, Func<string, ResultadoFonte<T>> converter, CancellationToken ct, string? fonte = null)
    {
        var nome = fonte ?? Fonte;
        try
        {
            using var resposta = await http.GetAsync(url, ct);
            if (!resposta.IsSuccessStatusCode)
            {
                logger.LogWarning("{Fonte} respondeu HTTP {Status} para {Url}", nome, (int)resposta.StatusCode, url);
                return Erro<T>($"A fonte {nome} respondeu com erro (HTTP {(int)resposta.StatusCode}).", nome);
            }

            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            return converter(corpo);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("{Fonte}: tempo esgotado em {Url}", nome, url);
            return Erro<T>($"A fonte {nome} demorou demais para responder.", nome);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "{Fonte}: falha de conexão em {Url}", nome, url);
            return Erro<T>($"Não foi possível conectar à fonte {nome}.", nome);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            logger.LogError(ex, "{Fonte}: resposta em formato inesperado em {Url}", nome, url);
            return Erro<T>($"A fonte {nome} respondeu em um formato inesperado.", nome);
        }
    }
}
