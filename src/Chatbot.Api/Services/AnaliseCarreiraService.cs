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
    IFonteEducacao? fonteEducacao = null,
    IFonteMomento? fonteMomento = null) : IAnaliseCarreiraService
{
    public async Task<ResultadoServico<AnaliseCarreiraResponse>> ObterAsync(
        string cboFamilia, AnaliseQuery query, CancellationToken ct = default)
    {
        var ocupacao = await repositorio.ObterOcupacaoAsync(cboFamilia, ct);
        if (ocupacao is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado($"Não existe família CBO {cboFamilia}.");

        var (area, erro) = await ResolucaoArea.ResolverAsync(repositorio, query, ct);
        if (area is null)
            return ResultadoServico<AnaliseCarreiraResponse>.NaoEncontrado(erro!);

        // A série do lugar é obrigatória; as demais enriquecem a análise e podem faltar.
        // Em sequência porque os decorators de cache compartilham o mesmo DbContext.
        var local = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, area, ct);
        if (local.Status == StatusDado.Erro)
            return ResultadoServico<AnaliseCarreiraResponse>.Indisponivel(local.Motivo!);
        if (!local.TemDados)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, area, local.Motivo!));

        // "De 2020 a 2026": o recorte parte do ano pedido até o último dado disponível.
        var ultimoAno = local.Dados!.Vinculos.Ultimo?.Ano ?? 0; // série vazia: o avaliador responde "sem dados"
        var anos = ultimoAno > 0 ? query.AnosAte(ultimoAno) : query.Anos;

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
        var momentoLocal = fonteMomento is null ? null : await fonteMomento.ObterOcupacaoAsync(cboFamilia, area, ct);
        var momentoAcima = fonteMomento is null || acima is null ? null : await fonteMomento.ObterOcupacaoAsync(cboFamilia, acima, ct);

        var dados = new DadosCarreira(
            ocupacao, area, anos,
            local.Dados, superior?.Dados, brasil.Dados, totalLocal.Dados, totalBrasil.Dados, ipca.Dados,
            local.Fonte, ipca.TemDados ? ipca.Fonte : null, formacao)
        {
            MomentoLocal = momentoLocal, MomentoAcima = momentoAcima,
        };

        var avaliacao = avaliador.Avaliar(dados);
        if (!avaliacao.DadosSuficientes)
            return ResultadoServico<AnaliseCarreiraResponse>.Ok(SemDados(ocupacao, area, avaliacao.MotivoSemDados!));

        var vinculos = local.Dados!.Vinculos.Recorte(anos);
        var salario = local.Dados.SalarioMedio.Recorte(anos);
        var series = new List<SerieDto> { vinculos.ParaDto() };
        series.Add(ipca.TemDados
            ? CalculadoraIndicadores.CorrigirPelaInflacao(salario, ipca.Dados!).ParaDto()
            : salario.ParaDto());

        var fontes = new List<FonteDto> { local.ParaFonte(vinculos.Periodo) };
        if (ipca.TemDados) fontes.Add(ipca.ParaFonte(salario.Periodo));
        if (formacao is { TemDados: true }) fontes.Add(formacao.ParaFonte(formacao.Dados!.Ano.ToString()));
        if (FonteDoMomento(avaliacao, momentoLocal, momentoAcima) is { } caged) fontes.Add(caged);

        return ResultadoServico<AnaliseCarreiraResponse>.Ok(new AnaliseCarreiraResponse(
            ocupacao.ParaDto(),
            area.ParaDto(),
            DadosSuficientes: true,
            avaliacao.Veredito!.ParaDto(),
            avaliacao.Indicadores.Select(i => i.ParaDto()).ToList(),
            series,
            fontes,
            [.. avaliacao.Avisos, .. AvisoPeriodo(query, ultimoAno)],
            Sugestao: null));
    }

    /// <summary>A fonte do CAGED, quando o saldo dos últimos 12 meses entrou na análise.</summary>
    internal static FonteDto? FonteDoMomento(Avaliacao avaliacao, params ResultadoFonte<MomentoEmprego>?[] momentos) =>
        avaliacao.Indicadores.Any(i => i.Codigo == "saldo_12_meses")
        && momentos.FirstOrDefault(m => m is { TemDados: true }) is { } m
            ? m.ParaFonte(m.Dados!.Periodo)
            : null;

    private static IEnumerable<string> AvisoPeriodo(AnaliseQuery query, int ultimoAno) =>
        query.AvisoPeriodo(ultimoAno) is { } aviso ? [aviso] : [];

    private static AnaliseCarreiraResponse SemDados(Ocupacao ocupacao, Localidade area, string motivo) => new(
        ocupacao.ParaDto(), area.ParaDto(), DadosSuficientes: false, Veredito: null,
        [], [], [], [AvisoRais], SugestaoOcupacaoSemDados(ocupacao, area, motivo));
}
