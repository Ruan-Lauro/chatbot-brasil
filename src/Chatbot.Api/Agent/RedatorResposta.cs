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
        RedigirAsync("redacao", pergunta, MontarFatos(analise), TextoPadrao(analise), maxTokens, ct,
            proibidasNaAbertura: ProibidasNaAberturaCarreira(analise.Veredito!.Nivel));

    /// <summary>Frase com que a resposta de carreira começa, conforme o veredito calculado.</summary>
    public static string AberturaCarreira(string nivel) => nivel switch
    {
        "verde" => "Sim, parece uma boa aposta",
        "vermelho" => "Exige cuidado",
        _ => "Depende",
    };

    /// <summary>
    /// Avaliação: com veredito amarelo a IA abriu com "Sim, parece uma boa aposta" e com
    /// "Depende, pois o cenário exige cuidado". A primeira frase não pode ter a marca de outro veredito.
    /// </summary>
    private static string[] ProibidasNaAberturaCarreira(string nivel) => nivel switch
    {
        "verde" => ["depende", "cuidado"],
        "vermelho" => ["boa aposta", "depende"],
        _ => ["boa aposta", "cuidado"],
    };

    /// <summary>Negócio: mesmo fluxo, com o prompt que fala do mercado do setor (nunca de investir).</summary>
    public Task<TextoRedigido> RedigirSetorAsync(
        string pergunta, AnaliseSetorResponse analise, EmpresaDto? empresa = null, int maxTokens = 450, CancellationToken ct = default) =>
        RedigirAsync("redacao_negocio", pergunta, MontarFatos(analise, empresa), TextoPadrao(analise), maxTokens, ct,
            AberturasDeOutroVeredito(analise.Veredito!.Nivel), motivosParaCitar: string.Join(" ", analise.Veredito.Motivos));

    /// <summary>
    /// Avaliação: nos textos de negócio que não citavam números, a IA trocava o sentido das frases
    /// ("mais empregos do que pessoas", "o setor em Picos cresce" quando era o Piauí). Citar os
    /// números dos motivos prende o texto aos fatos: o de negócio precisa citar pelo menos dois.
    /// </summary>
    public const int MinimoNumerosCitadosNegocio = 2;

    /// <summary>Frase com que a resposta de negócio começa, conforme o veredito calculado.</summary>
    public static string AberturaNegocio(string nivel) => nivel switch
    {
        "verde" => "O mercado parece favorável",
        "vermelho" => "O mercado exige cuidado",
        _ => "Depende",
    };

    /// <summary>
    /// Caso real (padaria em Picos): veredito amarelo e a IA abriu com "O mercado exige cuidado".
    /// Texto que usa a abertura de outro veredito é descartado.
    /// </summary>
    private static string[] AberturasDeOutroVeredito(string nivel) =>
        new[] { "verde", "amarelo", "vermelho" }.Where(n => n != nivel)
            .Select(AberturaNegocio).Where(a => a != "Depende").ToArray();

    private async Task<TextoRedigido> RedigirAsync(
        string prompt, string pergunta, string fatos, string textoPadrao, int maxTokens, CancellationToken ct,
        IReadOnlyList<string>? frasesProibidas = null, IReadOnlyList<string>? proibidasNaAbertura = null,
        string? motivosParaCitar = null, string? aberturaDeveConter = null)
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

            if (frasesProibidas?.FirstOrDefault(f => texto.Contains(f, StringComparison.OrdinalIgnoreCase)) is { } proibida)
            {
                logger?.LogWarning("Texto da IA descartado: \"{Frase}\" contradiz o veredito calculado.", proibida);
                return new TextoRedigido(textoPadrao, false, []);
            }

            var abertura = PrimeiraFrase(texto);
            if (proibidasNaAbertura?.FirstOrDefault(f => abertura.Contains(f, StringComparison.OrdinalIgnoreCase)) is { } marca)
            {
                logger?.LogWarning("Texto da IA descartado: a primeira frase (\"{Abertura}\") traz \"{Marca}\", de outro veredito.", abertura, marca);
                return new TextoRedigido(textoPadrao, false, []);
            }

            if (aberturaDeveConter is not null && !abertura.Contains(aberturaDeveConter, StringComparison.OrdinalIgnoreCase))
            {
                logger?.LogWarning("Texto da IA descartado: a primeira frase (\"{Abertura}\") não traz a conclusão calculada.", abertura);
                return new TextoRedigido(textoPadrao, false, []);
            }

            if (motivosParaCitar is not null)
            {
                var minimo = Math.Min(MinimoNumerosCitadosNegocio, ValidadorNumeros.NumerosCitaveis(motivosParaCitar));
                var citados = ValidadorNumeros.NumerosCitados(texto, motivosParaCitar);
                if (citados < minimo)
                {
                    logger?.LogWarning("Texto da IA descartado: cita {Citados} número(s) dos motivos, mínimo {Minimo}.", citados, minimo);
                    return new TextoRedigido(textoPadrao, false, []);
                }
            }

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
        sb.AppendLine($"Comece com: \"{AberturaCarreira(v.Nivel)}\".");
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
        sb.AppendLine($"Comece com: \"{AberturaNegocio(v.Nivel)}\".");
        sb.AppendLine("Como ler: os empregos formais medem o tamanho do setor (quantas pessoas trabalham nele com " +
                      "carteira); não são vagas para a pessoa, que quer saber do mercado para um negócio.");
        sb.AppendLine("Motivos:");
        foreach (var motivo in v.Motivos) sb.AppendLine($"- {motivo}");

        // Caso real (Picos): a tendência era a do PI e a IA disse que era da cidade.
        foreach (var aviso in a.Avisos.Where(x => x.Contains("tendência considerada")))
            sb.AppendLine($"Observação: {aviso}");

        var informativos = a.Indicadores.Where(i => i.Pontos is null && i.Status == "ok" && i.Valor is not null).ToList();
        if (informativos.Count > 0)
        {
            sb.AppendLine("Outros números:");
            foreach (var i in informativos) sb.AppendLine($"- {NomeNoNegocio(i)}: {Valor(i)}");
        }

        return sb.ToString().TrimEnd();
    }

    private static string PrimeiraFrase(string texto)
    {
        var fim = texto.IndexOfAny(['.', '!', '?', ';', ':']);
        return fim > 0 ? texto[..fim] : texto;
    }

    /// <summary>No negócio o salário é o que o setor paga aos empregados, não uma renda para a pessoa.</summary>
    private static string NomeNoNegocio(IndicadorDto i) => i.Codigo == "salario_medio"
        ? i.Nome.Replace("Salário médio mensal no setor", "Salário médio que o setor paga aos empregados")
        : i.Nome;

    public static string TextoPadrao(AnaliseSetorResponse a)
    {
        var v = a.Veredito!;
        return $"Mercado de {a.Setor.Nome.ToLowerInvariant()} {Em(a.Local)}: " +
               $"{v.Rotulo}, com confiança {Confianca(v.Confianca)}. " + string.Join(" ", v.Motivos);
    }

    /// <summary>"media" (código) → "média" (texto).</summary>
    private static string Confianca(string confianca) => confianca == "media" ? "média" : confianca;

    // ---- Comparação entre dois lugares ----

    /// <summary>
    /// Dois lugares lado a lado. A conclusão ("Teresina parece melhor que Picos") é do código; a IA
    /// começa por ela e explica com os motivos. Sem a conclusão na primeira frase, vale o texto padrão.
    /// </summary>
    public Task<TextoRedigido> RedigirComparacaoAsync(string pergunta, string assunto, LugarComparadoDto a, LugarComparadoDto b,
        ConclusaoComparacao.Resultado conclusao, int maxTokens = 450, CancellationToken ct = default)
    {
        var vencedor = conclusao.Vencedor is null ? null : NomeCurto(conclusao.Vencedor);
        string[] proibidas = conclusao.Vencedor is null ? ["melhor", "à frente", "a frente"] : ["parecid", "empat"];
        var motivos = string.Join(" ", new[] { a, b }.SelectMany(l => l.Veredito?.Motivos ?? []));
        return RedigirAsync("redacao_comparacao", pergunta, MontarFatosComparacao(assunto, a, b, conclusao),
            TextoPadraoComparacao(a, b, conclusao), maxTokens, ct,
            proibidasNaAbertura: proibidas, motivosParaCitar: motivos, aberturaDeveConter: vencedor);
    }

    public static string MontarFatosComparacao(string assunto, LugarComparadoDto a, LugarComparadoDto b, ConclusaoComparacao.Resultado conclusao)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Assunto: {assunto}.");
        sb.AppendLine($"Conclusão calculada: {conclusao.Frase}.");
        sb.AppendLine($"Comece com: \"{conclusao.Frase}\".");
        foreach (var l in new[] { a, b })
        {
            sb.AppendLine();
            sb.AppendLine($"Lugar: {l.Local.Nome}.");
            if (l.Veredito is not { } v)
            {
                sb.AppendLine("Sem dados suficientes nesse lugar.");
                continue;
            }
            sb.AppendLine($"Veredito: {v.Rotulo} ({v.Pontos} pontos), confiança {Confianca(v.Confianca)}.");
            sb.AppendLine("Motivos:");
            foreach (var m in v.Motivos) sb.AppendLine($"- {m}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string TextoPadraoComparacao(LugarComparadoDto a, LugarComparadoDto b, ConclusaoComparacao.Resultado conclusao)
    {
        static string Resumo(LugarComparadoDto l) => l.Veredito is { } v
            ? $"{l.Local.Nome}: {v.Rotulo} ({(v.Pontos > 0 ? "+" : "")}{v.Pontos} pontos, confiança {Confianca(v.Confianca)})."
            : $"{l.Local.Nome}: sem dados suficientes.";
        return $"{conclusao.Frase}. {Resumo(a)} {Resumo(b)} Os números de cada lugar estão lado a lado abaixo.";
    }

    /// <summary>"Picos (PI)" → "Picos".</summary>
    private static string NomeCurto(string lugar)
    {
        var i = lugar.IndexOf(" (", StringComparison.Ordinal);
        return i > 0 ? lugar[..i] : lugar;
    }

    /// <summary>Resposta sem IA: veredito + motivos. Usada quando a IA falha ou inventa números.</summary>
    public static string TextoPadrao(AnaliseCarreiraResponse a)
    {
        var v = a.Veredito!;
        return $"Veredito para {a.Ocupacao.Nome.ToLowerInvariant()} {Em(a.Local)}: " +
               $"{v.Rotulo}, com confiança {Confianca(v.Confianca)}. " + string.Join(" ", v.Motivos);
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
