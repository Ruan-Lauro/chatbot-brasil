using System.Text.RegularExpressions;
using Chatbot.Api.Configuration;
using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Microsoft.Extensions.Options;

namespace Chatbot.Api.Agent;

/// <summary>
/// Agente do chat, em fluxo fixo (não é um agente livre: modelos pequenos erram quando
/// decidem sozinhos várias etapas):
/// 1. IA extrai a intenção em JSON → 2. código resolve nomes e calcula a análise →
/// 3. IA redige → 4. código confere os números e cola os avisos.
/// Respostas de "não sei" são montadas pelo código, sem gastar outra chamada de IA.
/// </summary>
public sealed class AgenteChat(
    ExtratorIntencao extrator,
    RedatorResposta redator,
    IRepositorioReferencia repositorio,
    IAnaliseCarreiraService analise,
    ILogger<AgenteChat> logger,
    IModeloLinguagem? modelo = null,
    IOptions<IaOptions>? opcoes = null)
{
    private readonly int _maxTokensResposta = opcoes?.Value.MaxTokensResposta ?? new IaOptions().MaxTokensResposta;

    public const string ModeloPergunta = "Vale a pena ser [profissão] em [cidade]? (opcional: nos últimos [N] anos)";

    public const string AvisoEducativo =
        "Análise educativa com dados públicos; não é recomendação profissional, financeira ou de investimento.";

    private static readonly string[] OQueSeiFazer =
    [
        "Se o emprego de uma profissão está crescendo ou diminuindo numa cidade",
        "Se o salário está acima da média da cidade e da inflação",
        "Se a cidade é forte na profissão em comparação com o Brasil",
    ];

    public async Task<ResultadoServico<ChatResponse>> ResponderAsync(ChatRequest pedido, CancellationToken ct = default)
    {
        // 1. Entender a pergunta
        IntencaoExtraida? intencao;
        try
        {
            intencao = await extrator.ExtrairAsync(pedido.Pergunta, ct);
        }
        catch (ModeloIndisponivelException ex)
        {
            logger.LogWarning(ex, "IA indisponível na extração.");
            return ResultadoServico<ChatResponse>.Indisponivel(
                "A IA está indisponível no momento. Enquanto isso, use GET /api/v1/ocupacoes/{cbo}/analise.");
        }

        if (intencao is null)
            return Ok(SemDados("Não consegui entender a pergunta.", "Não entendi a pergunta.", null));

        switch (intencao.Tipo)
        {
            case TipoIntencao.ForaDoEscopo:
                return Ok(SemDados(
                    "Eu analiso o mercado de trabalho brasileiro com dados públicos. Essa pergunta está fora do que consigo responder.",
                    "Pergunta fora do tema mercado de trabalho.", Entendimento(intencao)));
            case TipoIntencao.Negocio:
                return Ok(SemDados(
                    "A análise de negócios e empresas (CNPJ) ainda está em construção. Por enquanto consigo analisar profissões.",
                    "Análise de negócio ainda não disponível.", Entendimento(intencao)));
        }

        // 2. Transformar nomes em códigos
        if (intencao.Ocupacoes.Count == 0)
        {
            return Ok(SemDados(
                $"Qual profissão você quer avaliar{(intencao.Municipio is null ? "" : $" em {intencao.Municipio}")}?",
                "A pergunta não cita uma profissão.", Entendimento(intencao)));
        }

        if (intencao.Municipio is null)
        {
            return Ok(SemDados(
                "Em qual cidade? A análise compara a profissão na cidade com o estado e com o Brasil.",
                "A pergunta não cita uma cidade.", Entendimento(intencao)));
        }

        var (municipio, ambiguos) = await ResolverMunicipioAsync(intencao.Municipio, intencao.Uf, pedido.Pergunta, ct);
        if (ambiguos.Count > 1)
        {
            return Ok(new ChatResponse(
                $"Existem várias cidades chamadas {intencao.Municipio}. De qual estado você está falando?",
                false, Entendimento(intencao), null, [], [], [AvisoEducativo],
                new SugestaoDto("Cidade com o mesmo nome em mais de um estado.",
                    ambiguos.Select(m => m.NomeCompleto).ToList(), ModeloPergunta),
                false, null));
        }

        if (municipio is null)
        {
            var uf = intencao.Uf is null ? "" : $" ({intencao.Uf})";
            return Ok(SemDados(
                $"Não encontrei a cidade \"{intencao.Municipio}\"{uf}. Confira o nome e, se puder, informe o estado.",
                "Cidade não encontrada.", Entendimento(intencao)));
        }

        var ocupacao = await ResolverOcupacaoAsync(intencao.Ocupacoes, pedido.Pergunta, ct)
                       ?? await ResolverPelasPalavrasDaPerguntaAsync(pedido.Pergunta, municipio, ct);
        if (ocupacao is null)
        {
            var tentativas = string.Join("\", \"", intencao.Ocupacoes);
            return Ok(SemDados(
                $"Não encontrei a profissão \"{tentativas}\" no catálogo oficial de ocupações (CBO). " +
                "Tente um nome mais formal, como aparece na carteira de trabalho.",
                "Profissão não encontrada.", Entendimento(intencao, municipio: municipio)));
        }

        var entendimento = Entendimento(intencao, ocupacao, municipio);

        // 3. Analisar (mesma lógica do GET /analise)
        var resultado = await analise.ObterAsync(
            ocupacao.CboFamilia, new EmpregoQuery { Municipio = municipio.CodigoIbge, Anos = intencao.Anos }, ct);

        if (resultado.Status == StatusServico.Indisponivel)
            return ResultadoServico<ChatResponse>.Indisponivel(resultado.Mensagem!);
        if (resultado.Status == StatusServico.NaoEncontrado)
            return Ok(SemDados(resultado.Mensagem!, resultado.Mensagem!, entendimento));

        var dados = resultado.Valor!;
        if (!dados.DadosSuficientes || dados.Veredito is null)
        {
            var sugestao = dados.Sugestao!;
            return Ok(new ChatResponse(
                $"{sugestao.Motivo} O que consigo mostrar: {string.Join("; ", sugestao.DadosDisponiveis).ToLowerInvariant()}.",
                false, entendimento, null, [], dados.Fontes, [.. dados.Avisos, AvisoEducativo], sugestao, false, null));
        }

        // 4. Redigir e conferir
        var texto = await redator.RedigirAsync(pedido.Pergunta, dados, _maxTokensResposta, ct);
        var resposta = dados.Veredito.Confianca == "baixa"
            ? $"{texto.Texto} Atenção: a confiança desta análise é baixa (poucos dados na cidade), então use-a com cautela."
            : texto.Texto;

        return Ok(new ChatResponse(
            resposta, true, entendimento, dados.Veredito, dados.Indicadores, dados.Fontes,
            [.. dados.Avisos, AvisoEducativo], null, texto.GeradoPorIa, texto.GeradoPorIa ? modelo?.Nome : null));
    }

    /// <summary>
    /// Escolhe o município. A UF só é obrigatória quando a pessoa a escreveu na pergunta;
    /// se foi a IA que deduziu (e errou, como "Serra do Salitre (DF)"), o palpite é descartado.
    /// </summary>
    /// <returns>O município escolhido, ou a lista de candidatos quando o nome existe em mais de um estado.</returns>
    private async Task<(Municipio? Escolhido, IReadOnlyList<Municipio> Ambiguos)> ResolverMunicipioAsync(
        string nome, string? uf, string pergunta, CancellationToken ct)
    {
        var candidatos = (await repositorio.BuscarMunicipiosAsync(nome, 20, ct)).ToList();
        if (uf is not null)
        {
            var daUf = candidatos.Where(m => m.Uf == uf).ToList();
            var ufEscritaPelaPessoa = Regex.IsMatch(pergunta, $@"\b{uf}\b", RegexOptions.IgnoreCase);
            if (daUf.Count > 0 || ufEscritaPelaPessoa) candidatos = daUf;
        }

        var normalizado = TextoBusca.Normalizar(nome);
        var mesmoNome = candidatos.Where(m => TextoBusca.Normalizar(m.Nome) == normalizado).ToList();

        if (mesmoNome.Count > 1) return (null, mesmoNome);
        return (mesmoNome.FirstOrDefault() ?? candidatos.FirstOrDefault(), []);
    }

    /// <summary>
    /// Tenta os nomes sugeridos pela IA. Um nome que aparece escrito na própria pergunta vem
    /// primeiro: a pessoa disse "técnico de enfermagem", então não vale trocar por "enfermeiro".
    /// </summary>
    private async Task<Ocupacao?> ResolverOcupacaoAsync(IReadOnlyList<string> nomes, string pergunta, CancellationToken ct)
    {
        var perguntaNormalizada = TextoBusca.Normalizar(pergunta);
        var ordem = nomes.OrderBy(n => perguntaNormalizada.Contains(TextoBusca.Normalizar(n)) ? 0 : 1);

        foreach (var nome in ordem)
        {
            var encontradas = (await repositorio.BuscarOcupacoesAsync(nome, 1, ct)).ToList();
            if (encontradas.Count > 0) return encontradas[0].Familia;
        }

        return null;
    }

    /// <summary>Palavras comuns em perguntas que não são nomes de profissão.</summary>
    private static readonly HashSet<string> PalavrasDaPergunta =
    [
        "vale", "pena", "compensa", "trabalhar", "trabalho", "trabalhando", "pensando", "seguir", "carreira",
        "profissao", "emprego", "empregos", "mercado", "cidade", "estado", "area", "ultimos", "anos", "hoje",
        "atualmente", "futuro", "estudar", "curso", "faculdade", "quero", "queria", "gostaria", "melhor",
        "salario", "ganha", "ganhar", "como", "esta", "estao", "regiao", "brasil", "quanto", "sobre",
    ];

    /// <summary>
    /// Plano B quando nenhum nome sugerido pela IA existe na CBO: procura palavras da própria
    /// pergunta (ex.: "telemarketing" → "Operador de telemarketing"), ignorando o nome da cidade
    /// e palavras comuns de pergunta.
    /// </summary>
    private async Task<Ocupacao?> ResolverPelasPalavrasDaPerguntaAsync(string pergunta, Municipio municipio, CancellationToken ct)
    {
        var palavrasCidade = TextoBusca.Termos(municipio.Nome).ToHashSet();
        var palavras = Regex.Split(TextoBusca.Normalizar(pergunta), @"[^a-z0-9]+")
            .Where(p => p.Length >= 5 && !PalavrasDaPergunta.Contains(p) && !palavrasCidade.Contains(p))
            .Distinct();

        foreach (var palavra in palavras)
        {
            var encontradas = (await repositorio.BuscarOcupacoesAsync(palavra, 1, ct)).ToList();
            if (encontradas.Count > 0) return encontradas[0].Familia;
        }

        return null;
    }

    private static EntendimentoDto Entendimento(IntencaoExtraida i, Ocupacao? ocupacao = null, Municipio? municipio = null) => new(
        i.Tipo switch { TipoIntencao.Carreira => "carreira", TipoIntencao.Negocio => "negocio", _ => "fora_do_escopo" },
        ocupacao?.Nome ?? i.Ocupacoes.FirstOrDefault(),
        ocupacao?.CboFamilia,
        municipio?.NomeCompleto ?? i.Municipio,
        municipio?.CodigoIbge,
        i.Anos);

    private static ChatResponse SemDados(string resposta, string motivo, EntendimentoDto? entendimento) => new(
        resposta, false, entendimento, null, [], [], [AvisoEducativo],
        new SugestaoDto(motivo, OQueSeiFazer, ModeloPergunta), false, null);

    private static ResultadoServico<ChatResponse> Ok(ChatResponse resposta) => ResultadoServico<ChatResponse>.Ok(resposta);
}
