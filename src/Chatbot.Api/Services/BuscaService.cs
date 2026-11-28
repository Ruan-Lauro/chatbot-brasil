using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.DTOs.Responses;

namespace Chatbot.Api.Services;

/// <summary>Transforma o nome digitado pelo usuário em código (município IBGE, família CBO ou classe CNAE).</summary>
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

    public async Task<IReadOnlyList<SetorBuscaDto>> BuscarSetoresAsync(BuscaQuery query, CancellationToken ct = default) =>
        (await repositorio.BuscarSetoresAsync(query.Busca, query.Limite, ct))
            .Select(s => new SetorBuscaDto(s.Setor.CnaeClasse, s.Setor.Nome, s.TituloEncontrado))
            .ToList();
}
