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
    Task<ResultadoServico<AnaliseCarreiraResponse>> ObterAsync(string cboFamilia, AnaliseQuery query, CancellationToken ct = default);
}

/// <summary>
/// "Vale a pena trabalhar com [ocupação] em [cidade, estado, região ou Brasil]?": busca os dados
/// nas fontes, entrega ao <see cref="AvaliadorCarreira"/> e monta a resposta da API.
/// </summary>
public sealed class AnaliseCarreiraService(
    IRepositorioReferencia repositorio,
    IFonteEmprego fonteEmprego,
    IFonteInflacao fonteInflacao,
    IAvaliador<DadosCarreira> avaliador,
    IFonteEducacao? fonteEducacao = null) : IAnaliseCarreiraService
{
    public async Task<ResultadoServico<AnaliseCarreiraResponse>> ObterAsync(
        string cboFamilia, AnaliseQuery query, CancellationToken ct = default)
    {
        var ocupacao = await repositorio.ObterOcupacaoAsync(cboFamilia, ct);
        if (ocupacao is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado($"Não existe família CBO {cboFamilia}.");

        var (area, erro) = await ResolverAreaAsync(query, ct);
        if (area is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado(erro!);

        // A série do lugar é obrigatória; as demais enriquecem a análise e podem faltar.
        // Em sequência porque os decorators de cache compartilham o mesmo DbContext.
        var local = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, area, ct);
        if (local.Status == StatusDado.Erro)
            return ResultadoServico<AnaliseCarreiraResponse>.Indisponivel(local.Motivo!);
        if (!local.TemDados)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, area, local.Motivo!));

        var ehBrasil = area.Nivel == NivelLocalidade.Brasil;
        var acima = Geografia.AreaAcima(area);

        // Quando a área de cima é o próprio Brasil, ou a pergunta é sobre o Brasil, reaproveita a consulta.
        var brasil = ehBrasil ? local : await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, Localidade.Brasil, ct);
        var superior = acima is null ? null
            : acima.Nivel == NivelLocalidade.Brasil ? brasil
            : await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, acima, ct);
        var totalLocal = await fonteEmprego.ObterSerieTotalAsync(area, ct);
        var totalBrasil = ehBrasil ? totalLocal : await fonteEmprego.ObterSerieTotalAsync(Localidade.Brasil, ct);
        var ipca = await fonteInflacao.ObterIpcaAnualAsync(ct);
        var formacao = fonteEducacao is null ? null : await fonteEducacao.ObterFormacaoAsync(cboFamilia, area, ct);

        var dados = new DadosCarreira(
            ocupacao, area, query.Anos,
            local.Dados, superior?.Dados, brasil.Dados, totalLocal.Dados, totalBrasil.Dados, ipca.Dados,
            local.Fonte, ipca.TemDados ? ipca.Fonte : null, formacao);

        var avaliacao = avaliador.Avaliar(dados);
        if (!avaliacao.DadosSuficientes)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, area, avaliacao.MotivoSemDados!));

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
            area.ParaDto(),
            DadosSuficientes: true,
            avaliacao.Veredito!.ParaDto(),
            avaliacao.Indicadores.Select(i => i.ParaDto()).ToList(),
            series,
            fontes,
            avaliacao.Avisos,
            Sugestao: null));
    }

    /// <summary>Município pelo código IBGE, estado pela sigla/nome, região pelo nome; sem nada, o Brasil.</summary>
    private async Task<(Localidade? Area, string? Erro)> ResolverAreaAsync(AnaliseQuery query, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(query.Municipio))
        {
            var municipio = await repositorio.ObterMunicipioAsync(query.Municipio, ct);
            return municipio is null ? (null, $"Não existe município com código IBGE {query.Municipio}.") : (municipio, null);
        }

        if (!string.IsNullOrWhiteSpace(query.Uf))
        {
            var estado = Geografia.Estado(query.Uf);
            return estado is null ? (null, $"Não existe o estado \"{query.Uf}\".") : (estado.Localidade, null);
        }

        if (!string.IsNullOrWhiteSpace(query.Regiao))
        {
            var regiao = Geografia.Regiao(query.Regiao);
            return regiao is null
                ? (null, $"Não existe a região \"{query.Regiao}\". Use norte, nordeste, sudeste, sul ou centro-oeste.")
                : (regiao.Localidade, null);
        }

        return (Localidade.Brasil, null);
    }

    private static AnaliseCarreiraResponse SemDados(Ocupacao ocupacao, Localidade area, string motivo) => new(
        ocupacao.ParaDto(), area.ParaDto(), DadosSuficientes: false, Veredito: null,
        [], [], [], [AvisoRais], SugestaoOcupacaoSemDados(ocupacao, area, motivo));
}
