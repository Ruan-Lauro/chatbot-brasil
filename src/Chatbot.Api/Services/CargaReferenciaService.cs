using Chatbot.Api.Data;
using Chatbot.Api.Integrations;

namespace Chatbot.Api.Services;

/// <summary>
/// Preenche as tabelas de referência (municípios e ocupações) na primeira execução.
/// Cada tabela é carregada de forma independente: se uma fonte falhar, a outra continua.
/// </summary>
public sealed class CargaReferenciaService(
    IRepositorioReferencia repositorio,
    IFonteMunicipios fonteMunicipios,
    IFonteOcupacoes fonteOcupacoes,
    ILogger<CargaReferenciaService> logger,
    IFonteSetores? fonteSetores = null)
{
    public async Task GarantirCargaAsync(CancellationToken ct = default)
    {
        var (municipios, ocupacoes) = await repositorio.ContarAsync(ct);

        if (municipios == 0)
        {
            var resultado = await fonteMunicipios.ListarMunicipiosAsync(ct);
            if (resultado is { TemDados: true, Dados: not null })
            {
                await repositorio.SalvarMunicipiosAsync(resultado.Dados, ct);
                logger.LogInformation("Carregados {Total} municípios de {Fonte}", resultado.Dados.Count, resultado.Fonte);
            }
            else
            {
                logger.LogWarning("Não foi possível carregar municípios: {Motivo}", resultado.Motivo);
            }
        }

        if (ocupacoes == 0)
        {
            var resultado = await fonteOcupacoes.ListarOcupacoesAsync(ct);
            if (resultado is { TemDados: true, Dados: not null })
            {
                await repositorio.SalvarOcupacoesAsync(resultado.Dados, ct);
                logger.LogInformation("Carregadas {Total} ocupações de {Fonte}", resultado.Dados.Count, resultado.Fonte);
            }
            else
            {
                logger.LogWarning("Não foi possível carregar ocupações: {Motivo}", resultado.Motivo);
            }
        }

        if (fonteSetores is not null && await repositorio.ContarSetoresAsync(ct) == 0)
        {
            var resultado = await fonteSetores.ListarSetoresAsync(ct);
            if (resultado is { TemDados: true, Dados: not null })
            {
                await repositorio.SalvarSetoresAsync(resultado.Dados, ct);
                logger.LogInformation("Carregados {Total} setores (subclasses CNAE) de {Fonte}", resultado.Dados.Count, resultado.Fonte);
            }
            else
            {
                logger.LogWarning("Não foi possível carregar setores: {Motivo}", resultado.Motivo);
            }
        }
    }
}
