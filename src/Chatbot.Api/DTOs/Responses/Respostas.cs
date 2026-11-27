namespace Chatbot.Api.DTOs.Responses;

// Contratos de saída da API (viram JSON em camelCase).

public sealed record MunicipioDto(string Codigo, string Nome, string Uf);

public sealed record OcupacaoDto(string CboFamilia, string Nome);

/// <summary>Onde a análise foi feita.</summary>
/// <param name="Nivel">"municipio" | "estado" | "regiao" | "brasil".</param>
/// <param name="Codigo">Código IBGE (7 dígitos para município, 2 para estado, 1 para região; vazio para o Brasil).</param>
/// <param name="Nome">"Juiz de Fora (MG)", "PI", "Nordeste" ou "Brasil".</param>
public sealed record LocalDto(string Nivel, string Codigo, string Nome);

/// <summary>Resultado da busca de ocupação: a família CBO e o título que casou com o texto digitado.</summary>
public sealed record OcupacaoBuscaDto(string CboFamilia, string Nome, string TituloEncontrado);

public sealed record PontoSerieDto(int Ano, decimal Valor);

public sealed record SerieDto(string Nome, string Unidade, IReadOnlyList<PontoSerieDto> Pontos);

public sealed record IndicadorDto(
    string Codigo,
    string Nome,
    decimal? Valor,
    string Unidade,
    string Status,
    string? Interpretacao,
    string Fonte,
    int? Pontos = null);

public sealed record VereditoDto(
    string Nivel,                       // "verde" | "amarelo" | "vermelho"
    string Rotulo,                      // "Boa aposta" | "Depende" | "Cuidado"
    int Pontos,
    string Confianca,                   // "alta" | "media" | "baixa"
    IReadOnlyList<string> Motivos);

/// <summary>O que o agente entendeu da pergunta (para o usuário conferir).</summary>
public sealed record EntendimentoDto(
    string Intencao,                    // "carreira" | "negocio" | "fora_do_escopo"
    string? Ocupacao,
    string? CboFamilia,
    string? Municipio,
    string? CodigoMunicipio,
    int Anos,
    string? Local = null,               // onde a análise foi feita: cidade, estado, região ou "Brasil"
    string? NivelLocal = null);         // "municipio" | "estado" | "regiao" | "brasil"

public sealed record ChatResponse(
    string Resposta,                    // texto em linguagem simples
    bool DadosSuficientes,
    EntendimentoDto? Entendimento,
    VereditoDto? Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos,
    SugestaoDto? Sugestao,              // preenchido quando DadosSuficientes = false
    bool TextoGeradoPorIa,              // false = texto padrão montado pelo código
    string? Modelo);

public sealed record AnaliseCarreiraResponse(
    OcupacaoDto Ocupacao,
    LocalDto Local,
    bool DadosSuficientes,
    VereditoDto? Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series,
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos,
    SugestaoDto? Sugestao);

public sealed record FonteDto(
    string Nome,
    string Periodo,
    DateTimeOffset ConsultadoEm,
    bool DoCache);

public sealed record SugestaoDto(
    string Motivo,
    IReadOnlyList<string> DadosDisponiveis,
    string ModeloPergunta);

public sealed record PerfilMunicipioResponse(
    MunicipioDto Municipio,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series,
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos);

public sealed record EmpregoOcupacaoResponse(
    OcupacaoDto Ocupacao,
    MunicipioDto Municipio,
    bool DadosSuficientes,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series,
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos,
    SugestaoDto? Sugestao);
