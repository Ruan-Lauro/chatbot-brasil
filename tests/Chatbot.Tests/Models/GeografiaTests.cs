using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Tests.Models;

public class GeografiaTests
{
    [Fact]
    public void Tem_os_27_estados_e_as_5_regioes()
    {
        Assert.Equal(27, Geografia.Estados.Count);
        Assert.Equal(5, Geografia.Regioes.Count);
        Assert.All(Geografia.Estados, e => Assert.Contains(Geografia.Regioes, r => r.Codigo == e.CodigoRegiao));
    }

    [Theory]
    [InlineData("PI", "22")]
    [InlineData("pi", "22")]
    [InlineData("Piauí", "22")]
    [InlineData("piaui", "22")]
    [InlineData("22", "22")]
    [InlineData("Minas Gerais", "31")]
    [InlineData("DF", "53")]
    public void Encontra_estado_pela_sigla_nome_ou_codigo(string texto, string codigo)
    {
        Assert.Equal(codigo, Geografia.Estado(texto)!.Codigo);
    }

    [Theory]
    [InlineData("Nordeste", "2")]
    [InlineData("nordeste", "2")]
    [InlineData("centro-oeste", "5")]
    [InlineData("Centro Oeste", "5")]
    [InlineData("centro_oeste", "5")]
    [InlineData("3", "3")]
    public void Encontra_regiao_pelo_nome_ou_codigo(string texto, string codigo)
    {
        Assert.Equal(codigo, Geografia.Regiao(texto)!.Codigo);
    }

    [Fact]
    public void Texto_desconhecido_nao_e_estado_nem_regiao()
    {
        Assert.Null(Geografia.Estado("Atlântida"));
        Assert.Null(Geografia.Regiao("Atlântida"));
    }

    [Fact]
    public void Estado_vira_localidade_com_a_sigla()
    {
        var pi = Geografia.Estado("PI")!.Localidade;

        Assert.Equal(NivelLocalidade.Estado, pi.Nivel);
        Assert.Equal("22", pi.Codigo);
        Assert.Equal("PI", pi.Nome);
    }

    [Theory]
    [InlineData("Vale a pena ser enfermeiro no Piauí?", "22")]
    [InlineData("como está TI em minas gerais", "31")]
    [InlineData("Vale a pena ser médico no estado de São Paulo?", "35")]
    [InlineData("e no RJ?", "33")]
    public void Acha_o_estado_escrito_na_pergunta(string pergunta, string codigo)
    {
        Assert.Equal(codigo, Geografia.EstadoNaPergunta(pergunta)!.Codigo);
    }

    [Theory]
    [InlineData("Vale a pena ser enfermeiro em São Paulo?")]   // a cidade, não o estado
    [InlineData("Vale a pena ser enfermeiro em Juiz de Fora?")]
    [InlineData("Vale a pena ser pintor?")]                     // "pi" dentro de palavra não conta
    public void Nao_confunde_cidade_ou_palavra_com_estado(string pergunta)
    {
        Assert.Null(Geografia.EstadoNaPergunta(pergunta));
    }

    [Theory]
    [InlineData("Vale a pena ser programador no Nordeste?", "2")]
    [InlineData("TI na região sul", "4")]
    [InlineData("e no centro-oeste?", "5")]
    public void Acha_a_regiao_escrita_na_pergunta(string pergunta, string codigo)
    {
        Assert.Equal(codigo, Geografia.RegiaoNaPergunta(pergunta)!.Codigo);
    }

    [Fact]
    public void Sul_dentro_de_outra_expressao_nao_e_regiao()
    {
        Assert.Null(Geografia.RegiaoNaPergunta("Vale a pena ser enfermeiro em Rio Grande do Sul?"));
    }

    [Theory]
    [InlineData("3136702", "MG")]
    [InlineData("2208007", "PI")]
    public void Estado_do_codigo_de_municipio(string municipio, string sigla)
    {
        Assert.Equal(sigla, Geografia.EstadoDoMunicipio(municipio)!.Sigla);
    }
}
