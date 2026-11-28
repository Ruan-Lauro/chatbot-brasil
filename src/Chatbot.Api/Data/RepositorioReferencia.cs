using Chatbot.Api.Data.Entities;
using Chatbot.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

/// <summary>Família CBO encontrada na busca, com o título de ocupação que casou com o termo.</summary>
public sealed record OcupacaoEncontrada(Ocupacao Familia, string TituloEncontrado);

/// <summary>Setor (classe CNAE) encontrado na busca, com o nome de subclasse que casou com o termo.</summary>
public sealed record SetorEncontrado(Setor Setor, string TituloEncontrado);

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
    Task<IReadOnlyList<SetorEncontrado>> BuscarSetoresAsync(string termo, int limite, CancellationToken ct = default);
    Task<Setor?> ObterSetorAsync(string cnaeClasse, CancellationToken ct = default);
    Task SalvarSetoresAsync(IEnumerable<SetorCatalogo> setores, CancellationToken ct = default);
    Task<int> ContarSetoresAsync(CancellationToken ct = default);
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
        var termos = SemPalavrasCurtas(TextoBusca.Termos(termo));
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

    /// <summary>
    /// "ti" ou "rh" casariam com pedaços de outras palavras ("logística"): só contam quando são o único termo.
    /// </summary>
    private static IReadOnlyList<string> SemPalavrasCurtas(IReadOnlyList<string> termos)
    {
        var longos = termos.Where(t => t.Length > 2).ToList();
        return longos.Count > 0 ? longos : termos;
    }

    private static readonly HashSet<string> PalavrasGenericasDeNegocio = ["empresa", "negocio", "firma", "ramo"];

    public async Task<IReadOnlyList<SetorEncontrado>> BuscarSetoresAsync(string termo, int limite, CancellationToken ct = default)
    {
        // "padarias" → "padaria": os nomes da CNAE estão no singular.
        var termos = TextoBusca.Termos(termo).Select(NomesDeNegocio.Singular).ToList();
        // "empresa de panificação": palavras genéricas não aparecem nos nomes da CNAE.
        var especificos = termos.Where(t => !PalavrasGenericasDeNegocio.Contains(t)).ToList();
        if (especificos.Count > 0) termos = especificos;
        if (termos.Count == 0) return [];

        var consulta = db.Setores.AsNoTracking();
        foreach (var t in termos)
            consulta = consulta.Where(s => s.NomeSubclasseNormalizado.Contains(t) || s.NomeClasseNormalizado.Contains(t));

        var linhas = await consulta.Take(MaximoLinhasOcupacao).ToListAsync(ct);
        var normalizado = string.Join(' ', termos);

        // Nome popular ("farmácia", "academia") que a CNAE escreve de outro jeito: vem primeiro.
        var popular = NomesDeNegocio.Classe(termo) is { } classe
            ? await db.Setores.AsNoTracking().FirstOrDefaultAsync(s => s.CnaeClasse == classe, ct)
            : null;
        if (popular is not null)
        {
            linhas.RemoveAll(s => s.CnaeClasse == popular.CnaeClasse);
            linhas.Insert(0, popular);
        }

        // Várias subclasses pertencem à mesma classe: fica a que casou melhor com o termo.
        return linhas
            .Select(s => (Linha: s, Nota: s.CnaeClasse == popular?.CnaeClasse ? -1
                : s.NomeSubclasseNormalizado.StartsWith(normalizado) ? 0
                : termos.All(s.NomeSubclasseNormalizado.Contains) ? 1 : 2))
            .GroupBy(x => x.Linha.CnaeClasse)
            .Select(g => g.OrderBy(x => x.Nota).ThenBy(x => x.Linha.NomeSubclasse.Length).First())
            .OrderBy(x => x.Nota)
            .ThenBy(x => x.Linha.NomeSubclasse.Length)
            .Take(limite)
            .Select(x => new SetorEncontrado(ParaModelo(x.Linha), x.Linha.NomeSubclasse))
            .ToList();
    }

    public async Task<Setor?> ObterSetorAsync(string cnaeClasse, CancellationToken ct = default)
    {
        var linha = await db.Setores.AsNoTracking().FirstOrDefaultAsync(s => s.CnaeClasse == cnaeClasse, ct);
        return linha is null ? null : ParaModelo(linha);
    }

    public async Task SalvarSetoresAsync(IEnumerable<SetorCatalogo> setores, CancellationToken ct = default)
    {
        db.Setores.AddRange(setores.DistinctBy(s => s.CodigoSubclasse).Select(s => new SetorRef
        {
            CodigoSubclasse = s.CodigoSubclasse,
            NomeSubclasse = s.NomeSubclasse,
            NomeSubclasseNormalizado = TextoBusca.Normalizar(s.NomeSubclasse),
            CnaeClasse = s.CnaeClasse,
            NomeClasse = s.NomeClasse,
            NomeClasseNormalizado = TextoBusca.Normalizar(s.NomeClasse),
            Secao = s.Secao,
        }));
        await db.SaveChangesAsync(ct);
    }

    public Task<int> ContarSetoresAsync(CancellationToken ct = default) => db.Setores.CountAsync(ct);

    private static Setor ParaModelo(SetorRef s) => new(s.CnaeClasse, s.NomeClasse, s.Secao);

    private static Municipio ParaModelo(MunicipioRef m) => new(m.CodigoIbge, m.Nome, m.Uf);

    /// <summary>Menor é melhor: 0 = título idêntico, 1 = começa com o termo, 2 = contém, 3 = só a família casou.</summary>
    private static int Pontuar(OcupacaoRef o, string termoNormalizado) =>
        o.NomeOcupacaoNormalizado == termoNormalizado ? 0
        : o.NomeOcupacaoNormalizado.StartsWith(termoNormalizado) ? 1
        : TextoBusca.Termos(termoNormalizado).All(o.NomeOcupacaoNormalizado.Contains) ? 2
        : 3;
}
