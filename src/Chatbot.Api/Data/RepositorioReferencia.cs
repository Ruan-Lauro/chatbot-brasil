using Chatbot.Api.Data.Entities;
using Chatbot.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

/// <summary>Família CBO encontrada na busca, com o título de ocupação que casou com o termo.</summary>
public sealed record OcupacaoEncontrada(Ocupacao Familia, string TituloEncontrado);

/// <summary>Tabelas de referência (municípios e ocupações) usadas para transformar nome em código.</summary>
public interface IRepositorioReferencia
{
    Task<IReadOnlyList<Municipio>> BuscarMunicipiosAsync(string termo, int limite, CancellationToken ct = default);
    Task<Municipio?> ObterMunicipioAsync(string codigoIbge, CancellationToken ct = default);
    Task<IReadOnlyList<OcupacaoEncontrada>> BuscarOcupacoesAsync(string termo, int limite, CancellationToken ct = default);
    Task<Ocupacao?> ObterOcupacaoAsync(string cboFamilia, CancellationToken ct = default);
    Task SalvarMunicipiosAsync(IEnumerable<Municipio> municipios, CancellationToken ct = default);
    Task SalvarOcupacoesAsync(IEnumerable<OcupacaoCatalogo> ocupacoes, CancellationToken ct = default);
    Task<(int Municipios, int Ocupacoes)> ContarAsync(CancellationToken ct = default);
}

public sealed class RepositorioReferencia(AppDbContext db) : IRepositorioReferencia
{
    private const int MaximoLinhasOcupacao = 200;

    public async Task<IReadOnlyList<Municipio>> BuscarMunicipiosAsync(string termo, int limite, CancellationToken ct = default)
    {
        var termos = TextoBusca.Termos(termo);
        if (termos.Count == 0) return [];

        var normalizado = TextoBusca.Normalizar(termo);
        var consulta = db.Municipios.AsNoTracking();
        foreach (var t in termos)
            consulta = consulta.Where(m => m.NomeNormalizado.Contains(t));

        var linhas = await consulta
            .OrderBy(m => m.NomeNormalizado == normalizado ? 0 : m.NomeNormalizado.StartsWith(normalizado) ? 1 : 2)
            .ThenBy(m => m.Nome.Length)
            .ThenBy(m => m.Nome)
            .Take(limite)
            .ToListAsync(ct);

        return linhas.Select(ParaModelo).ToList();
    }

    public async Task<Municipio?> ObterMunicipioAsync(string codigoIbge, CancellationToken ct = default)
    {
        var linha = await db.Municipios.AsNoTracking().FirstOrDefaultAsync(m => m.CodigoIbge == codigoIbge, ct);
        return linha is null ? null : ParaModelo(linha);
    }

    public async Task<IReadOnlyList<OcupacaoEncontrada>> BuscarOcupacoesAsync(string termo, int limite, CancellationToken ct = default)
    {
        var termos = TextoBusca.Termos(termo);
        if (termos.Count == 0) return [];

        var normalizado = TextoBusca.Normalizar(termo);
        var consulta = db.Ocupacoes.AsNoTracking();
        foreach (var t in termos)
            consulta = consulta.Where(o => o.NomeOcupacaoNormalizado.Contains(t) || o.NomeFamiliaNormalizado.Contains(t));

        var linhas = await consulta.Take(MaximoLinhasOcupacao).ToListAsync(ct);

        // Várias ocupações pertencem à mesma família: fica a que casou melhor com o termo.
        return linhas
            .Select(o => (Linha: o, Nota: Pontuar(o, normalizado)))
            .GroupBy(x => x.Linha.CboFamilia)
            .Select(g => g.OrderBy(x => x.Nota).ThenBy(x => x.Linha.NomeOcupacao.Length).First())
            .OrderBy(x => x.Nota)
            .ThenBy(x => x.Linha.NomeOcupacao.Length)
            .Take(limite)
            .Select(x => new OcupacaoEncontrada(
                new Ocupacao(x.Linha.CboFamilia, x.Linha.NomeFamilia), x.Linha.NomeOcupacao))
            .ToList();
    }

    public async Task<Ocupacao?> ObterOcupacaoAsync(string cboFamilia, CancellationToken ct = default)
    {
        var linha = await db.Ocupacoes.AsNoTracking().FirstOrDefaultAsync(o => o.CboFamilia == cboFamilia, ct);
        return linha is null ? null : new Ocupacao(linha.CboFamilia, linha.NomeFamilia);
    }

    public async Task SalvarMunicipiosAsync(IEnumerable<Municipio> municipios, CancellationToken ct = default)
    {
        db.Municipios.AddRange(municipios.Select(m => new MunicipioRef
        {
            CodigoIbge = m.CodigoIbge,
            Nome = m.Nome,
            Uf = m.Uf,
            NomeNormalizado = TextoBusca.Normalizar(m.Nome),
        }));
        await db.SaveChangesAsync(ct);
    }

    public async Task SalvarOcupacoesAsync(IEnumerable<OcupacaoCatalogo> ocupacoes, CancellationToken ct = default)
    {
        db.Ocupacoes.AddRange(ocupacoes.DistinctBy(o => o.CodigoOcupacao).Select(o => new OcupacaoRef
        {
            CodigoOcupacao = o.CodigoOcupacao,
            NomeOcupacao = o.NomeOcupacao,
            NomeOcupacaoNormalizado = TextoBusca.Normalizar(o.NomeOcupacao),
            CboFamilia = o.CboFamilia,
            NomeFamilia = o.NomeFamilia,
            NomeFamiliaNormalizado = TextoBusca.Normalizar(o.NomeFamilia),
        }));
        await db.SaveChangesAsync(ct);
    }

    public async Task<(int Municipios, int Ocupacoes)> ContarAsync(CancellationToken ct = default) =>
        (await db.Municipios.CountAsync(ct), await db.Ocupacoes.CountAsync(ct));

    private static Municipio ParaModelo(MunicipioRef m) => new(m.CodigoIbge, m.Nome, m.Uf);

    /// <summary>Menor é melhor: 0 = título idêntico, 1 = começa com o termo, 2 = contém, 3 = só a família casou.</summary>
    private static int Pontuar(OcupacaoRef o, string termoNormalizado) =>
        o.NomeOcupacaoNormalizado == termoNormalizado ? 0
        : o.NomeOcupacaoNormalizado.StartsWith(termoNormalizado) ? 1
        : TextoBusca.Termos(termoNormalizado).All(o.NomeOcupacaoNormalizado.Contains) ? 2
        : 3;
}
