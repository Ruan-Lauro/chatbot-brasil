using Chatbot.Api.Data;
using Chatbot.Api.Data.Entities;
using Chatbot.Api.Integrations.Caged;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using SharpCompress.Archives;

namespace Chatbot.Api.Services;

public sealed record ResumoImportacaoCaged(string Arquivo, int LinhasOcupacao, int LinhasSetor);

/// <summary>
/// Importa um arquivo mensal do Novo CAGED (.7z do PDET) para o banco, lendo o texto direto de
/// dentro do 7z. Guarda só os totais por mês, cidade e família CBO / classe CNAE (~260 mil linhas
/// por mês em cada tabela). Importar o mesmo arquivo de novo substitui as linhas dele.
/// </summary>
public sealed class ImportacaoCagedService(AppDbContext db, ILogger<ImportacaoCagedService>? logger = null)
{
    public async Task<ResumoImportacaoCaged> ImportarAsync(Stream arquivo7z, string nomeArquivo, CancellationToken ct = default)
    {
        var tipo = LeitorCaged.TipoDoArquivo(nomeArquivo)
                   ?? throw new InvalidDataException(
                       $"\"{nomeArquivo}\" não é um arquivo do Novo CAGED (CAGEDMOV, CAGEDFOR ou CAGEDEXC + ano e mês).");
        var nome = Path.GetFileNameWithoutExtension(nomeArquivo).ToUpperInvariant();

        CagedLido lido;
        using (var arquivo = ArchiveFactory.OpenArchive(arquivo7z))
        {
            var entrada = arquivo.Entries.FirstOrDefault(e => !e.IsDirectory && (e.Key ?? "").EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                          ?? throw new InvalidDataException($"O arquivo {nomeArquivo} não tem o .txt dos microdados.");
            using var leitor = new StreamReader(entrada.OpenEntryStream());
            lido = LeitorCaged.Ler(leitor, tipo);
        }

        logger?.LogInformation("{Arquivo} lido: {Ocupacao} totais por família CBO, {Setor} por classe CNAE.",
            nome, lido.PorFamilia.Count, lido.PorClasse.Count);

        var ocupacoes = lido.PorFamilia.Select(t => new CagedOcupacaoMes
        {
            Arquivo = nome, Competencia = t.Competencia, Uf = t.Uf, Municipio = t.Municipio, Familia = t.Codigo,
            Admissoes = t.Admissoes, Desligamentos = t.Desligamentos,
        }).ToList();
        var setores = lido.PorClasse.Select(t => new CagedSetorMes
        {
            Arquivo = nome, Competencia = t.Competencia, Uf = t.Uf, Municipio = t.Municipio, Classe = t.Codigo,
            Admissoes = t.Admissoes, Desligamentos = t.Desligamentos,
        }).ToList();

        if (db.Database.IsNpgsql()) await GravarComCopyAsync(nome, ocupacoes, setores, ct);
        else await GravarComEfAsync(nome, ocupacoes, setores, ct);

        return new ResumoImportacaoCaged(nome, ocupacoes.Count, setores.Count);
    }

    /// <summary>Provedor em memória dos testes: sem ExecuteDelete nem COPY.</summary>
    private async Task GravarComEfAsync(string nome, List<CagedOcupacaoMes> ocupacoes, List<CagedSetorMes> setores, CancellationToken ct)
    {
        db.CagedOcupacoes.RemoveRange(await db.CagedOcupacoes.Where(c => c.Arquivo == nome).ToListAsync(ct));
        db.CagedSetores.RemoveRange(await db.CagedSetores.Where(c => c.Arquivo == nome).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        db.CagedOcupacoes.AddRange(ocupacoes);
        db.CagedSetores.AddRange(setores);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>PostgreSQL: COPY binário, centenas de milhares de linhas em poucos segundos.</summary>
    private async Task GravarComCopyAsync(string nome, List<CagedOcupacaoMes> ocupacoes, List<CagedSetorMes> setores, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await db.CagedOcupacoes.Where(c => c.Arquivo == nome).ExecuteDeleteAsync(ct);
        await db.CagedSetores.Where(c => c.Arquivo == nome).ExecuteDeleteAsync(ct);

        var conexao = (NpgsqlConnection)db.Database.GetDbConnection();
        await Copiar(conexao, "caged_ocupacao", "familia", ocupacoes.Select(o =>
            (o.Arquivo, o.Competencia, o.Uf, o.Municipio, o.Familia, o.Admissoes, o.Desligamentos)), ct);
        await Copiar(conexao, "caged_setor", "classe", setores.Select(s =>
            (s.Arquivo, s.Competencia, s.Uf, s.Municipio, s.Classe, s.Admissoes, s.Desligamentos)), ct);
        await transacao.CommitAsync(ct);
    }

    private static async Task Copiar(NpgsqlConnection conexao, string tabela, string colunaCodigo,
        IEnumerable<(string, int, string, string, string, int, int)> linhas, CancellationToken ct)
    {
        await using var copia = await conexao.BeginBinaryImportAsync(
            $"COPY {tabela} (arquivo, competencia, uf, municipio, {colunaCodigo}, admissoes, desligamentos) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var (arquivo, competencia, uf, municipio, codigo, adm, desl) in linhas)
        {
            await copia.StartRowAsync(ct);
            await copia.WriteAsync(arquivo, NpgsqlDbType.Varchar, ct);
            await copia.WriteAsync(competencia, NpgsqlDbType.Integer, ct);
            await copia.WriteAsync(uf, NpgsqlDbType.Varchar, ct);
            await copia.WriteAsync(municipio, NpgsqlDbType.Varchar, ct);
            await copia.WriteAsync(codigo, NpgsqlDbType.Varchar, ct);
            await copia.WriteAsync(adm, NpgsqlDbType.Integer, ct);
            await copia.WriteAsync(desl, NpgsqlDbType.Integer, ct);
        }
        await copia.CompleteAsync(ct);
    }
}
