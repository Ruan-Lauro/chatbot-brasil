using System.IO.Compression;
using Chatbot.Api.Services;
using Chatbot.Tests.Apoio;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Tests.Services;

public class ImportacaoCensoSuperiorServiceTests
{
    /// <summary>Zip com a mesma estrutura de pastas do arquivo do INEP, mas com as amostras.</summary>
    private static MemoryStream ZipDeAmostra()
    {
        var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntryFromFile(Caminho("inep_cursos_amostra.csv"),
                "microdados_censo_da_educacao_superior_2024/dados/MICRODADOS_CADASTRO_CURSOS_2024.CSV");
            zip.CreateEntryFromFile(Caminho("inep_ies_amostra.csv"),
                "microdados_censo_da_educacao_superior_2024/dados/MICRODADOS_ED_SUP_IES_2024.CSV");
            zip.CreateEntry("microdados_censo_da_educacao_superior_2024/leia-me/Leia_me.pdf");
        }
        memoria.Position = 0;
        return memoria;
    }

    private static string Caminho(string arquivo) => Path.Combine(AppContext.BaseDirectory, "Fixtures", arquivo);

    [Fact]
    public async Task Importa_formados_e_cursos_publicos_do_zip_do_INEP()
    {
        var db = BancoDeTeste.Criar();
        var servico = new ImportacaoCensoSuperiorService(db);

        var resumo = await servico.ImportarAsync(ZipDeAmostra());

        Assert.Equal(2024, resumo.Ano);
        Assert.Equal(243, (await db.FormadosCursos.SingleAsync(f => f.Uf == "PI" && f.Cine == "0913E01")).Concluintes);
        Assert.Contains(await db.CursosPublicos.ToListAsync(), c => c.Instituicao.Contains("UFPI"));
        Assert.Equal(await db.FormadosCursos.CountAsync(), resumo.LinhasFormados);
    }

    [Fact]
    public async Task Importar_o_mesmo_ano_de_novo_substitui_sem_duplicar()
    {
        var db = BancoDeTeste.Criar();
        var servico = new ImportacaoCensoSuperiorService(db);

        await servico.ImportarAsync(ZipDeAmostra());
        var formados = await db.FormadosCursos.CountAsync();
        var publicos = await db.CursosPublicos.CountAsync();
        await servico.ImportarAsync(ZipDeAmostra());

        Assert.Equal(formados, await db.FormadosCursos.CountAsync());
        Assert.Equal(publicos, await db.CursosPublicos.CountAsync());
    }

    [Fact]
    public async Task Zip_sem_os_arquivos_esperados_da_erro_claro()
    {
        var vazio = new MemoryStream();
        using (new ZipArchive(vazio, ZipArchiveMode.Create, leaveOpen: true)) { }
        vazio.Position = 0;

        var erro = await Assert.ThrowsAsync<InvalidDataException>(
            () => new ImportacaoCensoSuperiorService(BancoDeTeste.Criar()).ImportarAsync(vazio));

        Assert.Contains("MICRODADOS_CADASTRO_CURSOS", erro.Message);
    }
}
