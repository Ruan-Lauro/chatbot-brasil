using System.Text;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Services.Analise;

namespace Chatbot.Api.Agent;

/// <summary>Texto final da resposta e se ele veio da IA ou do modelo padrão.</summary>
public sealed record TextoRedigido(string Texto, bool GeradoPorIa, IReadOnlyList<string> NumerosRejeitados);

/// <summary>
/// Passo 3 do agente: a IA transforma o resultado da análise em texto simples.
/// O texto só é aceito se todo número dele existir nos fatos; senão (ou se a IA
/// estiver fora do ar) usamos um texto padrão montado com os motivos do veredito.
/// </summary>
public sealed class RedatorResposta(IModeloLinguagem modelo, ILogger<RedatorResposta>? logger = null)
{
    public Task<TextoRedigido> RedigirAsync(
        string pergunta, AnaliseCarreiraResponse analise, int maxTokens = 450, CancellationToken ct = default) =>
        RedigirAsync("redacao", pergunta, MontarFatos(analise), TextoPadrao(analise), maxTokens, ct);

    /// <summary>Negócio: mesmo fluxo, com o prompt que fala do mercado do setor (nunca de investir).</summary>
    public Task<TextoRedigido> RedigirSetorAsync(
        string pergunta, AnaliseSetorResponse analise, EmpresaDto? empresa = null, int maxTokens = 450, CancellationToken ct = default) =>
        RedigirAsync("redacao_negocio", pergunta, MontarFatos(analise, empresa), TextoPadrao(analise), maxTokens, ct);

    private async Task<TextoRedigido> RedigirAsync(
        string prompt, string pergunta, string fatos, string textoPadrao, int maxTokens, CancellationToken ct)
    {
        try
        {
            var resposta = await modelo.GerarAsync(new PedidoModelo(
                Prompts.Ler(prompt),
                [new MensagemModelo("user", $"Pergunta: {pergunta}\n\nFATOS:\n{fatos}")],
                MaxTokens: maxTokens), ct);

            var texto = resposta.Texto.Trim();
            if (texto.Length == 0)
                return new TextoRedigido(textoPadrao, false, []);

            var rejeitados = ValidadorNumeros.NumerosNaoAutorizados(texto, fatos);
            if (rejeitados.Count > 0)
            {
                logger?.LogWarning("Texto da IA descartado: números que não estão nos fatos: {Numeros}", string.Join(", ", rejeitados));
                return new TextoRedigido(textoPadrao, false, rejeitados);
            }

            return new TextoRedigido(texto, true, []);
        }
        catch (ModeloIndisponivelException ex)
        {
            logger?.LogWarning(ex, "IA indisponível na redação; usando texto padrão.");
            return new TextoRedigido(textoPadrao, false, []);
        }
    }

    /// <summary>
    /// Indicadores que não vão para a IA porque ela os interpretou errado. Ex.: "3,5% dos
    /// empregos da cidade" virou "mercado pequeno", quando era 1,6× a proporção do Brasil
    /// (essa informação já está, bem explicada, no motivo da concentração).
    /// </summary>
    private static readonly HashSet<string> ForaDosFatos = ["participacao_emprego_cidade"];

    /// <summary>Os fatos entregues à IA, numa linha por informação. Tudo já formatado em pt-BR.</summary>
    public static string MontarFatos(AnaliseCarreiraResponse a)
    {
        var v = a.Veredito!;
        var sb = new StringBuilder();
        sb.AppendLine($"Profissão: {a.Ocupacao.Nome}. {DescreverLocal(a.Local)}.");
        sb.AppendLine($"Veredito: {v.Rotulo} ({v.Nivel}), confiança {v.Confianca}.");
        sb.AppendLine("Motivos:");
        foreach (var motivo in v.Motivos) sb.AppendLine($"- {motivo}");

        var informativos = a.Indicadores
            .Where(i => i.Pontos is null && i.Status == "ok" && i.Valor is not null && !ForaDosFatos.Contains(i.Codigo))
            .Where(i => !(i.Codigo == "formados_por_100_empregos" && i.Pontos is null)) // sem comparação: a IA opinava
            .ToList();
        if (informativos.Count > 0)
        {
            sb.AppendLine("Outros números:");
            foreach (var i in informativos) sb.AppendLine($"- {i.Nome}: {Valor(i)}");
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Fatos do negócio: o setor, o lugar, a empresa (se a pergunta trouxe um CNPJ) e os motivos.</summary>
    public static string MontarFatos(AnaliseSetorResponse a, EmpresaDto? empresa = null)
    {
        var v = a.Veredito!;
        var sb = new StringBuilder();
        if (empresa is not null)
            sb.AppendLine($"Empresa citada: {empresa.RazaoSocial} (atividade: {empresa.Atividade}). A análise é do mercado do setor dela, não da empresa.");
        sb.AppendLine($"Setor: {a.Setor.Nome}. {DescreverLocal(a.Local)}.");
        sb.AppendLine($"Veredito do mercado: {v.Rotulo} ({v.Nivel}), confiança {v.Confianca}.");
        sb.AppendLine("Motivos:");
        foreach (var motivo in v.Motivos) sb.AppendLine($"- {motivo}");

        var informativos = a.Indicadores.Where(i => i.Pontos is null && i.Status == "ok" && i.Valor is not null).ToList();
        if (informativos.Count > 0)
        {
            sb.AppendLine("Outros números:");
            foreach (var i in informativos) sb.AppendLine($"- {i.Nome}: {Valor(i)}");
        }

        return sb.ToString().TrimEnd();
    }

    public static string TextoPadrao(AnaliseSetorResponse a)
    {
        var v = a.Veredito!;
        return $"Mercado de {a.Setor.Nome.ToLowerInvariant()} {Em(a.Local)}: " +
               $"{v.Rotulo}, com confiança {v.Confianca}. " + string.Join(" ", v.Motivos);
    }

    /// <summary>Resposta sem IA: veredito + motivos. Usada quando a IA falha ou inventa números.</summary>
    public static string TextoPadrao(AnaliseCarreiraResponse a)
    {
        var v = a.Veredito!;
        return $"Veredito para {a.Ocupacao.Nome.ToLowerInvariant()} {Em(a.Local)}: " +
               $"{v.Rotulo}, com confiança {v.Confianca}. " + string.Join(" ", v.Motivos);
    }

    private static string Valor(IndicadorDto i) => i.Unidade switch
    {
        "R$" => i.Valor!.Value >= 10_000 ? Formatar.DinheiroInteiro(i.Valor.Value) : Formatar.Dinheiro(i.Valor.Value),
        "%" => Formatar.Decimal1(i.Valor!.Value) + "%",
        "vínculos" => $"{Formatar.Numero(i.Valor!.Value)} empregos formais",
        "pessoas" => $"{Formatar.Numero(i.Valor!.Value)} pessoas",
        "habitantes" => $"{Formatar.Numero(i.Valor!.Value)} habitantes",
        _ => Formatar.Decimal1(i.Valor!.Value),
    };

    /// <summary>"Cidade: Picos (PI)", "Estado: PI", "Região: Nordeste", "Local: Brasil inteiro".</summary>
    private static string DescreverLocal(LocalDto l) => l.Nivel switch
    {
        "municipio" => $"Cidade: {l.Nome}",
        "estado" => $"Estado: {l.Nome} (o estado inteiro)",
        "regiao" => $"Região: {l.Nome} (a região inteira)",
        _ => "Local: Brasil inteiro",
    };

    private static string Em(LocalDto l) => l.Nivel is "regiao" or "brasil" ? $"no {l.Nome}" : $"em {l.Nome}";
}
