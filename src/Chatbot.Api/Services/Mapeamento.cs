using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Services;

/// <summary>Converte objetos de domínio (Models) nos contratos da API (DTOs).</summary>
public static class Mapeamento
{
    public const string AvisoRais =
        "A RAIS conta só empregos formais (carteira assinada e servidores públicos). Autônomos, MEI e informais não aparecem.";

    public const string AvisoSalarioNominal =
        "Salários em valores da época, sem correção pela inflação.";

    public static MunicipioDto ParaDto(this Municipio m) => new(m.CodigoIbge, m.Nome, m.Uf);

    public static OcupacaoDto ParaDto(this Ocupacao o) => new(o.CboFamilia, o.Nome);

    public static SerieDto ParaDto(this SerieTemporal s) =>
        new(s.Nome, s.Unidade, s.Pontos.Select(p => new PontoSerieDto(p.Ano, p.Valor)).ToList());

    public static FonteDto ParaFonte<T>(this ResultadoFonte<T> r, string periodo) =>
        new(r.Fonte, periodo, r.ConsultadoEm, r.DoCache);

    public static IndicadorDto Indicador(string codigo, string nome, decimal? valor, string unidade, string fonte) =>
        new(codigo, nome, valor, unidade, valor is null ? "sem_dado" : "ok", null, fonte);

    public static IndicadorDto ParaDto(this Indicador i) =>
        new(i.Codigo, i.Nome, i.Valor, i.Unidade, ParaTexto(i.Status), i.Interpretacao, i.Fonte, i.Pontos);

    public static VereditoDto ParaDto(this Veredito v) =>
        new(v.Nivel.ToString().ToLowerInvariant(), v.Rotulo, v.Pontos, v.Confianca.ToString().ToLowerInvariant(), v.Motivos);

    public static string ParaTexto(StatusDado status) => status switch
    {
        StatusDado.Ok => "ok",
        StatusDado.SemDado => "sem_dado",
        _ => "erro",
    };

    /// <summary>Resposta padrão quando não há dado da ocupação na cidade: o que falta, o que existe e como perguntar.</summary>
    public static SugestaoDto SugestaoOcupacaoSemDados(Ocupacao ocupacao, Municipio municipio, string motivo) => new(
        motivo,
        [
            $"Perfil de {municipio.NomeCompleto}: população e total de empregos formais",
            $"Emprego de {ocupacao.Nome.ToLowerInvariant()} em cidades maiores da região",
            "Emprego de ocupações parecidas nesta cidade",
        ],
        "Como está o emprego de [ocupação] em [cidade] nos últimos [5] anos?");

    /// <summary>Taxa (0,0456) → percentual com uma casa (4,6).</summary>
    public static decimal? Percentual(decimal? taxa) => taxa is null ? null : Math.Round(taxa.Value * 100, 1);

    public static decimal? Razao(decimal? parte, decimal? todo) =>
        parte is null || todo is null or 0 ? null : Math.Round(parte.Value / todo.Value * 100, 1);
}
