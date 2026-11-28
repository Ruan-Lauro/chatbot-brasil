using System.Diagnostics;
using System.Text.Json;
using Chatbot.Api.Agent;
using Chatbot.Api.Agent.Avaliacao;
using Chatbot.Api.DTOs.Requests;

namespace Chatbot.Api.Services;

/// <summary>
/// Roda o conjunto de perguntas de avaliação no chat de verdade (com a IA configurada), uma por
/// vez, e confere cada resposta com o gabarito. Usado pelo comando <c>avaliar-chat</c>.
/// </summary>
public sealed class AvaliacaoChatService(IServiceScopeFactory escopos, ILogger<AvaliacaoChatService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<CasoAvaliacao> LerCasos(string caminho) =>
        JsonSerializer.Deserialize<List<CasoAvaliacao>>(File.ReadAllText(caminho), Json)
        ?? throw new InvalidDataException($"{caminho} não tem uma lista de perguntas.");

    public async Task<IReadOnlyList<ResultadoCaso>> RodarAsync(IReadOnlyList<CasoAvaliacao> casos, CancellationToken ct = default)
    {
        var resultados = new List<ResultadoCaso>();
        for (var i = 0; i < casos.Count; i++)
        {
            var caso = casos[i];
            using var escopo = escopos.CreateScope(); // cada pergunta com o seu DbContext, como numa requisição
            var agente = escopo.ServiceProvider.GetRequiredService<AgenteChat>();
            var relogio = Stopwatch.StartNew();

            ResultadoCaso resultado;
            try
            {
                var r = await agente.ResponderAsync(new ChatRequest { Pergunta = caso.Pergunta }, ct);
                resultado = r.Status == StatusServico.Ok
                    ? new ResultadoCaso(caso, r.Valor, null, ConferenciaResposta.Conferir(caso, r.Valor!), relogio.Elapsed)
                    : new ResultadoCaso(caso, null, r.Mensagem, [$"erro: {r.Mensagem}"], relogio.Elapsed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                resultado = new ResultadoCaso(caso, null, ex.Message, [$"erro: {ex.Message}"], relogio.Elapsed);
            }

            resultados.Add(resultado);
            logger.LogInformation("{N}/{Total} {Situacao} ({Segundos:0} s) {Pergunta}{Falhas}", i + 1, casos.Count,
                resultado.Passou ? "OK " : "ERR", resultado.Duracao.TotalSeconds, caso.Pergunta,
                resultado.Passou ? "" : " — " + string.Join("; ", resultado.Falhas));
        }
        return resultados;
    }
}
