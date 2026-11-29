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
    int? Pontos = null,
    string? Calculo = null);            // a conta, com numerador, denominador e anos (transparência)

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
    string? NivelLocal = null,          // "municipio" | "estado" | "regiao" | "brasil"
    string? Setor = null,               // negócio: nome da classe CNAE
    string? CnaeClasse = null,
    string? CodigoLocal = null);        // código IBGE do lugar, para mandar de volta como contexto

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
    string? Modelo,
    IReadOnlyList<SerieDto>? Series = null, // emprego e salário ano a ano, para os gráficos da tela
    IReadOnlyList<LugarComparadoDto>? Comparacao = null, // quando a pergunta compara dois lugares
    IReadOnlyList<CidadeRankingDto>? Ranking = null);     // quando a pergunta pede "quais cidades mais contratam"

/// <summary>Uma cidade no ranking de contratações com carteira (Novo CAGED, últimos 12 meses).</summary>
public sealed record CidadeRankingDto(string Municipio, string CodigoIbge, int Admissoes, int Desligamentos, int Saldo);

/// <summary>Um dos lugares de uma comparação: o veredito e os números de cada um, lado a lado.</summary>
public sealed record LugarComparadoDto(
    LocalDto Local,
    bool DadosSuficientes,
    VereditoDto? Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series);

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

/// <summary>Setor econômico (classe CNAE de 5 dígitos).</summary>
/// <param name="Secao">Letra da seção CNAE (G = comércio, C = indústria…).</param>
public sealed record SetorDto(string CnaeClasse, string Nome, string Secao);

/// <summary>Resultado da busca de setor: a classe CNAE e o nome de subclasse que casou com o texto.</summary>
public sealed record SetorBuscaDto(string CnaeClasse, string Nome, string TituloEncontrado);

/// <summary>"Vale a pena abrir um negócio desse setor nesse lugar?"</summary>
public sealed record AnaliseSetorResponse(
    SetorDto Setor,
    LocalDto Local,
    bool DadosSuficientes,
    VereditoDto? Veredito,
    IReadOnlyList<IndicadorDto> Indicadores,
    IReadOnlyList<SerieDto> Series,
    IReadOnlyList<FonteDto> Fontes,
    IReadOnlyList<string> Avisos,
    SugestaoDto? Sugestao);

/// <summary>
/// Dados públicos do CNPJ usados na análise. Sem sócios (LGPD) e sem contatos: não ajudam a
/// analisar o mercado.
/// </summary>
public sealed record EmpresaDto(
    string Cnpj,                        // com máscara: 00.000.000/0001-91
    string RazaoSocial,
    string? NomeFantasia,
    string Situacao,                    // "ATIVA", "BAIXADA"…
    string CnaeSubclasse,
    string Atividade,
    string Municipio,
    string Uf,
    string? Porte,
    DateOnly? Abertura);

/// <summary>A empresa e a análise do mercado do setor dela, na cidade onde está.</summary>
public sealed record AnaliseEmpresaResponse(
    EmpresaDto Empresa,
    AnaliseSetorResponse Mercado,
    IReadOnlyList<string> Avisos,
    AnaliseSetorResponse? MercadoBrasil = null); // empresa de grande porte: o setor também no Brasil inteiro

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
