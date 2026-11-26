using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Responses;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models.Enums;
using static Chatbot.Api.Services.Mapeamento;

namespace Chatbot.Api.Services;

/// <summary>Retrato do município: população e mercado de trabalho formal.</summary>
public sealed class PerfilMunicipioService(
    IRepositorioReferencia repositorio, IFonteDemografia fonteDemografia, IFonteEmprego fonteEmprego)
{
    public async Task<ResultadoServico<PerfilMunicipioResponse>> ObterAsync(string codigoIbge, CancellationToken ct = default)
    {
        var municipio = await repositorio.ObterMunicipioAsync(codigoIbge, ct);
        if (municipio is null)
            return ResultadoServico<PerfilMunicipioResponse>.NaoEncontrado($"Não existe município com código IBGE {codigoIbge}.");

        var populacao = await fonteDemografia.ObterPopulacaoAsync(municipio, ct);
        var emprego = await fonteEmprego.ObterSerieTotalAsync(municipio, ct);

        if (populacao.Status == StatusDado.Erro && emprego.Status == StatusDado.Erro)
            return ResultadoServico<PerfilMunicipioResponse>.Indisponivel("As fontes de dados estão fora do ar no momento.");

        var indicadores = new List<IndicadorDto>();
        var series = new List<SerieDto>();
        var fontes = new List<FonteDto>();

        if (populacao.TemDados)
        {
            var serie = populacao.Dados!;
            indicadores.Add(Indicador("populacao", $"População estimada em {serie.Ultimo!.Ano}", serie.Ultimo.Valor, "pessoas", populacao.Fonte));
            indicadores.Add(Indicador("crescimento_anual_populacao", $"Crescimento médio da população por ano ({serie.Periodo})",
                Percentual(serie.CalcularCagr()), "%", populacao.Fonte));
            series.Add(serie.ParaDto());
            fontes.Add(populacao.ParaFonte(serie.Periodo));
        }

        if (emprego.TemDados)
        {
            var vinculos = emprego.Dados!.Vinculos.Recorte(10);
            var salarios = emprego.Dados.SalarioMedio.Recorte(10);
            indicadores.Add(Indicador("empregos_formais", $"Empregos formais em {vinculos.Ultimo!.Ano}", vinculos.Ultimo.Valor, "vínculos", emprego.Fonte));
            indicadores.Add(Indicador("crescimento_anual_emprego", $"Crescimento médio do emprego por ano ({vinculos.Periodo})",
                Percentual(vinculos.CalcularCagr()), "%", emprego.Fonte));
            indicadores.Add(Indicador("salario_medio", $"Salário médio mensal em {salarios.Ultimo!.Ano}", salarios.Ultimo.Valor, "R$", emprego.Fonte));
            series.Add(vinculos.ParaDto());
            series.Add(salarios.ParaDto());
            fontes.Add(emprego.ParaFonte(vinculos.Periodo));
        }

        return ResultadoServico<PerfilMunicipioResponse>.Ok(new PerfilMunicipioResponse(
            municipio.ParaDto(), indicadores, series, fontes, [AvisoRais, AvisoSalarioNominal]));
    }
}
