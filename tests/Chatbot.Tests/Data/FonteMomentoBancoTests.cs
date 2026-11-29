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

    // ---- Ranking de cidades ("quais cidades do Nordeste mais contratam…?") ----

    [Fact]
    public async Task Ranking_ordena_as_cidades_da_area_por_contratacoes_nos_12_meses()
    {
        var db = BancoDeTeste.Criar();
        db.Municipios.AddRange(
            new MunicipioRef { CodigoIbge = "2611606", Nome = "Recife", Uf = "PE", NomeNormalizado = "recife" },
            new MunicipioRef { CodigoIbge = "2304400", Nome = "Fortaleza", Uf = "CE", NomeNormalizado = "fortaleza" },
            new MunicipioRef { CodigoIbge = "2208007", Nome = "Picos", Uf = "PI", NomeNormalizado = "picos" },
            new MunicipioRef { CodigoIbge = "3550308", Nome = "São Paulo", Uf = "SP", NomeNormalizado = "sao paulo" });
        db.AddRange(
            Ocup(202609, "261160", 300, 200), Ocup(202510, "261160", 100, 50),  // Recife: 400 admissões
            Ocup(202609, "230440", 350, 400),                                   // Fortaleza: 350
            Ocup(202609, "220800", 10, 5),                                      // Picos: 10
            Ocup(202609, "355030", 9000, 8000),                                 // São Paulo: fora do Nordeste
            Ocup(202609, "999999", 5000, 0),                                    // sem município
            Ocup(202509, "220800", 9999, 0));                                   // fora da janela
        await db.SaveChangesAsync();

        var r = await new FonteMomentoBanco(db, RelogioFixo.Padrao())
            .RankingCidadesOcupacaoAsync("3222", Geografia.Regiao("Nordeste")!.Localidade, 10);

        Assert.Equal(StatusDado.Ok, r.Status);
        var ranking = r.Dados!;
        Assert.Equal("out/2025 a set/2026", ranking.Periodo);
        Assert.Equal(["Recife (PE)", "Fortaleza (CE)", "Picos (PI)"], ranking.Cidades.Select(c => c.Nome));
        Assert.Equal((400, 250, "2611606"), (ranking.Cidades[0].Admissoes, ranking.Cidades[0].Desligamentos, ranking.Cidades[0].CodigoIbge));
        Assert.Equal(-50, ranking.Cidades[1].Saldo);
    }
}
