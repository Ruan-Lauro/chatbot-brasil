using Chatbot.Api.Agent;

namespace Chatbot.Tests.Agent;

public class ValidadorNumerosTests
{
    private const string Fatos = """
        Empregos crescendo 4,9% ao ano em Juiz de Fora (MG) (abaixo do Brasil: 5,3%).
        Salário 12,6% acima da média da cidade (R$ 3.448,52).
        Empregos formais em 2025: 5.958. Período 2020–2025.
        """;

    [Fact]
    public void Texto_que_so_usa_numeros_dos_fatos_e_valido()
    {
        const string texto = "Em Juiz de Fora o emprego cresce 4,9% ao ano, e o salário médio é R$ 3.448,52, "
                           + "12,6% acima da média. São 5.958 vagas formais (2025).";

        Assert.Empty(ValidadorNumeros.NumerosNaoAutorizados(texto, Fatos));
    }

    [Fact]
    public void Numero_inventado_e_apontado()
    {
        const string texto = "O emprego cresce 4,9% ao ano e deve chegar a 8.000 vagas, com salário de R$ 4.200.";

        var invalidos = ValidadorNumeros.NumerosNaoAutorizados(texto, Fatos);

        Assert.Equal(["8.000", "4.200"], invalidos);
    }

    [Theory]
    [InlineData("cerca de R$ 3.449 por mês")]   // arredondou para inteiro
    [InlineData("perto de 5% ao ano")]          // arredondou 4,9
    [InlineData("salário de R$ 3448,52")]       // sem separador de milhar
    [InlineData("cresce 4.9% ao ano")]          // ponto decimal
    public void Arredondamentos_e_formatos_do_mesmo_numero_sao_aceitos(string texto)
    {
        Assert.Empty(ValidadorNumeros.NumerosNaoAutorizados(texto, Fatos));
    }

    [Fact]
    public void Numeros_pequenos_de_contagem_sao_aceitos()
    {
        Assert.Empty(ValidadorNumeros.NumerosNaoAutorizados("Há 3 pontos a favor e 1 contra.", Fatos));
    }

    [Theory]
    [InlineData("3.448,52", 3448.52)]
    [InlineData("5.958", 5958)]
    [InlineData("4,9", 4.9)]
    [InlineData("4.9", 4.9)]
    [InlineData("12", 12)]
    [InlineData("1.234.567", 1234567)]
    public void Entende_numeros_no_formato_brasileiro_e_no_americano(string texto, double esperado)
    {
        Assert.Equal((decimal)esperado, ValidadorNumeros.Converter(texto));
    }
}
