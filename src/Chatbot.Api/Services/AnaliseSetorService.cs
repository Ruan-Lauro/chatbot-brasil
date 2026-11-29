using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Api.Services.Analise;
using static Chatbot.Api.Services.Mapeamento;

namespace Chatbot.Api.Services;

/// <summary>Caso de uso da análise de setor (usado pelo controller, pela análise de CNPJ e pelo chat).</summary>
public interface IAnaliseSetorService
{
    Task<ResultadoServico<AnaliseSetorResponse>> ObterAsync(string cnaeClasse, AnaliseQuery query, CancellationToken ct = default);
}

/// <summary>
/// "Vale a pena abrir [negócio] em [cidade, estado, região ou Brasil]?": busca emprego do setor,
/// população e PIB, entrega ao <see cref="AvaliadorSetor"/> e monta a resposta da API.
/// </summary>
public sealed class AnaliseSetorService(
    IRepositorioReferencia repositorio,
    IFonteEmprego fonteEmprego,
    IFonteDemografia fonteDemografia,
    IFonteRenda fonteRenda,
    IAvaliador<DadosSetor> avaliador,
    IFonteMomento? fonteMomento = null,
    IFonteEstabelecimentos? fonteEstabelecimentos = null) : IAnaliseSetorService
{
    public async Task<ResultadoServico<AnaliseSetorResponse>> ObterAsync(
        string cnaeClasse, AnaliseQuery query, CancellationToken ct = default)
    {
        var setor = await repositorio.ObterSetorAsync(cnaeClasse, ct);
        if (setor is null)
            return ResultadoServico<AnaliseSetorResponse>.NaoEncontrado($"Não existe a classe CNAE {cnaeClasse}.");

        var (area, erro) = await ResolucaoArea.ResolverAsync(repositorio, query, ct);
        if (area is null)
            return ResultadoServico<AnaliseSetorResponse>.NaoEncontrado(erro!);

        // Em sequência porque os decorators de cache compartilham o mesmo DbContext.
        var local = await fonteEmprego.ObterSerieSetorAsync(cnaeClasse, area, ct);
        if (local.Status == StatusDado.Erro)
            return ResultadoServico<AnaliseSetorResponse>.Indisponivel(local.Motivo!);
        if (!local.TemDados)
            return ResultadoServico<AnaliseSetorResponse>.Ok(SemDados(setor, area, local.Motivo!));

        var ehBrasil = area.Nivel == NivelLocalidade.Brasil;
        var acima = Geografia.AreaAcima(area);
        var brasil = ehBrasil ? local : await fonteEmprego.ObterSerieSetorAsync(cnaeClasse, Localidade.Brasil, ct);
        var superior = acima is null ? null
            : acima.Nivel == NivelLocalidade.Brasil ? brasil
            : await fonteEmprego.ObterSerieSetorAsync(cnaeClasse, acima, ct);
        var totalLocal = await fonteEmprego.ObterSerieTotalAsync(area, ct);
        var totalBrasil = ehBrasil ? totalLocal : await fonteEmprego.ObterSerieTotalAsync(Localidade.Brasil, ct);

        // População e renda só fazem sentido para quem vende a quem mora no lugar (comércio, serviços…).
        ResultadoFonte<SerieTemporal>? popLocal = null, popBrasil = null, pibLocal = null, pibBrasil = null;
        if (setor.AtendeMoradores && !ehBrasil)
        {
            popLocal = await fonteDemografia.ObterPopulacaoAsync(area, ct);
            popBrasil = await fonteDemografia.ObterPopulacaoAsync(Localidade.Brasil, ct);
            pibLocal = await fonteRenda.ObterPibAsync(area, ct);
            pibBrasil = await fonteRenda.ObterPibAsync(Localidade.Brasil, ct);
        }

        var momentoLocal = fonteMomento is null ? null : await fonteMomento.ObterSetorAsync(setor.CnaeClasse, area, ct);
        var acimaMomento = Geografia.AreaAcima(area);
        var momentoAcima = fonteMomento is null || acimaMomento is null ? null
            : await fonteMomento.ObterSetorAsync(setor.CnaeClasse, acimaMomento, ct);

        var estabLocal = fonteEstabelecimentos is null ? null : await fonteEstabelecimentos.ObterEstabelecimentosAsync(setor.CnaeClasse, area, ct);
        var estabBrasil = fonteEstabelecimentos is null || ehBrasil ? estabLocal
            : await fonteEstabelecimentos.ObterEstabelecimentosAsync(setor.CnaeClasse, Localidade.Brasil, ct);

        var ultimoAno = local.Dados!.Vinculos.Ultimo?.Ano ?? 0; // série vazia: o avaliador responde "sem dados"
        var anos = ultimoAno > 0 ? query.AnosAte(ultimoAno) : query.Anos;

        var dados = new DadosSetor(
            setor, area, anos,
            local.Dados, superior?.Dados, brasil.Dados, totalLocal.Dados, totalBrasil.Dados,
            Dados(popLocal), Dados(popBrasil), Dados(pibLocal), Dados(pibBrasil),
            local.Fonte, popLocal?.Fonte, pibLocal?.Fonte)
        {
            MomentoLocal = momentoLocal, MomentoAcima = momentoAcima,
            EstabelecimentosLocal = estabLocal is { TemDados: true } ? estabLocal.Dados : null,
            EstabelecimentosBrasil = estabBrasil is { TemDados: true } ? estabBrasil.Dados : null,
            FonteEstabelecimentos = estabLocal?.Fonte,
        };

        var avaliacao = avaliador.Avaliar(dados);
        if (!avaliacao.DadosSuficientes)
            return ResultadoServico<AnaliseSetorResponse>.Ok(SemDados(setor, area, avaliacao.MotivoSemDados!));

        var vinculos = local.Dados!.Vinculos.Recorte(anos);
        var fontes = new List<FonteDto> { local.ParaFonte(vinculos.Periodo) };
        if (popLocal is { TemDados: true }) fontes.Add(popLocal.ParaFonte(popLocal.Dados!.Periodo));
        if (pibLocal is { TemDados: true }) fontes.Add(pibLocal.ParaFonte(pibLocal.Dados!.Ultimo!.Ano.ToString()));
        if (AnaliseCarreiraService.FonteDoMomento(avaliacao, momentoLocal, momentoAcima) is { } caged) fontes.Add(caged);
        if (estabLocal is { TemDados: true } && estabLocal.Dados!.Unidades is { Primeiro: { } pe, Ultimo: { } ue })
            fontes.Add(estabLocal.ParaFonte(pe.Ano == ue.Ano ? $"{ue.Ano}" : $"{pe.Ano}–{ue.Ano}"));

        return ResultadoServico<AnaliseSetorResponse>.Ok(new AnaliseSetorResponse(
            setor.ParaDto(),
            area.ParaDto(),
            DadosSuficientes: true,
            avaliacao.Veredito!.ParaDto(),
            avaliacao.Indicadores.Select(i => i.ParaDto()).ToList(),
            [vinculos.ParaDto(), local.Dados.SalarioMedio.Recorte(anos).ParaDto()],
            fontes,
            [.. avaliacao.Avisos, AvisoSalarioNominal, .. (query.AvisoPeriodo(ultimoAno) is { } p ? [p] : Array.Empty<string>())],
            Sugestao: null));
    }

    private static SerieTemporal? Dados(ResultadoFonte<SerieTemporal>? r) => r is { TemDados: true } ? r.Dados : null;

    private static AnaliseSetorResponse SemDados(Setor setor, Localidade area, string motivo) => new(
        setor.ParaDto(), area.ParaDto(), DadosSuficientes: false, Veredito: null,
        [], [], [], [AvisoRais, AvaliadorSetor.AvisoInvestimento], SugestaoSetorSemDados(setor, area, motivo));
}
