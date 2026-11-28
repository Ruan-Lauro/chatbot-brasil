using Chatbot.Api.Data;
using Chatbot.Api.Models;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Data;

public class RepositorioReferenciaTests
{
    private static async Task<RepositorioReferencia> CriarComDados()
    {
        var repositorio = new RepositorioReferencia(BancoDeTeste.Criar());
        await repositorio.SalvarMunicipiosAsync(
        [
            new Municipio("3136702", "Juiz de Fora", "MG"),
            new Municipio("3106200", "Belo Horizonte", "MG"),
            new Municipio("3550308", "São Paulo", "SP"),
            new Municipio("3549805", "São José do Rio Preto", "SP"),
            new Municipio("2927408", "Salvador", "BA"),
        ]);
        await repositorio.SalvarOcupacoesAsync(
        [
            new OcupacaoCatalogo("322205", "Técnico de enfermagem", "3222", "Técnicos e auxiliares de enfermagem"),
            new OcupacaoCatalogo("322230", "Auxiliar de enfermagem", "3222", "Técnicos e auxiliares de enfermagem"),
            new OcupacaoCatalogo("223505", "Enfermeiro", "2235", "Enfermeiros e afins"),
            new OcupacaoCatalogo("421125", "Operador de caixa", "4211", "Caixas e bilheteiros (exceto caixa de banco)"),
            new OcupacaoCatalogo("212405", "Analista de desenvolvimento de sistemas", "2124", "Analistas de tecnologia da informação"),
            new OcupacaoCatalogo("252725", "Analista de logística", "2527", "Profissionais de planejamento, programação e controles logísticos"),
        ]);
        return repositorio;
    }

    [Fact]
    public async Task Encontra_municipio_sem_acento_e_sem_maiuscula()
    {
        var repositorio = await CriarComDados();

        var encontrados = await repositorio.BuscarMunicipiosAsync("sao paulo", 10);

        Assert.Equal("3550308", encontrados[0].CodigoIbge);
    }

    [Fact]
    public async Task Nome_exato_vem_antes_de_nome_que_so_contem_o_termo()
    {
        var repositorio = await CriarComDados();

        var encontrados = await repositorio.BuscarMunicipiosAsync("São Paulo", 10);

        Assert.Equal("São Paulo", encontrados[0].Nome);
    }

    [Fact]
    public async Task Busca_por_palavras_fora_de_ordem_e_ignorando_ligacao()
    {
        var repositorio = await CriarComDados();

        var encontrados = await repositorio.BuscarMunicipiosAsync("fora juiz", 10);

        Assert.Equal("3136702", Assert.Single(encontrados).CodigoIbge);
    }

    [Fact]
    public async Task Respeita_o_limite()
    {
        var repositorio = await CriarComDados();

        Assert.Single(await repositorio.BuscarMunicipiosAsync("sao", 1));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("cidade que nao existe")]
    public async Task Sem_resultado_devolve_lista_vazia(string termo)
    {
        var repositorio = await CriarComDados();

        Assert.Empty(await repositorio.BuscarMunicipiosAsync(termo, 10));
    }

    [Fact]
    public async Task Obtem_municipio_pelo_codigo()
    {
        var repositorio = await CriarComDados();

        Assert.Equal("Belo Horizonte", (await repositorio.ObterMunicipioAsync("3106200"))!.Nome);
        Assert.Null(await repositorio.ObterMunicipioAsync("9999999"));
    }

    [Fact]
    public async Task Encontra_a_familia_CBO_pelo_nome_da_ocupacao()
    {
        var repositorio = await CriarComDados();

        var encontradas = await repositorio.BuscarOcupacoesAsync("tecnico enfermagem", 10);

        var primeira = encontradas[0];
        Assert.Equal("3222", primeira.Familia.CboFamilia);
        Assert.Equal("Técnico de enfermagem", primeira.TituloEncontrado);
    }

    [Fact]
    public async Task Cada_familia_aparece_uma_vez_so()
    {
        var repositorio = await CriarComDados();

        var encontradas = await repositorio.BuscarOcupacoesAsync("enfermagem", 10);

        // "Técnico de enfermagem" e "Auxiliar de enfermagem" são da mesma família 3222
        Assert.Single(encontradas, o => o.Familia.CboFamilia == "3222");
    }

    [Fact]
    public async Task Titulo_exato_vem_primeiro()
    {
        var repositorio = await CriarComDados();

        var encontradas = await repositorio.BuscarOcupacoesAsync("Operador de caixa", 10);

        Assert.Equal("4211", encontradas[0].Familia.CboFamilia);
    }

    [Fact]
    public async Task Obtem_familia_pelo_codigo()
    {
        var repositorio = await CriarComDados();

        var familia = await repositorio.ObterOcupacaoAsync("2124");

        Assert.Equal("Analistas de tecnologia da informação", familia!.Nome);
        Assert.Null(await repositorio.ObterOcupacaoAsync("0000"));
    }

    [Fact]
    public async Task Informa_se_as_tabelas_ja_foram_carregadas()
    {
        var vazio = new RepositorioReferencia(BancoDeTeste.Criar());
        var cheio = await CriarComDados();

        Assert.Equal((0, 0), await vazio.ContarAsync());
        Assert.Equal((5, 6), await cheio.ContarAsync());
    }

    // ---- Fase 4: setores (CNAE) ----

    private static async Task<RepositorioReferencia> CriarComSetores()
    {
        var repositorio = new RepositorioReferencia(BancoDeTeste.Criar());
        await repositorio.SalvarSetoresAsync(
        [
            new SetorCatalogo("4721101", "Padaria e confeitaria com predominância de produção própria", "47211",
                "Comércio varejista de produtos de padaria, laticínio, doces, balas e semelhantes", "G"),
            new SetorCatalogo("4721102", "Padaria e confeitaria com predominância de revenda", "47211",
                "Comércio varejista de produtos de padaria, laticínio, doces, balas e semelhantes", "G"),
            new SetorCatalogo("1091100", "Fabricação de produtos de panificação", "10911",
                "Fabricação de produtos de panificação", "C"),
            new SetorCatalogo("9602501", "Cabeleireiros", "96025", "Cabeleireiros e outras atividades de tratamento de beleza", "S"),
            new SetorCatalogo("5611201", "Restaurantes e similares", "56112",
                "Restaurantes e outros estabelecimentos de serviços de alimentação e bebidas", "I"),
        ]);
        return repositorio;
    }

    [Theory]
    [InlineData("padaria", "47211")]
    [InlineData("Padarias", "47211")]
    [InlineData("cabeleireiro", "96025")]
    [InlineData("restaurante", "56112")]
    [InlineData("panificacao", "10911")]
    [InlineData("empresa de panificação", "10911")] // "empresa" não está no nome da CNAE
    [InlineData("negócio de restaurante", "56112")]
    public async Task Encontra_o_setor_pelo_nome_do_negocio(string termo, string classe)
    {
        var repositorio = await CriarComSetores();

        var encontrados = await repositorio.BuscarSetoresAsync(termo, 5);

        Assert.Equal(classe, encontrados[0].Setor.CnaeClasse);
    }

    [Fact]
    public async Task Cada_classe_aparece_uma_vez_com_o_titulo_que_casou()
    {
        var repositorio = await CriarComSetores();

        var encontrados = await repositorio.BuscarSetoresAsync("padaria", 5);

        var padaria = Assert.Single(encontrados, e => e.Setor.CnaeClasse == "47211");
        Assert.StartsWith("Padaria e confeitaria", padaria.TituloEncontrado);
        Assert.Equal("G", padaria.Setor.Secao);
    }

    [Fact]
    public async Task Obtem_o_setor_pela_classe()
    {
        var repositorio = await CriarComSetores();

        var setor = await repositorio.ObterSetorAsync("96025");

        Assert.Equal("Cabeleireiros e outras atividades de tratamento de beleza", setor!.Nome);
        Assert.Null(await repositorio.ObterSetorAsync("99999"));
        Assert.Equal(5, await repositorio.ContarSetoresAsync());
    }

    [Fact]
    public async Task Nome_popular_do_negocio_acha_a_classe_oficial()
    {
        var repositorio = await CriarComSetores();
        await repositorio.SalvarSetoresAsync(
        [
            new SetorCatalogo("4771701", "Comércio varejista de produtos farmacêuticos, sem manipulação de fórmulas", "47717",
                "Comércio varejista de produtos farmacêuticos para uso humano e veterinário", "G"),
        ]);

        var encontrados = await repositorio.BuscarSetoresAsync("farmácia", 5);

        Assert.Equal("47717", encontrados[0].Setor.CnaeClasse);
    }

    [Fact]
    public async Task Palavra_de_duas_letras_nao_vale_como_pedaco_de_outra()
    {
        // Caso real: "analista de TI" achava "Analista de logística" ("ti" dentro de "logística").
        var repositorio = await CriarComDados();

        var encontradas = await repositorio.BuscarOcupacoesAsync("analista de ti", 10);

        Assert.Contains(encontradas, e => e.Familia.CboFamilia == "2124");
    }
}
