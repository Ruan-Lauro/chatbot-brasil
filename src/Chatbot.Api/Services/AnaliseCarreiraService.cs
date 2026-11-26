using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Api.Services.Analise;
using static Chatbot.Api.Services.Mapeamento;

namespace Chatbot.Api.Services;

/// <summary>Caso de uso da análise de carreira (usado pelo controller e pelo agente de chat).</summary>
public interface IAnaliseCarreiraService
{
    Task<ResultadoServico<AnaliseCarreiraResponse>> ObterAsync(string cboFamilia, EmpregoQuery query, CancellationToken ct = default);
}

/// <summary>
/// "Vale a pena trabalhar com [ocupação] em [cidade]?": busca os dados nas fontes,
/// entrega ao <see cref="AvaliadorCarreira"/> e monta a resposta da API.
/// </summary>
public sealed class AnaliseCarreiraService(
    IRepositorioReferencia repositorio,
    IFonteEmprego fonteEmprego,
    IFonteInflacao fonteInflacao,
    IAvaliador<DadosCarreira> avaliador,
    IFonteEducacao? fonteEducacao = null) : IAnaliseCarreiraService
{
    public async Task<ResultadoServico<AnaliseCarreiraResponse>> ObterAsync(
        string cboFamilia, EmpregoQuery query, CancellationToken ct = default)
    {
        var ocupacao = await repositorio.ObterOcupacaoAsync(cboFamilia, ct);
        if (ocupacao is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado($"Não existe família CBO {cboFamilia}.");

        var municipio = await repositorio.ObterMunicipioAsync(query.Municipio, ct);
        if (municipio is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado($"Não existe município com código IBGE {query.Municipio}.");

        // A série da cidade é obrigatória; as demais enriquecem a análise e podem faltar.
        // Em sequência porque os decorators de cache compartilham o mesmo DbContext.
        var local = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, municipio, ct);
        if (local.Status == StatusDado.Erro)
            return ResultadoServico<AnaliseCarreiraResponse>.Indisponivel(local.Motivo!);
        if (!local.TemDados)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, municipio, local.Motivo!));

        var estado = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, municipio.Estado, ct);
        var brasil = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, Localidade.Brasil, ct);
        var totalLocal = await fonteEmprego.ObterSerieTotalAsync(municipio, ct);
        var totalBrasil = await fonteEmprego.ObterSerieTotalAsync(Localidade.Brasil, ct);
        var ipca = await fonteInflacao.ObterIpcaAnualAsync(ct);
        var formacao = fonteEducacao is null ? null : await fonteEducacao.ObterFormacaoAsync(cboFamilia, municipio, ct);

        var dados = new DadosCarreira(
            ocupacao, municipio, query.Anos,
            local.Dados, estado.Dados, brasil.Dados, totalLocal.Dados, totalBrasil.Dados, ipca.Dados,
            local.Fonte, ipca.TemDados ? ipca.Fonte : null, formacao);

        var avaliacao = avaliador.Avaliar(dados);
        if (!avaliacao.DadosSuficientes)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, municipio, avaliacao.MotivoSemDados!));

        var vinculos = local.Dados!.Vinculos.Recorte(query.Anos);
        var salario = local.Dados.SalarioMedio.Recorte(query.Anos);
        var series = new List<SerieDto> { vinculos.ParaDto() };
        series.Add(ipca.TemDados
            ? CalculadoraIndicadores.CorrigirPelaInflacao(salario, ipca.Dados!).ParaDto()
            : salario.ParaDto());

        var fontes = new List<FonteDto> { local.ParaFonte(vinculos.Periodo) };
        if (ipca.TemDados) fontes.Add(ipca.ParaFonte(salario.Periodo));
        if (formacao is { TemDados: true }) fontes.Add(formacao.ParaFonte(formacao.Dados!.Ano.ToString()));

        return ResultadoServico<AnaliseCarreiraResponse>.Ok(new AnaliseCarreiraResponse(
            ocupacao.ParaDto(),
            municipio.ParaDto(),
            DadosSuficientes: true,
            avaliacao.Veredito!.ParaDto(),
            avaliacao.Indicadores.Select(i => i.ParaDto()).ToList(),
            series,
            fontes,
            avaliacao.Avisos,
            Sugestao: null));
    }

    private static AnaliseCarreiraResponse SemDados(Ocupacao ocupacao, Municipio municipio, string motivo) => new(
        ocupacao.ParaDto(), municipio.ParaDto(), DadosSuficientes: false, Veredito: null,
        [], [], [], [AvisoRais], SugestaoOcupacaoSemDados(ocupacao, municipio, motivo));
}
