using Chatbot.Api.Data;
using Chatbot.Api.Data.Entities;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Data;

public class FonteEducacaoBancoTests
{
    private static readonly Municipio Picos = new("2208007", "Picos", "PI");

    private static FormadosCursoUf Formados(string uf, string cine, int concluintes, int ano = 2024, string nome = "Enfermagem") =>
        new() { Ano = ano, Uf = uf, Cine = cine, NomeCurso = nome, Concluintes = concluintes };

    private static CursoPublicoRef Publico(
        string municipio, string cine, string instituicao, bool presencial = true, string uf = "PI", int concluintes = 0) =>
        new() { Ano = 2024, CodigoMunicipio = municipio, Uf = uf, Cine = cine, Instituicao = instituicao, NomeCurso = "Enfermagem",
                Presencial = presencial, Concluintes = concluintes };

    private static async Task<FonteEducacaoBanco> Criar(params object[] linhas)
    {
        var db = BancoDeTeste.Criar();
        db.AddRange(linhas);
        await db.SaveChangesAsync();
        return new FonteEducacaoBanco(db, RelogioFixo.Padrao());
    }

    [Fact]
    public async Task Ocupacao_sem_curso_superior_devolve_nulo()
    {
        var fonte = await Criar(Formados("PI", "0913E01", 100));

        Assert.Null(await fonte.ObterFormacaoAsync("3222", Picos));
    }

    [Fact]
    public async Task Sem_censo_importado_devolve_sem_dado_explicando_como_importar()
    {
        var fonte = await Criar();

        var resultado = await fonte.ObterFormacaoAsync("2235", Picos);

        Assert.Equal(StatusDado.SemDado, resultado!.Status);
        Assert.Contains("importar-inep", resultado.Motivo);
    }

    [Fact]
    public async Task Soma_formados_do_estado_e_do_Brasil_no_ano_mais_recente()
    {
        var fonte = await Criar(
            Formados("PI", "0913E01", 1200),
            Formados("MG", "0913E01", 4000),
            Formados("", "0913E01", 10),             // sem município: só no Brasil
            Formados("PI", "0421D01", 1800, nome: "Direito"),
            Formados("PI", "0913E01", 999, ano: 2023));

        var resultado = await fonte.ObterFormacaoAsync("2235", Picos);

        var dados = resultado!.Dados!;
        Assert.Equal(2024, dados.Ano);
        Assert.Equal(1200, dados.ConcluintesArea);
        Assert.Equal(5210, dados.ConcluintesBrasil);
        Assert.Equal(["Enfermagem"], dados.Cursos);
        Assert.Contains("INEP", resultado.Fonte);
    }

    [Fact]
    public async Task Monta_o_historico_de_formados_da_area_com_todos_os_anos_importados()
    {
        var fonte = await Criar(
            Formados("PI", "0913E01", 1123, ano: 2019),
            Formados("PI", "0913E01", 1050, ano: 2022),
            Formados("MG", "0913E01", 4000, ano: 2022),
            Formados("PI", "0421D01", 1800, ano: 2022, nome: "Direito"),
            Formados("PI", "0913E01", 1216));

        var historico = (await fonte.ObterFormacaoAsync("2235", Picos))!.Dados!.HistoricoArea!;

        Assert.Equal([new PontoSerie(2019, 1123), new PontoSerie(2022, 1050), new PontoSerie(2024, 1216)], historico.Pontos);
    }

    [Fact]
    public async Task Com_um_ano_so_nao_ha_historico()
    {
        var fonte = await Criar(Formados("PI", "0913E01", 1216));

        Assert.Null((await fonte.ObterFormacaoAsync("2235", Picos))!.Dados!.HistoricoArea);
    }

    [Fact]
    public async Task Licenciaturas_entram_pelo_prefixo_do_codigo()
    {
        var fonte = await Criar(
            Formados("PI", "0114M01", 300, nome: "Matemática formação de professor"),
            Formados("PI", "0115L13", 200, nome: "Letras português formação de professor"),
            Formados("PI", "0114E03", 900, nome: "Educação física formação de professor")); // é da família 2241

        var dados = (await fonte.ObterFormacaoAsync("2321", Picos))!.Dados!;

        Assert.Equal(500, dados.ConcluintesArea);
        Assert.Equal(2, dados.Cursos.Count);
    }

    [Fact]
    public async Task Lista_cursos_publicos_da_cidade_e_conta_cidades_do_estado()
    {
        var fonte = await Criar(
            Formados("PI", "0913E01", 1200),
            Publico("2208007", "0913E01", "Universidade Federal do Piauí (UFPI)"),
            Publico("2208007", "0913E01", "Universidade Estadual do Piauí (UESPI)"),
            Publico("2208007", "0421D01", "Universidade Estadual do Piauí (UESPI)"), // outro curso
            Publico("2211001", "0913E01", "Universidade Federal do Piauí (UFPI)"),
            Publico("2203909", "0913E01", "Universidade Federal do Piauí (UFPI)", presencial: false), // só polo EaD
            Publico("3136702", "0913E01", "Universidade Federal de Juiz de Fora (UFJF)", uf: "MG"));

        var dados = (await fonte.ObterFormacaoAsync("2235", Picos))!.Dados!;

        Assert.Equal(2, dados.PublicasNaCidade.Count);
        Assert.All(dados.PublicasNaCidade, p => Assert.Equal("Picos", p.Municipio));
        Assert.Equal(2, dados.CidadesComPublica); // Picos e Teresina (o polo EaD não conta)
    }

    [Fact]
    public async Task Prefere_curso_presencial_e_limita_a_lista()
    {
        var linhas = new List<object> { Formados("PI", "0913E01", 1200) };
        linhas.Add(Publico("2208007", "0913E01", "Instituto A", presencial: false));
        linhas.AddRange(Enumerable.Range(1, 6).Select(i => Publico("2208007", "0913E01", $"Universidade {i}")));
        var fonte = await Criar(linhas.ToArray());

        var publicas = (await fonte.ObterFormacaoAsync("2235", Picos))!.Dados!.PublicasNaCidade;

        Assert.Equal(FonteEducacaoBanco.MaximoCursosListados, publicas.Count);
        Assert.All(publicas, p => Assert.True(p.Presencial));
    }

    [Fact]
    public async Task Estado_soma_os_formados_do_estado_e_lista_as_principais_cidades()
    {
        var fonte = await Criar(
            Formados("PI", "0913E01", 1200),
            Formados("MG", "0913E01", 4000),
            new MunicipioRef { CodigoIbge = "2211001", Nome = "Teresina", Uf = "PI" },
            new MunicipioRef { CodigoIbge = "2208007", Nome = "Picos", Uf = "PI" },
            Publico("2211001", "0913E01", "UFPI", concluintes: 90),
            Publico("2208007", "0913E01", "UFPI", concluintes: 60));

        var dados = (await fonte.ObterFormacaoAsync("2235", Geografia.Estado("PI")!.Localidade))!.Dados!;

        Assert.Equal(1200, dados.ConcluintesArea);
        Assert.Empty(dados.PublicasNaCidade);
        Assert.Equal(2, dados.CidadesComPublica);
        Assert.Equal(["Teresina", "Picos"], dados.PrincipaisCidades);
    }

    [Fact]
    public async Task Regiao_soma_os_estados_da_regiao()
    {
        var fonte = await Criar(
            Formados("PI", "0913E01", 1200),
            Formados("CE", "0913E01", 2000),
            Formados("MG", "0913E01", 4000));

        var dados = (await fonte.ObterFormacaoAsync("2235", Geografia.Regiao("Nordeste")!.Localidade))!.Dados!;

        Assert.Equal(3200, dados.ConcluintesArea);
        Assert.Equal(7200, dados.ConcluintesBrasil);
    }

    [Fact]
    public async Task Brasil_soma_tudo()
    {
        var fonte = await Criar(Formados("PI", "0913E01", 1200), Formados("", "0913E01", 10));

        var dados = (await fonte.ObterFormacaoAsync("2235", Localidade.Brasil))!.Dados!;

        Assert.Equal(1210, dados.ConcluintesArea);
    }
}
