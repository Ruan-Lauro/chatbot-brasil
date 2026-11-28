using Chatbot.Api.Services;
using Chatbot.Tests.Apoio;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Tests.Services;

public class ImportacaoCagedServiceTests
{
    private static string Caminho(string arquivo) => Path.Combine(AppContext.BaseDirectory, "Fixtures", arquivo);

    [Fact]
    public async Task Importa_o_arquivo_7z_do_CAGED_direto_sem_extrair()
    {
        var db = BancoDeTeste.Criar();
        await using var arquivo = File.OpenRead(Caminho("CAGEDMOV202510_amostra.7z"));

        var resumo = await new ImportacaoCagedService(db).ImportarAsync(arquivo, "CAGEDMOV202510.7z");

        Assert.Equal("CAGEDMOV202510", resumo.Arquivo);
        var jf = await db.CagedOcupacoes.SingleAsync(c => c.Municipio == "313670" && c.Familia == "3222");
        Assert.Equal((8, 4), (jf.Admissoes, jf.Desligamentos));
        Assert.True(await db.CagedSetores.AnyAsync(c => c.Municipio == "313670" && c.Classe == "47211"));
    }

    [Fact]
    public async Task Importar_o_mesmo_arquivo_de_novo_substitui_sem_duplicar()
    {
        var db = BancoDeTeste.Criar();
        var servico = new ImportacaoCagedService(db);
        for (var i = 0; i < 2; i++)
        {
            await using var arquivo = File.OpenRead(Caminho("CAGEDMOV202510_amostra.7z"));
            await servico.ImportarAsync(arquivo, "CAGEDMOV202510.7z");
        }

        Assert.Equal(1, await db.CagedOcupacoes.CountAsync(c => c.Municipio == "313670" && c.Familia == "3222"));
    }

    [Fact]
    public async Task Nome_de_arquivo_que_nao_e_do_CAGED_e_recusado()
    {
        await using var arquivo = File.OpenRead(Caminho("CAGEDMOV202510_amostra.7z"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new ImportacaoCagedService(BancoDeTeste.Criar()).ImportarAsync(arquivo, "dados.7z"));
    }
}
