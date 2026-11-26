using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using static Chatbot.Api.Services.Mapeamento;

namespace Chatbot.Api.Services;

/// <summary>
/// Emprego formal de uma ocupação em um município: séries e indicadores básicos.
/// (O veredito "vale a pena?" entra na Fase 1, em cima destes mesmos dados.)
/// </summary>
public sealed class EmpregoOcupacaoService(
    IRepositorioReferencia repositorio, IFonteEmprego fonteEmprego, IFonteDemografia fonteDemografia)
{
    public async Task<ResultadoServico<EmpregoOcupacaoResponse>> ObterAsync(
        string cboFamilia, EmpregoQuery query, CancellationToken ct = default)
    {
        var ocupacao = await repositorio.ObterOcupacaoAsync(cboFamilia, ct);
        if (ocupacao is null)
            return ResultadoServico<EmpregoOcupacaoResponse>.NaoEncontrado($"Não existe família CBO {cboFamilia}.");

        var municipio = await repositorio.ObterMunicipioAsync(query.Municipio, ct);
        if (municipio is null)
            return ResultadoServico<EmpregoOcupacaoResponse>.NaoEncontrado($"Não existe município com código IBGE {query.Municipio}.");

        // Em sequência (e não em paralelo) porque os decorators de cache compartilham o mesmo DbContext.
        var daOcupacao = await fonteEmprego.ObterSerieOcupacaoAsync(cboFamilia, municipio, ct);
        if (daOcupacao.Status == StatusDado.Erro)
            return ResultadoServico<EmpregoOcupacaoResponse>.Indisponivel(daOcupacao.Motivo!);

        var daCidade = await fonteEmprego.ObterSerieTotalAsync(municipio, ct);
        var populacao = await fonteDemografia.ObterPopulacaoAsync(municipio, ct);

        if (!daOcupacao.TemDados)
            return ResultadoServico<EmpregoOcupacaoResponse>.Ok(SemDados(ocupacao, municipio, daOcupacao.Motivo!, populacao));

        var vinculos = daOcupacao.Dados!.Vinculos.Recorte(query.Anos);
        var salarios = daOcupacao.Dados.SalarioMedio.Recorte(query.Anos);
        var ultimoAno = vinculos.Ultimo!.Ano;

        var totalCidade = daCidade.Dados?.Vinculos.Pontos.FirstOrDefault(p => p.Ano == ultimoAno)?.Valor;
        var salarioCidade = daCidade.Dados?.SalarioMedio.Pontos.FirstOrDefault(p => p.Ano == ultimoAno)?.Valor;
        var rais = daOcupacao.Fonte;

        var indicadores = new List<IndicadorDto>
        {
            Indicador("empregos_formais", $"Empregos formais em {ultimoAno}", vinculos.Ultimo.Valor, "vínculos", rais),
            Indicador("crescimento_anual_emprego", $"Crescimento médio por ano ({vinculos.Periodo})",
                Percentual(vinculos.CalcularCagr()), "%", rais),
            Indicador("salario_medio", $"Salário médio mensal em {ultimoAno}", salarios.Ultimo?.Valor, "R$", rais),
            Indicador("salario_vs_media_cidade", "Salário comparado à média da cidade (média = 100)",
                Razao(salarios.Ultimo?.Valor, salarioCidade), "índice", rais),
            Indicador("participacao_emprego_cidade", "Parte dos empregos formais da cidade",
                Razao(vinculos.Ultimo.Valor, totalCidade), "%", rais),
        };

        var fontes = new List<FonteDto> { daOcupacao.ParaFonte(vinculos.Periodo) };
        if (daCidade.TemDados) fontes.Add(daCidade.ParaFonte(vinculos.Periodo));
        if (populacao.TemDados)
        {
            indicadores.Add(Indicador("populacao", $"População estimada em {populacao.Dados!.Ultimo!.Ano}",
                populacao.Dados.Ultimo.Valor, "pessoas", populacao.Fonte));
            fontes.Add(populacao.ParaFonte(populacao.Dados.Periodo));
        }

        return ResultadoServico<EmpregoOcupacaoResponse>.Ok(new EmpregoOcupacaoResponse(
            ocupacao.ParaDto(), municipio.ParaDto(), DadosSuficientes: true,
            indicadores, [vinculos.ParaDto(), salarios.ParaDto()],
            fontes.DistinctBy(f => (f.Nome, f.Periodo)).ToList(),
            [AvisoRais, AvisoSalarioNominal], Sugestao: null));
    }

    private static EmpregoOcupacaoResponse SemDados(
        Ocupacao ocupacao, Municipio municipio, string motivo, ResultadoFonte<SerieTemporal> populacao)
    {
        var disponiveis = new List<string>
        {
            $"Perfil de {municipio.NomeCompleto}: população e total de empregos formais",
            $"Emprego de {ocupacao.Nome.ToLowerInvariant()} em cidades maiores da região",
            "Emprego de ocupações parecidas nesta cidade",
        };

        var sugestao = new SugestaoDto(
            motivo, disponiveis, "Como está o emprego de [ocupação] em [cidade] nos últimos [5] anos?");

        var fontes = populacao.TemDados ? [populacao.ParaFonte(populacao.Dados!.Periodo)] : new List<FonteDto>();

        return new EmpregoOcupacaoResponse(
            ocupacao.ParaDto(), municipio.ParaDto(), DadosSuficientes: false,
            [], [], fontes, [AvisoRais], sugestao);
    }
}
