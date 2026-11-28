using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class CursosDaOcupacaoTests
{
    [Fact]
    public void Enfermeiros_vem_do_curso_de_Enfermagem()
    {
        Assert.Equal(["0913E01"], CursosDaOcupacao.Codigos("2235"));
    }

    [Fact]
    public void Tecnicos_de_enfermagem_nao_tem_curso_superior_ligado()
    {
        // Formação técnica (ensino médio), fora do Censo da Educação Superior.
        Assert.Empty(CursosDaOcupacao.Codigos("3222"));
        Assert.False(CursosDaOcupacao.TemCursoSuperior("3222"));
    }

    [Fact]
    public void Analistas_de_TI_juntam_varios_cursos_de_computacao()
    {
        var codigos = CursosDaOcupacao.Codigos("2124");

        Assert.Contains("0613C01", codigos); // Ciência da computação
        Assert.Contains("0613S01", codigos); // Sistemas de informação
        Assert.True(codigos.Count >= 5);
    }

    [Theory]
    [InlineData("0114M01", true)]   // Matemática formação de professor
    [InlineData("0115L13", true)]   // Letras português formação de professor
    [InlineData("0114E05", false)]  // Enfermagem formação de professor: não é para o ensino médio
    [InlineData("0113P01", false)]  // Pedagogia vai para o ensino fundamental
    public void Professores_do_ensino_medio_vem_das_licenciaturas(string cine, bool esperado)
    {
        Assert.Equal(esperado, CursosDaOcupacao.Pertence("2321", cine));
    }

    [Fact]
    public void Nenhum_curso_e_ligado_a_duas_familias()
    {
        // Senão, os mesmos formados seriam contados como concorrentes em duas profissões.
        var repetidos = CursosDaOcupacao.Todos
            .SelectMany(par => par.Value.Select(c => (Familia: par.Key, Cine: c)))
            .GroupBy(x => x.Cine)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);

        Assert.Empty(repetidos);
    }

    [Fact]
    public void Todas_as_familias_e_codigos_tem_formato_valido()
    {
        foreach (var (familia, codigos) in CursosDaOcupacao.Todos)
        {
            Assert.True(Ocupacao.FamiliaValida(familia), familia);
            Assert.All(codigos, c => Assert.Matches("^[0-9]{4}[A-Z][0-9]{2}$|^[0-9]{4}$", c));
        }
    }

    [Theory]
    [InlineData("0615S02", "0613S01")] // Sistemas de informação
    [InlineData("0614C01", "0613C01")] // Ciência da computação
    [InlineData("0616E01", "0714E04")] // Engenharia de computação (DCN Computação)
    [InlineData("0617C01", "0681C01")] // Ciência de dados
    [InlineData("0913E01", "0913E01")] // não mudou
    public void Codigo_CINE_antigo_vira_o_codigo_de_2024(string antigo, string atual) =>
        Assert.Equal(atual, CursosDaOcupacao.CodigoAtual(antigo));
}
