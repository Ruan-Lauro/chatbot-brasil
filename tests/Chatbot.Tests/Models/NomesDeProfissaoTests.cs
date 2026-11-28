using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class NomesDeProfissaoTests
{
    // Caso real: "mercado de desenvolvedor no Brasil" caiu em Técnicos de desenvolvimento (3171,
    // 104 mil empregos, caindo), quando a maior parte dos desenvolvedores na RAIS é Analista de TI
    // (2124, 490 mil empregos, crescendo 7,3% ao ano).
    [Theory]
    [InlineData("desenvolvedor", "2124")]
    [InlineData("Desenvolvedores", "2124")]
    [InlineData("o mercado de desenvolvedor de software", "2124")]
    [InlineData("programador", "2124")]
    [InlineData("engenheiro de software", "2124")]
    [InlineData("dev front-end", "2124")]
    [InlineData("Eletricista em Curitiba ganha bem?", "7156")] // avaliação: caía em 3413 (técnicos marítimos)
    [InlineData("eletricistas", "7156")]
    [InlineData("Como está o mercado de analista de TI no Brasil?", "2124")] // caía em analista de logística
    [InlineData("quero trabalhar com TI", "2124")]
    [InlineData("profissional de tecnologia da informação", "2124")]
    public void Nome_popular_vira_a_familia_CBO(string nome, string familia) =>
        Assert.Equal(familia, NomesDeProfissao.Familia(nome));

    [Theory]
    [InlineData("técnico de desenvolvimento de sistemas")]
    [InlineData("enfermeiro")]
    [InlineData("desenvolvimento rural")]
    [InlineData("analista de logística")]
    [InlineData("")]
    public void Nome_sem_apelido_cadastrado_devolve_nulo(string nome) => Assert.Null(NomesDeProfissao.Familia(nome));

    [Fact]
    public void Aviso_explica_que_desenvolvedores_aparecem_em_duas_familias()
    {
        var aviso = NomesDeProfissao.Aviso("2124");

        Assert.Contains("2124", aviso);
        Assert.Contains("3171", aviso);
    }
}
