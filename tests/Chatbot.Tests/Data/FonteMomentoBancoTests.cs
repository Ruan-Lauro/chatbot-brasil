using Chatbot.Api.Data;
using Chatbot.Api.Data.Entities;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Data;

public class FonteMomentoBancoTests
{
    private static readonly Localidade JuizDeFora = Localidade.DoMunicipio(new Municipio("3136702", "Juiz de Fora", "MG"));

    private static CagedOcupacaoMes Ocup(int competencia, string municipio, int adm, int desl, string arquivo = "CAGEDMOV", string familia = "3222") =>
        new() { Arquivo = $"{arquivo}{competencia}", Competencia = competencia, Uf = municipio[..2], Municipio = municipio,
                Familia = familia, Admissoes = adm, Desligamentos = desl };

    private static CagedSetorMes Setor(int competencia, string municipio, int adm, int desl) =>
        new() { Arquivo = $"CAGEDMOV{competencia}", Competencia = competencia, Uf = municipio[..2], Municipio = municipio,
                Classe = "47211", Admissoes = adm, Desligamentos = desl };

    private static async Task<FonteMomentoBanco> Criar(params object[] linhas)
    {
        var db = BancoDeTeste.Criar();
        db.AddRange(linhas);
        await db.SaveChangesAsync();
        return new FonteMomentoBanco(db, RelogioFixo.Padrao());
    }

    [Fact]
    public async Task Soma_os_ultimos_12_meses_a_partir_do_mes_mais_recente_importado()
    {
        var fonte = await Criar(
            Ocup(202509, "313670", 999, 0),          // fora da janela (13º mês)
            Ocup(202510, "313670", 100, 80),
            Ocup(202609, "313670", 50, 30),
            Ocup(202609, "330455", 7, 7),            // outra cidade
            Ocup(202601, "313670", 5, 0, "CAGEDFOR")); // declarado fora do prazo, no mês da movimentação

        var r = await fonte.ObterOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.Ok, r.Status);
        Assert.Equal(new MomentoEmprego(202510, 202609, 155, 110), r.Dados);
        Assert.Equal("Novo CAGED (Ministério do Trabalho)", r.Fonte);
    }

    [Fact]
    public async Task Estado_regiao_e_Brasil_somam_as_cidades_certas()
    {
        var fonte = await Criar(
            Ocup(202609, "313670", 10, 0), Ocup(202609, "310620", 20, 0),   // MG
            Ocup(202609, "330455", 40, 0),                                    // RJ
            Ocup(202609, "220800", 80, 0),                                    // PI
            Ocup(202609, "999999", 160, 0));                                  // sem município

        Assert.Equal(30, (await fonte.ObterOcupacaoAsync("3222", Geografia.Estado("MG")!.Localidade)).Dados!.Admissoes);
        Assert.Equal(70, (await fonte.ObterOcupacaoAsync("3222", Geografia.Regiao("Sudeste")!.Localidade)).Dados!.Admissoes);
        Assert.Equal(310, (await fonte.ObterOcupacaoAsync("3222", Localidade.Brasil)).Dados!.Admissoes);
    }

    [Fact]
    public async Task Setor_usa_a_classe_CNAE()
    {
        var fonte = await Criar(Setor(202609, "313670", 12, 3), Ocup(202609, "313670", 1, 1));

        Assert.Equal(new MomentoEmprego(202510, 202609, 12, 3), (await fonte.ObterSetorAsync("47211", JuizDeFora)).Dados);
    }

    [Fact]
    public async Task Sem_movimentacao_no_lugar_e_sem_dado()
    {
        var fonte = await Criar(Ocup(202609, "330455", 7, 7));

        var r = await fonte.ObterOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.SemDado, r.Status);
    }

    [Fact]
    public async Task Sem_CAGED_importado_explica_como_importar()
    {
        var r = await (await Criar()).ObterOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.SemDado, r.Status);
        Assert.Contains("importar-caged", r.Motivo);
    }
}
