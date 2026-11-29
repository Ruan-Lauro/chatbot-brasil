using System.Text.RegularExpressions;
using Chatbot.Api.Configuration;
using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Api.Services;
using Chatbot.Api.Services.Analise;
using Microsoft.Extensions.Options;

namespace Chatbot.Api.Agent;

/// <summary>
/// Agente do chat, em fluxo fixo (não é um agente livre: modelos pequenos erram quando
/// decidem sozinhos várias etapas):
/// 1. IA extrai a intenção em JSON → 2. código resolve nomes e calcula a análise →
/// 3. IA redige → 4. código confere os números e cola os avisos.
/// Respostas de "não sei" são montadas pelo código, sem gastar outra chamada de IA.
/// </summary>
public sealed partial class AgenteChat(
    ExtratorIntencao extrator,
    RedatorResposta redator,
    IRepositorioReferencia repositorio,
    IAnaliseCarreiraService analise,
    ILogger<AgenteChat> logger,
    IModeloLinguagem? modelo = null,
    IOptions<IaOptions>? opcoes = null,
    IAnaliseSetorService? analiseSetor = null,
    IAnaliseEmpresaService? analiseEmpresa = null,
    IFonteMomento? momento = null)
{
    private readonly int _maxTokensResposta = opcoes?.Value.MaxTokensResposta ?? new IaOptions().MaxTokensResposta;

    public const string ModeloPergunta =
        "Vale a pena ser [profissão] em [cidade, estado ou região]? (opcional: nos últimos [N] anos)";

    public const string ModeloPerguntaNegocio =
        "Vale a pena abrir [tipo de negócio] em [cidade, estado ou região]? (ou: Como está o mercado do CNPJ [número]?)";

    public const string AvisoBrasilInteiro =
        "A pergunta não cita cidade, estado ou região, então a análise é do Brasil inteiro. Para ver um lugar, é só dizer qual.";

    public const string AvisoEducativo =
        "Análise educativa com dados públicos; não é recomendação profissional, financeira ou de investimento.";

    private static readonly string[] OQueSeiFazer =
    [
        "Se o emprego de uma profissão está crescendo ou diminuindo numa cidade, estado, região ou no Brasil",
        "Se o salário está acima da média do lugar e da inflação",
        "Se o lugar é forte na profissão em comparação com o Brasil",
        "Quantas pessoas se formam na área e onde dá para estudar de graça",
        "Como está o mercado de um tipo de negócio num lugar, ou do setor de uma empresa pelo CNPJ",
    ];

    public async Task<ResultadoServico<ChatResponse>> ResponderAsync(ChatRequest pedido, CancellationToken ct = default)
    {
        // 1. Entender a pergunta
        IntencaoExtraida? intencao;
        try
        {
            intencao = await extrator.ExtrairAsync(pedido.Pergunta, ct, pedido.Contexto?.Descrever());
        }
        catch (TetoDeGastoAtingidoException ex)
        {
            logger.LogWarning("{Mensagem}", ex.Message);
            return ResultadoServico<ChatResponse>.Indisponivel(
                "O chat atingiu o limite diário de uso da IA. Volte amanhã ou use as rotas de análise, " +
                "que não usam IA: GET /api/v1/ocupacoes/{cbo}/analise e GET /api/v1/setores/{cnae}/analise.");
        }
        catch (ModeloIndisponivelException ex)
        {
            logger.LogWarning(ex, "IA indisponível na extração.");
            return ResultadoServico<ChatResponse>.Indisponivel(
                "A IA está indisponível no momento. Enquanto isso, use GET /api/v1/ocupacoes/{cbo}/analise.");
        }

        if (intencao is null)
            return Ok(SemDados("Não consegui entender a pergunta.", "Não entendi a pergunta.", null));

        intencao = ManterAssuntoDaConversa(intencao, pedido.Pergunta, pedido.Contexto);
        var comparar = await ResolverComparacaoAsync(intencao, pedido, ct);

        // Comparação pelos botões, ou "compare com Teresina" (a IA pôs Teresina como o lugar da pergunta):
        // o primeiro lugar é o da conversa.
        var lugarFixo = comparar is not null && (pedido.CompararCom is not null || MesmoLugar(intencao.Municipio, comparar))
            ? await LugarDoContextoAsync(pedido.Contexto, ct)
            : null;

        switch (intencao.Tipo)
        {
            case TipoIntencao.ForaDoEscopo:
                return Ok(SemDados(
                    "Eu analiso o mercado de trabalho brasileiro com dados públicos. Essa pergunta está fora do que consigo responder.",
                    "Pergunta fora do tema mercado de trabalho.", Entendimento(intencao)));
            case TipoIntencao.Negocio:
                return await ResponderNegocioAsync(intencao, pedido.Pergunta, ct, pedido.Contexto, comparar, lugarFixo);
        }

        // 2. Transformar nomes em códigos. Sem profissão na pergunta, vale a da conversa ("e em Teresina?").
        var contexto = pedido.Contexto;
        var ocupacaoDoContexto = intencao.Ocupacoes.Count == 0 && contexto?.CboFamilia is { } cboContexto
            ? await repositorio.ObterOcupacaoAsync(cboContexto, ct)
            : null;
        if (intencao.Ocupacoes.Count == 0 && ocupacaoDoContexto is null)
        {
            return Ok(SemDados(
                $"Qual profissão você quer avaliar{(intencao.Municipio is null ? "" : $" em {intencao.Municipio}")}?",
                "A pergunta não cita uma profissão.", Entendimento(intencao)));
        }

        // Onde: cidade, estado, região, o lugar da conversa ou o Brasil inteiro (quando nada disso).
        var lugar = lugarFixo ?? await ResolverLugarAsync(intencao, pedido.Pergunta, ct, contexto);
        if (lugar.Ambiguos.Count > 1)
        {
            return Ok(new ChatResponse(
                $"Existem várias cidades chamadas {intencao.Municipio}. De qual estado você está falando?",
                false, Entendimento(intencao), null, [], [], [AvisoEducativo],
                new SugestaoDto("Cidade com o mesmo nome em mais de um estado.",
                    lugar.Ambiguos.Select(m => m.NomeCompleto).ToList(), ModeloPergunta),
                false, null));
        }

        if (lugar.Area is null)
        {
            var uf = intencao.Uf is null ? "" : $" ({intencao.Uf})";
            return Ok(SemDados(
                $"Não encontrei a cidade \"{intencao.Municipio}\"{uf}. Confira o nome e, se puder, informe o estado.",
                "Cidade não encontrada.", Entendimento(intencao)));
        }

        var area = lugar.Area;
        var municipio = lugar.Municipio;
        var ocupacao = ocupacaoDoContexto
                       ?? await ResolverOcupacaoAsync(intencao.Ocupacoes, pedido.Pergunta, ct)
                       ?? await ResolverPelasPalavrasDaPerguntaAsync(pedido.Pergunta, municipio, ct);
        if (ocupacao is null)
        {
            var tentativas = string.Join("\", \"", intencao.Ocupacoes);
            return Ok(SemDados(
                $"Não encontrei a profissão \"{tentativas}\" no catálogo oficial de ocupações (CBO). " +
                "Tente um nome mais formal, como aparece na carteira de trabalho.",
                "Profissão não encontrada.", Entendimento(intencao, municipio: municipio, area: area)));
        }

        var entendimento = Entendimento(intencao, ocupacao, municipio, area);
        var avisosDoLugar = new List<string>();
        if (area.Nivel == NivelLocalidade.Brasil && !lugar.CitouLugar) avisosDoLugar.Add(AvisoBrasilInteiro);
        if (NomesDeProfissao.Familia(string.Join(" ", intencao.Ocupacoes.Append(pedido.Pergunta))) == ocupacao.CboFamilia
            && NomesDeProfissao.Aviso(ocupacao.CboFamilia) is { } avisoFamilia)
            avisosDoLugar.Add(avisoFamilia);

        // "Quais cidades do Nordeste mais contratam…?": ranking de cidades, não a análise de um lugar.
        if (momento is not null && PedidoDeRanking.Pede(pedido.Pergunta))
        {
            var areaRanking = AreaDoRanking(area);
            return await RankingAsync(ocupacao.Nome.ToLowerInvariant(), areaRanking,
                await momento.RankingCidadesOcupacaoAsync(ocupacao.CboFamilia, areaRanking, TamanhoRanking, ct),
                Entendimento(intencao, ocupacao, area: areaRanking));
        }

        // 3. Analisar (mesma lógica do GET /analise)
        var resultado = await analise.ObterAsync(ocupacao.CboFamilia, Consulta(area, intencao), ct);

        if (resultado.Status == StatusServico.Indisponivel)
            return ResultadoServico<ChatResponse>.Indisponivel(resultado.Mensagem!);
        if (resultado.Status == StatusServico.NaoEncontrado)
            return Ok(SemDados(resultado.Mensagem!, resultado.Mensagem!, entendimento));

        // "Compare Picos e Teresina": o mesmo assunto nos dois lugares, lado a lado.
        if (SegundoLugar(comparar, area) is { } areaB)
        {
            var resultadoB = await analise.ObterAsync(ocupacao.CboFamilia, Consulta(areaB, intencao), ct);
            if (resultadoB.Status == StatusServico.Indisponivel)
                return ResultadoServico<ChatResponse>.Indisponivel(resultadoB.Mensagem!);
            return await CompararAsync(pedido.Pergunta, ocupacao.Nome, entendimento,
                Comparado(resultado.Valor!), resultadoB.Valor is { } b ? Comparado(b) : SemDadosNoLugar(areaB),
                [.. resultado.Valor!.Fontes, .. resultadoB.Valor?.Fontes ?? []],
                [.. resultado.Valor!.Avisos, .. resultadoB.Valor?.Avisos ?? []], ct);
        }

        var dados = resultado.Valor!;
        if (!dados.DadosSuficientes || dados.Veredito is null)
        {
            var sugestao = dados.Sugestao!;
            return Ok(new ChatResponse(
                $"{sugestao.Motivo} O que consigo mostrar: {string.Join("; ", sugestao.DadosDisponiveis).ToLowerInvariant()}.",
                false, entendimento, null, [], dados.Fontes, [.. dados.Avisos, .. avisosDoLugar, AvisoEducativo], sugestao, false, null));
        }

        // 4. Redigir e conferir
        var texto = await redator.RedigirAsync(pedido.Pergunta, dados, _maxTokensResposta, ct);
        var resposta = dados.Veredito.Confianca == "baixa"
            ? $"{texto.Texto} Atenção: a confiança desta análise é baixa (poucos dados nesse lugar), então use-a com cautela."
            : texto.Texto;

        return Ok(new ChatResponse(
            resposta, true, entendimento, dados.Veredito, dados.Indicadores, dados.Fontes,
            [.. dados.Avisos, .. avisosDoLugar, AvisoEducativo], null, texto.GeradoPorIa, texto.GeradoPorIa ? modelo?.Nome : null,
            dados.Series));
    }

    /// <summary>
    /// "Vale a pena abrir uma padaria em JF?" ou "Como está o mercado do CNPJ X?": mesmo fluxo da
    /// carreira, com o avaliador de setor. Com CNPJ, o lugar e o setor vêm do cadastro da empresa.
    /// </summary>
    private async Task<ResultadoServico<ChatResponse>> ResponderNegocioAsync(
        IntencaoExtraida intencao, string pergunta, CancellationToken ct, ContextoConversa? contexto = null,
        LugarResolvido? comparar = null, LugarResolvido? lugarFixo = null)
    {
        if (analiseSetor is null || analiseEmpresa is null)
            return Ok(SemDadosNegocio("A análise de negócios não está disponível neste servidor.", "Análise de negócio desligada.",
                Entendimento(intencao)));

        if (intencao.Cnpj is { } cnpj)
        {
            var empresa = await analiseEmpresa.ObterAsync(cnpj, ct);
            if (empresa.Status == StatusServico.Indisponivel)
                return ResultadoServico<ChatResponse>.Indisponivel(empresa.Mensagem!);
            if (empresa.Status == StatusServico.NaoEncontrado)
                return Ok(SemDadosNegocio(empresa.Mensagem!, empresa.Mensagem!, Entendimento(intencao)));

            var e = empresa.Valor!;
            if (e.MercadoBrasil is { DadosSuficientes: true } brasil)
            {
                var setorEmpresa = new Setor(e.Mercado.Setor.CnaeClasse, e.Mercado.Setor.Nome, e.Mercado.Setor.Secao);
                var entendimentoEmpresa = Entendimento(intencao, setor: setorEmpresa) with
                {
                    Local = e.Mercado.Local.Nome, NivelLocal = e.Mercado.Local.Nivel, CodigoLocal = e.Mercado.Local.Codigo,
                };
                return await CompararAsync(pergunta, e.Mercado.Setor.Nome, entendimentoEmpresa,
                    Comparado(e.Mercado), Comparado(brasil), [.. e.Mercado.Fontes, .. brasil.Fontes],
                    [.. e.Avisos, .. e.Mercado.Avisos], ct);
            }
            return await RedigirNegocioAsync(pergunta, intencao, e.Mercado, e.Empresa, e.Avisos, [], ct);
        }

        // Sem negócio na pergunta, vale o da conversa ("e em Teresina?").
        var setor = await ResolverSetorAsync(intencao.Setor, pergunta, ct)
                    ?? (intencao.Setor is null && contexto?.CnaeClasse is { } cnaeContexto
                        ? await repositorio.ObterSetorAsync(cnaeContexto, ct)
                        : null);
        if (setor is null)
        {
            return Ok(intencao.Setor is null
                ? SemDadosNegocio("Qual tipo de negócio você quer avaliar? Por exemplo: o ramo e a cidade.",
                    "A pergunta não cita um tipo de negócio.", Entendimento(intencao))
                : SemDadosNegocio($"Não encontrei \"{intencao.Setor}\" na classificação oficial de atividades (CNAE). " +
                    "Tente descrever o ramo de outro jeito.", "Tipo de negócio não encontrado.", Entendimento(intencao)));
        }

        var lugar = lugarFixo ?? await ResolverLugarAsync(intencao, pergunta, ct, contexto);
        if (lugar.Ambiguos.Count > 1)
        {
            return Ok(new ChatResponse(
                $"Existem várias cidades chamadas {intencao.Municipio}. De qual estado você está falando?",
                false, Entendimento(intencao, setor: setor), null, [], [], [AvisoEducativo],
                new SugestaoDto("Cidade com o mesmo nome em mais de um estado.",
                    lugar.Ambiguos.Select(m => m.NomeCompleto).ToList(), ModeloPerguntaNegocio),
                false, null));
        }

        if (lugar.Area is null)
        {
            return Ok(SemDadosNegocio($"Não encontrei a cidade \"{intencao.Municipio}\". Confira o nome e, se puder, informe o estado.",
                "Cidade não encontrada.", Entendimento(intencao, setor: setor)));
        }

        if (momento is not null && PedidoDeRanking.Pede(pergunta))
        {
            var areaRanking = AreaDoRanking(lugar.Area);
            return await RankingAsync($"no setor de {setor.Nome.ToLowerInvariant()}", areaRanking,
                await momento.RankingCidadesSetorAsync(setor.CnaeClasse, areaRanking, TamanhoRanking, ct),
                Entendimento(intencao, area: areaRanking, setor: setor));
        }

        var avisosDoLugar = lugar.Area.Nivel == NivelLocalidade.Brasil && !lugar.CitouLugar ? new[] { AvisoBrasilInteiro } : [];
        var resultado = await analiseSetor.ObterAsync(setor.CnaeClasse, Consulta(lugar.Area, intencao), ct);
        if (resultado.Status == StatusServico.Indisponivel)
            return ResultadoServico<ChatResponse>.Indisponivel(resultado.Mensagem!);
        if (resultado.Status == StatusServico.NaoEncontrado)
            return Ok(SemDadosNegocio(resultado.Mensagem!, resultado.Mensagem!, Entendimento(intencao, setor: setor)));

        if (SegundoLugar(comparar, lugar.Area) is { } areaB)
        {
            var resultadoB = await analiseSetor.ObterAsync(setor.CnaeClasse, Consulta(areaB, intencao), ct);
            if (resultadoB.Status == StatusServico.Indisponivel)
                return ResultadoServico<ChatResponse>.Indisponivel(resultadoB.Mensagem!);
            var entendimentoA = Entendimento(intencao, municipio: lugar.Municipio, area: lugar.Area, setor: setor);
            return await CompararAsync(pergunta, setor.Nome, entendimentoA,
                Comparado(resultado.Valor!), resultadoB.Valor is { } b ? Comparado(b) : SemDadosNoLugar(areaB),
                [.. resultado.Valor!.Fontes, .. resultadoB.Valor?.Fontes ?? []],
                [.. resultado.Valor!.Avisos, .. resultadoB.Valor?.Avisos ?? []], ct);
        }

        return await RedigirNegocioAsync(pergunta, intencao, resultado.Valor!, null, [], avisosDoLugar, ct, lugar.Municipio);
    }

    private async Task<ResultadoServico<ChatResponse>> RedigirNegocioAsync(
        string pergunta, IntencaoExtraida intencao, AnaliseSetorResponse dados, EmpresaDto? empresa,
        IReadOnlyList<string> avisosEmpresa, IReadOnlyList<string> avisosDoLugar, CancellationToken ct, Municipio? municipio = null)
    {
        var setor = new Setor(dados.Setor.CnaeClasse, dados.Setor.Nome, dados.Setor.Secao);
        var entendimento = Entendimento(intencao, municipio: municipio, setor: setor) with
        {
            Local = dados.Local.Nome, NivelLocal = dados.Local.Nivel, CodigoLocal = dados.Local.Codigo,
        };
        // O aviso de investimento do setor já diz que é análise educativa: não repetir o genérico.
        var avisos = new List<string>([.. avisosEmpresa, .. dados.Avisos, .. avisosDoLugar]);
        if (!avisos.Any(a => a.Contains("recomendação"))) avisos.Add(AvisoEducativo);

        if (!dados.DadosSuficientes || dados.Veredito is null)
        {
            var sugestao = dados.Sugestao!;
            return Ok(new ChatResponse(
                $"{sugestao.Motivo} O que consigo mostrar: {string.Join("; ", sugestao.DadosDisponiveis).ToLowerInvariant()}.",
                false, entendimento, null, [], dados.Fontes, avisos, sugestao, false, null));
        }

        var texto = await redator.RedigirSetorAsync(pergunta, dados, empresa, _maxTokensResposta, ct);
        var resposta = dados.Veredito.Confianca == "baixa"
            ? $"{texto.Texto} Atenção: a confiança desta análise é baixa (poucos dados nesse lugar), então use-a com cautela."
            : texto.Texto;

        return Ok(new ChatResponse(resposta, true, entendimento, dados.Veredito, dados.Indicadores, dados.Fontes, avisos,
            null, texto.GeradoPorIa, texto.GeradoPorIa ? modelo?.Nome : null, dados.Series));
    }

    /// <summary>
    /// O tipo de negócio dito pela IA, procurado no catálogo CNAE; se a IA não disse, um nome
    /// popular escrito na própria pergunta ("farmácia", "academia"…).
    /// </summary>
    private async Task<Setor?> ResolverSetorAsync(string? nome, string pergunta, CancellationToken ct)
    {
        if (nome is not null)
        {
            var encontrados = await repositorio.BuscarSetoresAsync(nome, 1, ct);
            if (encontrados.Count > 0) return encontrados[0].Setor;
        }

        return NomesDeNegocio.Classe(pergunta) is { } classe ? await repositorio.ObterSetorAsync(classe, ct) : null;
    }

    private static ChatResponse SemDadosNegocio(string resposta, string motivo, EntendimentoDto? entendimento) => new(
        resposta, false, entendimento, null, [], [], [AvaliadorSetorAviso],
        new SugestaoDto(motivo, OQueSeiFazer, ModeloPerguntaNegocio), false, null);

    private const string AvaliadorSetorAviso = Services.Analise.AvaliadorSetor.AvisoInvestimento;

    /// <summary>Resultado da escolha do lugar. <c>Area</c> nula = a cidade citada não foi encontrada.</summary>
    private sealed record LugarResolvido(Localidade? Area, Municipio? Municipio, IReadOnlyList<Municipio> Ambiguos, bool CitouLugar);

    /// <summary>
    /// Decide onde analisar, sem confiar cegamente na IA: o que está escrito na pergunta vale mais
    /// que o palpite dela. Ordem: cidade → estado → região → Brasil inteiro.
    /// </summary>
    private async Task<LugarResolvido> ResolverLugarAsync(
        IntencaoExtraida intencao, string pergunta, CancellationToken ct, ContextoConversa? contexto = null)
    {
        var normalizada = TextoBusca.Normalizar(pergunta);

        // Na continuação, a IA recebe o contexto e às vezes copia a cidade dele: a cidade só vale
        // se estiver escrita na pergunta nova, e "Brasil" escrito na pergunta vale mais que ela.
        // Caso real: "…no Brasil?" virou Brasília, porque a IA pôs "Brasil" (ou "Brasília") no campo da
        // cidade e a busca de municípios acha "Brasília" pelo trecho "brasil". "Brasil" é o país; e quando
        // a pessoa escreve "Brasil", a cidade da IA só vale se também estiver escrita na pergunta.
        var municipioDaIa = intencao.Municipio;
        if (municipioDaIa is not null && TextoBusca.Normalizar(municipioDaIa) is "brasil" or "brasil inteiro")
            municipioDaIa = null;
        var citaBrasil = RegexBrasil().IsMatch(normalizada);
        if (municipioDaIa is not null && (contexto is not null || citaBrasil)
            && !normalizada.Contains(TextoBusca.Normalizar(municipioDaIa).Split(' ')[0]))
            municipioDaIa = null;
        if (municipioDaIa is null && citaBrasil
            && Geografia.EstadoNaPergunta(pergunta) is null && Geografia.RegiaoNaPergunta(pergunta) is null)
            return new(Localidade.Brasil, null, [], true);

        if (municipioDaIa is { } nome)
        {
            // A IA às vezes põe o estado no campo da cidade ("Piauí"), ou a pessoa fala do "estado de São Paulo".
            if (Geografia.Estado(nome) is { } estadoNoCampo && FalaDoEstado(estadoNoCampo, normalizada))
                return new(estadoNoCampo.Localidade, null, [], true);

            var (municipio, ambiguos) = await ResolverMunicipioAsync(nome, intencao.Uf, pergunta, ct);
            return new(municipio is null ? null : Localidade.DoMunicipio(municipio), municipio, ambiguos, true);
        }

        var estado = Geografia.EstadoNaPergunta(pergunta)
                     ?? (Geografia.Estado(intencao.Uf) is { } daIa && CitaOEstado(daIa, normalizada) ? daIa : null);
        if (estado is not null) return new(estado.Localidade, null, [], true);

        var regiao = Geografia.RegiaoNaPergunta(pergunta)
                     ?? (Geografia.Regiao(intencao.Regiao) is { } r && normalizada.Replace('-', ' ').Contains(
                         TextoBusca.Normalizar(r.Nome).Replace('-', ' ')) ? r : null);
        if (regiao is not null) return new(regiao.Localidade, null, [], true);

        // A pergunta não cita lugar: vale o da conversa ("e técnico de enfermagem?", "abrir uma farmácia aqui").
        if (await LugarDoContextoAsync(contexto, ct) is { } doContexto) return doContexto;

        return new(Localidade.Brasil, null, [], false);
    }

    private Task<LugarResolvido?> LugarDoContextoAsync(ContextoConversa? contexto, CancellationToken ct) =>
        LugarPorCodigoAsync(contexto?.NivelLocal, contexto?.CodigoLocal, ct);

    private async Task<LugarResolvido?> LugarPorCodigoAsync(string? nivel, string? codigoLocal, CancellationToken ct)
    {
        if (nivel is null) return null;
        var codigo = codigoLocal ?? "";
        switch (nivel)
        {
            case "municipio":
                var municipio = await repositorio.ObterMunicipioAsync(codigo, ct);
                return municipio is null ? null : new(Localidade.DoMunicipio(municipio), municipio, [], true);
            case "estado":
                return Geografia.Estado(codigo) is { } estado ? new(estado.Localidade, null, [], true) : null;
            case "regiao":
                return Geografia.Regiao(codigo) is { } regiao ? new(regiao.Localidade, null, [], true) : null;
            default:
                return new(Localidade.Brasil, null, [], true);
        }
    }

    [GeneratedRegex(@"\bbrasil\b")]
    private static partial Regex RegexBrasil();

    // ---- Assunto da conversa ----

    /// <summary>
    /// Caso real: na conversa sobre o negócio de software em Picos, "compare … nessa área" voltou da IA
    /// como a profissão "desenvolvedor", que não estava na pergunta. Com conversa em andamento, a
    /// profissão ou o negócio da IA só valem se estiverem escritos na pergunta nova; senão, continua o
    /// assunto da conversa.
    /// </summary>
    private static IntencaoExtraida ManterAssuntoDaConversa(IntencaoExtraida i, string pergunta, ContextoConversa? contexto)
    {
        if (contexto?.Intencao is not { } assunto || i.Tipo == TipoIntencao.ForaDoEscopo || i.Cnpj is not null) return i;

        var normalizada = TextoBusca.Normalizar(pergunta);
        var temProfissao = i.Ocupacoes.Any(o => EscritoNaPergunta(o, normalizada)) || NomesDeProfissao.Familia(pergunta) is not null;
        var temNegocio = (i.Setor is { } setor && EscritoNaPergunta(setor, normalizada)) || NomesDeNegocio.Classe(pergunta) is not null;
        if (temProfissao || temNegocio)
            return i with { Ocupacoes = temProfissao ? i.Ocupacoes : [], Setor = temNegocio ? i.Setor : null };

        return i with
        {
            Tipo = assunto == "negocio" ? TipoIntencao.Negocio : TipoIntencao.Carreira,
            Ocupacoes = [],
            Setor = null,
        };
    }

    /// <summary>Alguma palavra significativa do nome (5+ letras, no singular) aparece na pergunta.</summary>
    private static bool EscritoNaPergunta(string nome, string perguntaNormalizada)
    {
        var palavras = TextoBusca.Normalizar(nome).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 5).Select(NomesDeNegocio.Singular).ToList();
        return palavras.Count == 0
            ? perguntaNormalizada.Contains(TextoBusca.Normalizar(nome))
            : palavras.Any(perguntaNormalizada.Contains);
    }

    // ---- Ranking de cidades ----

    public const int TamanhoRanking = 10;
    private const int CidadesNoTexto = 5;

    /// <summary>Ranking é de cidades dentro de uma área: numa cidade, vale o estado dela.</summary>
    private static Localidade AreaDoRanking(Localidade area) =>
        area.Nivel == NivelLocalidade.Municipio ? Geografia.AreaAcima(area) ?? Localidade.Brasil : area;

    /// <summary>
    /// Texto montado pelo código (sem IA): é uma lista de números, e a IA não acrescentaria nada além
    /// do risco de trocar uma cidade de lugar.
    /// </summary>
    private static Task<ResultadoServico<ChatResponse>> RankingAsync(string assunto, Localidade area,
        ResultadoFonte<RankingCidades> resultado, EntendimentoDto entendimento)
    {
        if (resultado.Status == StatusDado.Erro)
            return Task.FromResult(ResultadoServico<ChatResponse>.Indisponivel(resultado.Motivo!));
        if (resultado is not { TemDados: true, Dados.Cidades.Count: > 0 })
        {
            return Task.FromResult(Ok(SemDados(
                resultado.Motivo ?? $"O CAGED não registra contratações de {assunto} {area.Em} nos últimos 12 meses.",
                "Sem contratações no período.", entendimento)));
        }

        var ranking = resultado.Dados!;
        static string Sinal(int v) => v > 0 ? $"+{Formatar.Numero(v)}" : Formatar.Numero(v);
        var lista = string.Join("; ", ranking.Cidades.Take(CidadesNoTexto).Select(c =>
            $"{c.Nome}, com {Formatar.Numero(c.Admissoes)} contratações (saldo de {Sinal(c.Saldo)})"));
        var texto = $"Nos últimos 12 meses ({ranking.Periodo}), as cidades {area.De} que mais contrataram {assunto} " +
                    $"com carteira assinada foram: {lista}. A lista é pelo número de contratações (admissões); o saldo " +
                    "(contratações menos desligamentos) mostra se a cidade contratou mais do que demitiu. " +
                    "Escolha uma cidade para ver a análise completa dela.";

        var avisos = new List<string>
        {
            "O ranking usa as contratações com carteira assinada do Novo CAGED. Contratações são vagas preenchidas, " +
            "não vagas abertas, e cidades grandes tendem a aparecer primeiro porque têm mais empregos.",
            MomentoAtual.Aviso,
            AvisoEducativo,
        };
        return Task.FromResult(Ok(new ChatResponse(
            texto, true, entendimento, null, [], [resultado.ParaFonte(ranking.Periodo)], avisos, null, false, null,
            Ranking: ranking.Cidades.Select(c => new CidadeRankingDto(c.Nome, c.CodigoIbge, c.Admissoes, c.Desligamentos, c.Saldo)).ToList())));
    }

    // ---- Comparação entre dois lugares ----

    /// <summary>O segundo lugar: escolhido nos botões (com código) ou escrito na pergunta (pela IA, conferido).</summary>
    private async Task<LugarResolvido?> ResolverComparacaoAsync(IntencaoExtraida i, ChatRequest pedido, CancellationToken ct)
    {
        if (pedido.CompararCom is { } escolhido)
            return await LugarPorCodigoAsync(escolhido.NivelLocal, escolhido.CodigoLocal, ct);

        if (i.CompararCom is not { } nome) return null;
        var normalizada = TextoBusca.Normalizar(pedido.Pergunta);
        if (!EscritoNaPergunta(nome, normalizada)) return null;

        if (TextoBusca.Normalizar(nome) == "brasil") return new(Localidade.Brasil, null, [], true);
        if (Geografia.Regiao(nome) is { } regiao) return new(regiao.Localidade, null, [], true);
        if (Geografia.Estado(nome) is { } estado && !Geografia.NomeIgualAoDaCapital(estado)) return new(estado.Localidade, null, [], true);

        var (municipio, _) = await ResolverMunicipioAsync(nome, null, pedido.Pergunta, ct);
        return municipio is null ? null : new(Localidade.DoMunicipio(municipio), municipio, [], true);
    }

    /// <summary>O lugar a comparar com o primeiro (nenhum se for o mesmo).</summary>
    private static Localidade? SegundoLugar(LugarResolvido? comparar, Localidade area) =>
        comparar?.Area is { } areaB && areaB.Chave != area.Chave ? areaB : null;

    /// <summary>A cidade que a IA pôs na pergunta é o próprio lugar a comparar.</summary>
    private static bool MesmoLugar(string? municipioDaIa, LugarResolvido comparar) =>
        municipioDaIa is not null && comparar.Area is { } area
        && TextoBusca.Normalizar(area.Nome).StartsWith(TextoBusca.Normalizar(municipioDaIa), StringComparison.Ordinal);

    private static LugarComparadoDto Comparado(AnaliseCarreiraResponse r) =>
        new(r.Local, r.DadosSuficientes && r.Veredito is not null, r.Veredito, r.Indicadores, r.Series);

    private static LugarComparadoDto Comparado(AnaliseSetorResponse r) =>
        new(r.Local, r.DadosSuficientes && r.Veredito is not null, r.Veredito, r.Indicadores, r.Series);

    private static LugarComparadoDto SemDadosNoLugar(Localidade area) => new(area.ParaDto(), false, null, [], []);

    private async Task<ResultadoServico<ChatResponse>> CompararAsync(string pergunta, string assunto, EntendimentoDto entendimento,
        LugarComparadoDto a, LugarComparadoDto b, IEnumerable<FonteDto> fontes, IEnumerable<string> avisos, CancellationToken ct)
    {
        var conclusao = (a.Veredito, b.Veredito) switch
        {
            ({ } va, { } vb) => ConclusaoComparacao.Decidir(a.Local.Nome, va.Pontos, b.Local.Nome, vb.Pontos),
            ({ }, null) => new ConclusaoComparacao.Resultado($"Só há dados suficientes para {a.Local.Nome}", a.Local.Nome, b.Local.Nome),
            (null, { }) => new ConclusaoComparacao.Resultado($"Só há dados suficientes para {b.Local.Nome}", b.Local.Nome, a.Local.Nome),
            _ => null,
        };
        if (conclusao is null)
            return Ok(SemDados($"Não há dados suficientes sobre {assunto.ToLowerInvariant()} em {a.Local.Nome} nem em {b.Local.Nome}.",
                "Sem dados nos dois lugares.", entendimento));

        var texto = await redator.RedigirComparacaoAsync(pergunta, assunto, a, b, conclusao, _maxTokensResposta, ct);
        return Ok(new ChatResponse(
            texto.Texto, true, entendimento, null, [], fontes.DistinctBy(f => f.Nome).ToList(),
            [.. avisos.Distinct(), AvisoEducativo], null, texto.GeradoPorIa, texto.GeradoPorIa ? modelo?.Nome : null,
            null, [a, b]));
    }

    /// <summary>
    /// "Piauí" no campo da cidade é o estado. Para São Paulo e Rio de Janeiro (nomes de capitais)
    /// só é o estado se a pessoa escreveu "estado"; nos outros, só não é se escreveu "cidade de".
    /// </summary>
    private static bool FalaDoEstado(Estado estado, string perguntaNormalizada)
    {
        var nome = Regex.Escape(TextoBusca.Normalizar(estado.Nome));
        return Geografia.NomeIgualAoDaCapital(estado)
            ? Regex.IsMatch(perguntaNormalizada, $@"\bestado (de|do|da) {nome}\b")
            : !Regex.IsMatch(perguntaNormalizada, $@"\bcidade (de|do|da) {nome}\b");
    }

    /// <summary>
    /// A UF dada pela IA só vale se a pergunta citar o estado: pela sigla, pelo nome ou pela
    /// primeira palavra do nome ("Minas" → MG). Senão é palpite e a análise vai para o Brasil.
    /// </summary>
    private static bool CitaOEstado(Estado estado, string perguntaNormalizada)
    {
        var primeira = TextoBusca.Normalizar(estado.Nome).Split(' ')[0];
        return Regex.IsMatch(perguntaNormalizada, $@"\b({Regex.Escape(estado.Sigla.ToLowerInvariant())}|{Regex.Escape(primeira)})\b")
               && (primeira.Length >= 4 || perguntaNormalizada.Contains(TextoBusca.Normalizar(estado.Nome)));
    }

    private static AnaliseQuery Consulta(Localidade area, IntencaoExtraida i) => area.Nivel switch
    {
        NivelLocalidade.Municipio => new AnaliseQuery { Municipio = area.Codigo, Anos = i.Anos, Desde = i.Desde, Ate = i.Ate },
        NivelLocalidade.Estado => new AnaliseQuery { Uf = Geografia.Estado(area.Codigo)!.Sigla, Anos = i.Anos, Desde = i.Desde, Ate = i.Ate },
        NivelLocalidade.Regiao => new AnaliseQuery { Regiao = area.Codigo, Anos = i.Anos, Desde = i.Desde, Ate = i.Ate },
        _ => new AnaliseQuery { Anos = i.Anos, Desde = i.Desde, Ate = i.Ate },
    };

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
        // Nome popular ("desenvolvedor") que a CBO registra noutra família: vem antes do catálogo.
        foreach (var texto in nomes.Append(pergunta))
        {
            if (NomesDeProfissao.Familia(texto) is { } familia
                && await repositorio.ObterOcupacaoAsync(familia, ct) is { } popular)
                return popular;
        }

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
    private async Task<Ocupacao?> ResolverPelasPalavrasDaPerguntaAsync(string pergunta, Municipio? municipio, CancellationToken ct)
    {
        var palavrasCidade = municipio is null ? [] : TextoBusca.Termos(municipio.Nome).ToHashSet();
        palavrasCidade.UnionWith(PalavrasDeLugar);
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

    /// <summary>Nomes de estados e regiões nunca são nome de profissão.</summary>
    private static readonly HashSet<string> PalavrasDeLugar =
        Geografia.Estados.SelectMany(e => TextoBusca.Termos(e.Nome))
            .Concat(Geografia.Regioes.SelectMany(r => TextoBusca.Termos(r.Nome.Replace('-', ' '))))
            .ToHashSet();

    private static EntendimentoDto Entendimento(
        IntencaoExtraida i, Ocupacao? ocupacao = null, Municipio? municipio = null, Localidade? area = null, Setor? setor = null) => new(
        i.Tipo switch { TipoIntencao.Carreira => "carreira", TipoIntencao.Negocio => "negocio", _ => "fora_do_escopo" },
        ocupacao?.Nome ?? (i.Tipo == TipoIntencao.Carreira ? i.Ocupacoes.FirstOrDefault() : null),
        ocupacao?.CboFamilia,
        municipio?.NomeCompleto ?? i.Municipio,
        municipio?.CodigoIbge,
        i.Anos,
        area?.Nome,
        area is null ? null : Mapeamento.NivelTexto(area.Nivel),
        setor?.Nome ?? (i.Tipo == TipoIntencao.Negocio ? i.Setor : null),
        setor?.CnaeClasse,
        area?.Codigo);

    private static ChatResponse SemDados(string resposta, string motivo, EntendimentoDto? entendimento) => new(
        resposta, false, entendimento, null, [], [], [AvisoEducativo],
        new SugestaoDto(motivo, OQueSeiFazer, ModeloPergunta), false, null);

    private static ResultadoServico<ChatResponse> Ok(ChatResponse resposta) => ResultadoServico<ChatResponse>.Ok(resposta);
}
