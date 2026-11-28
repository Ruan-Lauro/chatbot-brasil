using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

/// <summary>
/// Formação superior a partir do Censo da Educação Superior já importado para o PostgreSQL
/// (comando <c>importar-inep</c>). Não chama a internet: os microdados são um arquivo anual.
/// </summary>
public sealed class FonteEducacaoBanco(AppDbContext db, TimeProvider relogio) : IFonteEducacao
{
    public const int MaximoCursosListados = 5;

    public static string NomeFonte(int ano) => $"Censo da Educação Superior {ano} (INEP)";

    public async Task<ResultadoFonte<DadosFormacao>?> ObterFormacaoAsync(
        string cboFamilia, Localidade area, CancellationToken ct = default)
    {
        if (!CursosDaOcupacao.TemCursoSuperior(cboFamilia)) return null;

        var agora = relogio.GetUtcNow();
        var anos = await db.FormadosCursos.Select(f => f.Ano).Distinct().ToListAsync(ct);
        if (anos.Count == 0)
        {
            return ResultadoFonte<DadosFormacao>.SemDado(
                "O Censo da Educação Superior ainda não foi importado " +
                "(dotnet run --project src/Chatbot.Api -- importar-inep <arquivo.zip>).",
                "Censo da Educação Superior (INEP)", agora);
        }

        var ano = anos.Max();
        var fonte = NomeFonte(ano);
        var ufs = EstadosDaArea(area); // null = Brasil inteiro

        // A tabela tem poucos milhares de linhas por ano: o filtro pelo de-para é feito em memória.
        var formados = (await db.FormadosCursos.AsNoTracking().Where(f => f.Ano == ano).ToListAsync(ct))
            .Where(f => CursosDaOcupacao.Pertence(cboFamilia, f.Cine))
            .ToList();
        if (formados.Sum(f => f.Concluintes) == 0)
        {
            return ResultadoFonte<DadosFormacao>.SemDado(
                $"O Censo da Educação Superior {ano} não registra formados nos cursos ligados a essa ocupação.", fonte, agora);
        }

        var cursos = formados
            .GroupBy(f => f.NomeCurso)
            .OrderByDescending(g => g.Sum(f => f.Concluintes))
            .Select(g => g.Key)
            .ToList();

        var consulta = db.CursosPublicos.AsNoTracking().Where(c => c.Ano == ano);
        if (ufs is not null) consulta = consulta.Where(c => ufs.Contains(c.Uf));
        var publicos = (await consulta.ToListAsync(ct))
            .Where(c => CursosDaOcupacao.Pertence(cboFamilia, c.Cine))
            .ToList();

        IReadOnlyList<OfertaPublica> naCidade = [];
        if (area.Nivel == NivelLocalidade.Municipio)
        {
            var nomeCidade = NomeDaCidade(area);
            naCidade = publicos
                .Where(c => c.CodigoMunicipio == area.Codigo)
                .OrderByDescending(c => c.Presencial)
                .ThenByDescending(c => c.Concluintes)
                .DistinctBy(c => (c.Instituicao, c.Presencial))
                .Take(MaximoCursosListados)
                .Select(c => new OfertaPublica(c.Instituicao, c.NomeCurso, nomeCidade, c.Presencial))
                .ToList();
        }

        var presenciais = publicos.Where(c => c.Presencial).ToList();
        var codigosPrincipais = presenciais
            .GroupBy(c => c.CodigoMunicipio)
            .OrderByDescending(g => g.Sum(c => c.Concluintes))
            .Take(MaximoCursosListados)
            .Select(g => g.Key)
            .ToList();
        var nomes = await db.Municipios.AsNoTracking()
            .Where(m => codigosPrincipais.Contains(m.CodigoIbge))
            .ToDictionaryAsync(m => m.CodigoIbge, m => m.Nome, ct);
        var principais = codigosPrincipais.Where(nomes.ContainsKey).Select(c => nomes[c]).ToList();

        var historico = anos.Count < 2 ? null : await HistoricoAsync(cboFamilia, ufs, ct);

        return ResultadoFonte<DadosFormacao>.Sucesso(new DadosFormacao(
            ano,
            cursos,
            formados.Where(f => ufs is null || ufs.Contains(f.Uf)).Sum(f => f.Concluintes),
            formados.Sum(f => f.Concluintes),
            naCidade,
            presenciais.Select(c => c.CodigoMunicipio).Distinct().Count(),
            principais) { HistoricoArea = historico }, fonte, agora);
    }

    /// <summary>Formados por ano na área (estados da área, ou o Brasil), em todos os anos importados.</summary>
    private async Task<SerieTemporal?> HistoricoAsync(string cboFamilia, List<string>? ufs, CancellationToken ct)
    {
        var consulta = db.FormadosCursos.AsNoTracking();
        if (ufs is not null) consulta = consulta.Where(f => ufs.Contains(f.Uf));
        var linhas = await consulta.Select(f => new { f.Ano, f.Cine, f.Concluintes }).ToListAsync(ct);
        var pontos = linhas
            .Where(f => CursosDaOcupacao.Pertence(cboFamilia, f.Cine))
            .GroupBy(f => f.Ano)
            .Select(g => new PontoSerie(g.Key, g.Sum(f => f.Concluintes)))
            .ToList();
        return pontos.Count < 2 ? null : new SerieTemporal("Formados por ano", "pessoas", pontos);
    }

    /// <summary>
    /// Siglas dos estados onde contar os formados: o estado da cidade, o próprio estado,
    /// os estados da região, ou null para o Brasil inteiro.
    /// </summary>
    private static List<string>? EstadosDaArea(Localidade area) => area.Nivel switch
    {
        NivelLocalidade.Municipio => Geografia.EstadoDoMunicipio(area.Codigo) is { } e ? [e.Sigla] : [],
        NivelLocalidade.Estado => Geografia.Estado(area.Codigo) is { } e ? [e.Sigla] : [],
        NivelLocalidade.Regiao => Geografia.EstadosDaRegiao(area.Codigo).Select(e => e.Sigla).ToList(),
        _ => null,
    };

    /// <summary>"Picos (PI)" → "Picos".</summary>
    private static string NomeDaCidade(Localidade cidade)
    {
        var parenteses = cidade.Nome.LastIndexOf(" (", StringComparison.Ordinal);
        return parenteses > 0 ? cidade.Nome[..parenteses] : cidade.Nome;
    }
}
