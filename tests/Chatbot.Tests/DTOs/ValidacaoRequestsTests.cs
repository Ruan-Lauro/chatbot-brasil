using System.ComponentModel.DataAnnotations;
using Chatbot.Api.DTOs.Requests;

namespace Chatbot.Tests.DTOs;

public class ValidacaoRequestsTests
{
    private static List<ValidationResult> Validar(object dto)
    {
        var erros = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), erros, validateAllProperties: true);
        return erros;
    }

    [Theory]
    [InlineData("juiz de fora")]
    [InlineData("BH")]
    public void Busca_valida(string termo)
    {
        Assert.Empty(Validar(new BuscaQuery { Busca = termo }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    public void Busca_precisa_de_pelo_menos_2_caracteres(string termo)
    {
        Assert.NotEmpty(Validar(new BuscaQuery { Busca = termo }));
    }

    [Fact]
    public void Busca_tem_limite_de_tamanho()
    {
        Assert.NotEmpty(Validar(new BuscaQuery { Busca = new string('x', 101) }));
    }

    [Fact]
    public void Consulta_de_emprego_valida()
    {
        Assert.Empty(Validar(new EmpregoQuery { Municipio = "3136702", Anos = 5 }));
    }

    [Theory]
    [InlineData("313670")]
    [InlineData("juiz de fora")]
    [InlineData("")]
    public void Consulta_de_emprego_exige_codigo_IBGE_de_7_digitos(string municipio)
    {
        Assert.NotEmpty(Validar(new EmpregoQuery { Municipio = municipio, Anos = 5 }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void Consulta_de_emprego_aceita_de_2_a_15_anos(int anos)
    {
        Assert.NotEmpty(Validar(new EmpregoQuery { Municipio = "3136702", Anos = anos }));
    }

    [Fact]
    public void Anos_padrao_e_5()
    {
        Assert.Equal(5, new EmpregoQuery().Anos);
    }

    // ---- Análise: cidade, estado, região ou Brasil ----

    [Fact]
    public void Analise_sem_local_e_valida_e_vale_para_o_Brasil()
    {
        Assert.Empty(Validar(new AnaliseQuery()));
    }

    [Theory]
    [InlineData("3136702", null, null)]
    [InlineData(null, "PI", null)]
    [InlineData(null, null, "nordeste")]
    public void Analise_aceita_um_local(string? municipio, string? uf, string? regiao)
    {
        Assert.Empty(Validar(new AnaliseQuery { Municipio = municipio, Uf = uf, Regiao = regiao }));
    }

    [Fact]
    public void Analise_nao_aceita_dois_locais_ao_mesmo_tempo()
    {
        Assert.NotEmpty(Validar(new AnaliseQuery { Municipio = "3136702", Uf = "MG" }));
    }

    [Theory]
    [InlineData("31")]
    [InlineData("juiz de fora")]
    public void Analise_exige_codigo_IBGE_de_7_digitos_no_municipio(string municipio)
    {
        Assert.NotEmpty(Validar(new AnaliseQuery { Municipio = municipio }));
    }
}
