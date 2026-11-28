using System.IO.Compression;
using System.Text;
using Chatbot.Api.Data;
using Chatbot.Api.Data.Entities;
using Chatbot.Api.Integrations.Inep;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Services;

public sealed record ResumoImportacao(int Ano, int LinhasFormados, int CursosPublicos);

/// <summary>
/// Importa o zip anual dos microdados do Censo da Educação Superior (INEP) para o banco.
/// Lê os CSVs direto de dentro do zip (sem extrair) e guarda só os totais que o chat usa.
/// Importar o mesmo ano de novo substitui os dados daquele ano.
/// </summary>
public sealed class ImportacaoCensoSuperiorService(AppDbContext db, ILogger<ImportacaoCensoSuperiorService>? logger = null)
{
    public async Task<ResumoImportacao> ImportarAsync(Stream arquivoZip, CancellationToken ct = default)
    {
        using var zip = new ZipArchive(arquivoZip, ZipArchiveMode.Read);
        var arquivoCursos = Encontrar(zip, "MICRODADOS_CADASTRO_CURSOS_");
        // Até 2021 o arquivo de instituições se chamava MICRODADOS_CADASTRO_IES.
        var arquivoIes = Encontrar(zip, "MICRODADOS_ED_SUP_IES_", "MICRODADOS_CADASTRO_IES_");

        Dictionary<string, string> instituicoes;
        using (var leitor = new StreamReader(arquivoIes.Open(), Encoding.Latin1))
            instituicoes = LeitorCensoSuperior.LerInstituicoes(leitor);

        CensoSuperiorLido censo;
        using (var leitor = new StreamReader(arquivoCursos.Open(), Encoding.Latin1))
            censo = LeitorCensoSuperior.LerCursos(leitor, instituicoes);
        logger?.LogInformation("Censo {Ano} lido: {Formados} totais por estado e curso, {Publicos} cursos públicos.",
            censo.Ano, censo.Formados.Count, censo.Publicos.Count);

        // Substitui o ano inteiro (o ExecuteDelete não existe no provedor em memória dos testes).
        db.FormadosCursos.RemoveRange(await db.FormadosCursos.Where(f => f.Ano == censo.Ano).ToListAsync(ct));
        db.CursosPublicos.RemoveRange(await db.CursosPublicos.Where(c => c.Ano == censo.Ano).ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        db.FormadosCursos.AddRange(censo.Formados.Select(f => new FormadosCursoUf
        {
            Ano = f.Ano, Uf = f.Uf, Cine = f.Cine, NomeCurso = f.NomeCurso,
            Concluintes = f.Concluintes, Ingressantes = f.Ingressantes, Matriculas = f.Matriculas,
        }));
        db.CursosPublicos.AddRange(censo.Publicos.Select(c => new CursoPublicoRef
        {
            Ano = c.Ano, CodigoMunicipio = c.CodigoMunicipio, Uf = c.Uf, Cine = c.Cine, Instituicao = c.Instituicao,
            NomeCurso = c.NomeCurso, Presencial = c.Presencial, Concluintes = c.Concluintes, Vagas = c.Vagas,
        }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        return new ResumoImportacao(censo.Ano, censo.Formados.Count, censo.Publicos.Count);
    }

    private static ZipArchiveEntry Encontrar(ZipArchive zip, params string[] prefixos) =>
        zip.Entries.FirstOrDefault(e => prefixos.Any(p => e.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                                        && e.Name.EndsWith(".CSV", StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidDataException(
            $"O zip não tem o arquivo {prefixos[0]}<ano>.CSV. Use o zip dos microdados do Censo da Educação Superior do INEP.");
}
