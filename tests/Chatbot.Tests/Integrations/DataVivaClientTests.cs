using System.Net;
using Chatbot.Api.Integrations.DataViva;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;

namespace Chatbot.Tests.Integrations;

public class DataVivaClientTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    private static DataVivaClient Criar(HttpFalso http) =>
        new(http.CriarCliente("https://api.dataviva.info/"), RelogioFixo.Padrao());

    [Fact]
    public async Task Pede_a_serie_da_ocupacao_com_o_codigo_de_6_digitos_do_municipio()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_jf_3222.txt");

        await Criar(http).ObterSerieOcupacaoAsync("3222", JuizDeFora);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("v1/chart_screen/raisEvolucao", url);
        Assert.Contains("nivel=municipio", url);
        Assert.Contains("loc=313670", url);
        Assert.Contains("cbo=3222", url);
        Assert.Contains("group_by=cbo", url);
    }

    [Fact]
    public async Task Converte_a_resposta_em_series_de_vinculos_e_salario_medio()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_jf_3222.txt");

        var resultado = await Criar(http).ObterSerieOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.Ok, resultado.Status);
        var dados = resultado.Dados!;
        Assert.Equal(20, dados.Vinculos.Pontos.Count);
        Assert.Equal(new PontoSerie(2025, 5958), dados.Vinculos.Ultimo);
        // remuneração total / vínculos = salário médio mensal
        Assert.Equal(2025, dados.SalarioMedio.Ultimo!.Ano);
        Assert.Equal(3448.52m, dados.SalarioMedio.Ultimo.Valor, precision: 2);
        Assert.Equal(DataVivaClient.NomeFonte, resultado.Fonte);
    }

    [Fact]
    public async Task Ocupacao_sem_vinculos_na_cidade_e_SemDado_e_nao_erro()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_vazia.txt");

        var resultado = await Criar(http).ObterSerieOcupacaoAsync("9999", JuizDeFora);

        Assert.Equal(StatusDado.SemDado, resultado.Status);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Motivo));
    }

    [Fact]
    public async Task Serie_total_da_cidade_nao_filtra_ocupacao()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_jf_total.txt");

        var resultado = await Criar(http).ObterSerieTotalAsync(JuizDeFora);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.DoesNotContain("cbo=", url);
        Assert.Contains("group_by=loc", url);
        Assert.Equal(new PontoSerie(2025, 177593), resultado.Dados!.Vinculos.Ultimo);
    }

    [Fact]
    public async Task Estado_usa_nivel_estado_com_codigo_de_2_digitos()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_mg_3222.txt");

        var resultado = await Criar(http).ObterSerieOcupacaoAsync("3222", JuizDeFora.Estado);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("nivel=estado", url);
        Assert.Contains("loc=31&", url);
        Assert.Equal(new PontoSerie(2025, 129786), resultado.Dados!.Vinculos.Ultimo);
    }

    [Fact]
    public async Task Regiao_usa_nivel_regiao_com_o_codigo_IBGE_da_regiao()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_mg_3222.txt");

        await Criar(http).ObterSerieOcupacaoAsync("3222", Localidade.DoRegiao("2", "Nordeste"));

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("nivel=regiao&loc=2&", url);
    }

    [Fact]
    public async Task Brasil_usa_nivel_regiao_sem_localidade()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_brasil_3222.txt");

        var resultado = await Criar(http).ObterSerieOcupacaoAsync("3222", Localidade.Brasil);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("nivel=regiao", url);
        Assert.DoesNotContain("loc=", url);
        Assert.Equal(new PontoSerie(2025, 1297815), resultado.Dados!.Vinculos.Ultimo);
    }

    [Fact]
    public async Task Total_do_Brasil_soma_as_5_regioes()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_brasil_total.txt");

        var resultado = await Criar(http).ObterSerieTotalAsync(Localidade.Brasil);

        Assert.Equal(new PontoSerie(2025, 60679619), resultado.Dados!.Vinculos.Ultimo);
    }

    [Fact]
    public async Task Falha_HTTP_vira_Erro()
    {
        var resultado = await Criar(HttpFalso.ComStatus(HttpStatusCode.InternalServerError))
            .ObterSerieOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }

    [Fact]
    public async Task Tempo_esgotado_vira_Erro()
    {
        var http = HttpFalso.ComExcecao(new TaskCanceledException("timeout"));

        var resultado = await Criar(http).ObterSerieOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }

    [Fact]
    public async Task Resposta_em_formato_inesperado_vira_Erro()
    {
        var resultado = await Criar(HttpFalso.ComConteudo("data: {isso nao e json"))
            .ObterSerieOcupacaoAsync("3222", JuizDeFora);

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }

    [Fact]
    public async Task Lista_o_catalogo_de_ocupacoes_com_familia_CBO()
    {
        var http = HttpFalso.ComArquivo("dataviva_ocupacoes_amostra.json");

        var resultado = await Criar(http).ListarOcupacoesAsync();

        Assert.Contains("v1/metadados_ocupacao/traducao/pt", Assert.Single(http.UrlsChamadas));
        var ocupacoes = resultado.Dados!;
        Assert.Equal(22, ocupacoes.Count);
        var caixa = Assert.Single(ocupacoes, o => o.CodigoOcupacao == "421125");
        Assert.Equal("Operador de caixa", caixa.NomeOcupacao);
        Assert.Equal("4211", caixa.CboFamilia);
        Assert.Equal("Caixas e bilheteiros (exceto caixa de banco)", caixa.NomeFamilia);
    }

    // ---- Fase 4: setores (CNAE) ----

    [Fact]
    public async Task Pede_a_serie_do_setor_pela_classe_CNAE()
    {
        var http = HttpFalso.ComArquivo("dataviva_rais_evolucao_jf_47211.txt");

        var resultado = await Criar(http).ObterSerieSetorAsync("47211", JuizDeFora);

        var url = Assert.Single(http.UrlsChamadas);
        Assert.Contains("nivel=municipio&loc=313670", url);
        Assert.Contains("cnae=47211", url);
        Assert.Contains("group_by=cnae", url);
        Assert.Equal(new PontoSerie(2025, 1950), resultado.Dados!.Vinculos.Ultimo);
    }

    [Fact]
    public async Task Catalogo_de_setores_traz_uma_linha_por_subclasse()
    {
        var http = HttpFalso.ComArquivo("dataviva_setores_amostra.json");

        var resultado = await Criar(http).ListarSetoresAsync();

        Assert.Contains("metadados_cnae_classe/traducao/pt", Assert.Single(http.UrlsChamadas));
        var padaria = resultado.Dados!.Single(s => s.CodigoSubclasse == "4721102");
        Assert.Equal("47211", padaria.CnaeClasse);
        Assert.Equal("G", padaria.Secao);
        Assert.Contains("Padaria", padaria.NomeSubclasse);
        Assert.StartsWith("Comércio varejista de produtos de padaria", padaria.NomeClasse);
    }
}
