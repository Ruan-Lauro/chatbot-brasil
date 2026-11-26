using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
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
        string cboFamilia, Municipio municipio, CancellationToken ct = default)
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

        var publicosEstado = (await db.CursosPublicos.AsNoTracking()
                .Where(c => c.Ano == ano && c.Uf == municipio.Uf)
                .ToListAsync(ct))
            .Where(c => CursosDaOcupacao.Pertence(cboFamilia, c.Cine))
            .ToList();

        var naCidade = publicosEstado
            .Where(c => c.CodigoMunicipio == municipio.CodigoIbge)
            .OrderByDescending(c => c.Presencial)
            .ThenByDescending(c => c.Concluintes)
            .DistinctBy(c => (c.Instituicao, c.Presencial))
            .Take(MaximoCursosListados)
            .Select(c => new OfertaPublica(c.Instituicao, c.NomeCurso, municipio.Nome, c.Presencial))
            .ToList();

        var cidadesNoEstado = publicosEstado.Where(c => c.Presencial).Select(c => c.CodigoMunicipio).Distinct().Count();

        return ResultadoFonte<DadosFormacao>.Sucesso(new DadosFormacao(
            ano,
            cursos,
            formados.Where(f => f.Uf == municipio.Uf).Sum(f => f.Concluintes),
            formados.Sum(f => f.Concluintes),
            naCidade,
            cidadesNoEstado), fonte, agora);
    }
}
