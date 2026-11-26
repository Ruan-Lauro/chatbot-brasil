using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;

namespace Chatbot.Api.Services;

/// <summary>Transforma o nome digitado pelo usuário em código (município IBGE ou família CBO).</summary>
public sealed class BuscaService(IRepositorioReferencia repositorio)
{
    public async Task<IReadOnlyList<MunicipioDto>> BuscarMunicipiosAsync(BuscaQuery query, CancellationToken ct = default) =>
        (await repositorio.BuscarMunicipiosAsync(query.Busca, query.Limite, ct))
            .Select(m => m.ParaDto())
            .ToList();

    public async Task<IReadOnlyList<OcupacaoBuscaDto>> BuscarOcupacoesAsync(BuscaQuery query, CancellationToken ct = default) =>
        (await repositorio.BuscarOcupacoesAsync(query.Busca, query.Limite, ct))
            .Select(o => new OcupacaoBuscaDto(o.Familia.CboFamilia, o.Familia.Nome, o.TituloEncontrado))
            .ToList();
}
