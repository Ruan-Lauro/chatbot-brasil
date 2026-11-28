using System.Globalization;
using System.Text;
using Chatbot.Api.DTOs.Responses;

namespace Chatbot.Api.Agent.Avaliacao;

/// <summary>Uma pergunta do conjunto de avaliação e o que se espera que o chat entenda.</summary>
public sealed record CasoAvaliacao(
    string Pergunta,
    string Intencao,
    string? CboFamilia = null,
    string? CnaeClasse = null,
    string? NivelLocal = null,
    string? Local = null,
    bool? DadosSuficientes = null);

public sealed record ResultadoCaso(CasoAvaliacao Caso, ChatResponse? Resposta, string? Erro, IReadOnlyList<string> Falhas, TimeSpan Duracao)
{
    public bool Passou => Falhas.Count == 0;
}

/// <summary>
/// Confere uma resposta do chat contra o gabarito (avaliacao/perguntas.json): entendeu a
/// profissão ou o negócio e o lugar certos? O texto veio da IA (e não foi descartado por número
/// inventado)? A primeira frase concorda com o veredito calculado? Não julga o estilo do texto.
/// </summary>
public static class ConferenciaResposta
{
    private static readonly Dictionary<string, string[]> Aberturas = new()
    {
        ["verde"] = ["sim", "favorável", "favoravel", "boa aposta"],
        ["amarelo"] = ["depende"],
        ["vermelho"] = ["cuidado"],
    };

    public static IReadOnlyList<string> Conferir(CasoAvaliacao caso, ChatResponse r)
    {
        var falhas = new List<string>();
        var e = r.Entendimento;

        if (e?.Intencao != caso.Intencao)
            falhas.Add($"intenção \"{e?.Intencao ?? "nenhuma"}\", esperada \"{caso.Intencao}\"");
        if (caso.CboFamilia is not null && e?.CboFamilia != caso.CboFamilia)
            falhas.Add($"profissão CBO {e?.CboFamilia ?? "nenhuma"} ({e?.Ocupacao}), esperada CBO {caso.CboFamilia}");
        if (caso.CnaeClasse is not null && e?.CnaeClasse != caso.CnaeClasse)
            falhas.Add($"negócio CNAE {e?.CnaeClasse ?? "nenhum"} ({e?.Setor}), esperado CNAE {caso.CnaeClasse}");
        if (caso.Local is not null && (e?.Local != caso.Local || e?.NivelLocal != caso.NivelLocal))
            falhas.Add($"lugar \"{e?.Local ?? "nenhum"}\" ({e?.NivelLocal}), esperado \"{caso.Local}\" ({caso.NivelLocal})");

        var esperaDados = caso.DadosSuficientes ?? true;
        if (r.DadosSuficientes != esperaDados)
        {
            falhas.Add(esperaDados ? "respondeu sem dados suficientes" : "respondeu com dados suficientes, esperado sem dados");
            return falhas;
        }
        if (!esperaDados || r.Veredito is null) return falhas;

        if (!r.TextoGeradoPorIa)
        {
            falhas.Add("texto padrão: a IA não respondeu ou o texto dela foi descartado (número que não estava nos fatos ou veredito trocado)");
            return falhas;
        }

        var abertura = PrimeiraFrase(r.Resposta);
        var nivel = r.Veredito.Nivel;
        var propria = Aberturas.GetValueOrDefault(nivel, []).Any(abertura.Contains);
        var deOutro = Aberturas.Where(a => a.Key != nivel).SelectMany(a => a.Value).Any(abertura.Contains);
        if (!propria || deOutro)
            falhas.Add($"abertura \"{abertura}\" não concorda com o veredito {r.Veredito.Rotulo} ({nivel})");

        return falhas;
    }

    private static string PrimeiraFrase(string texto)
    {
        var fim = texto.IndexOfAny(['.', '!', '?', ';', ':']);
        return (fim > 0 ? texto[..fim] : texto).Trim().ToLowerInvariant();
    }

    public static string Relatorio(IReadOnlyList<ResultadoCaso> resultados, string modelo, DateTimeOffset quando)
    {
        var acertos = resultados.Count(r => r.Passou);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder();
        sb.AppendLine("# Avaliação do chat");
        sb.AppendLine();
        sb.AppendLine($"Rodada de {quando.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} (Brasília), modelo **{modelo}**, " +
                      $"perguntas de `avaliacao/perguntas.json`.");
        sb.AppendLine();
        sb.AppendLine($"**{acertos} de {resultados.Count}** perguntas sem falhas ({(resultados.Count == 0 ? 0 : acertos * 100 / resultados.Count)}%). " +
                      $"Tempo médio: {resultados.Select(r => r.Duracao.TotalSeconds).DefaultIfEmpty(0).Average().ToString("0", pt)} s por pergunta.");
        sb.AppendLine();
        sb.AppendLine("O que se confere: intenção, profissão (CBO) ou negócio (CNAE), lugar, se havia dados, se o texto veio da IA " +
                      "(e não foi descartado por número inventado) e se a primeira frase concorda com o veredito.");
        sb.AppendLine();
        sb.AppendLine("| # | Pergunta | Resultado | Veredito | Tempo |");
        sb.AppendLine("|---|---|---|---|---|");
        for (var i = 0; i < resultados.Count; i++)
        {
            var r = resultados[i];
            var situacao = r.Passou ? "✅" : "❌ " + string.Join("; ", r.Falhas);
            sb.AppendLine($"| {i + 1} | {Celula(r.Caso.Pergunta)} | {Celula(situacao)} | {r.Resposta?.Veredito?.Rotulo ?? "—"} | " +
                          $"{r.Duracao.TotalSeconds.ToString("0", pt)} s |");
        }

        sb.AppendLine();
        sb.AppendLine("## Respostas");
        for (var i = 0; i < resultados.Count; i++)
        {
            var r = resultados[i];
            sb.AppendLine();
            sb.AppendLine($"**{i + 1}. {r.Caso.Pergunta}**");
            sb.AppendLine();
            sb.AppendLine($"> {r.Resposta?.Resposta ?? r.Erro}");
        }
        return sb.ToString();
    }

    private static string Celula(string texto) => texto.Replace("|", @"\|").Replace("\n", " ");
}
