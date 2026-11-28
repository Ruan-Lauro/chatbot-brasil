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

    // ---- Números dos motivos citados no texto (negócio) ----

    private const string Motivos =
        "Empregos crescendo 3,0% ao ano em PI, mais que a média do Brasil (1,6% ao ano). " +
        "Em Picos (PI) há 4.335 habitantes para cada emprego formal no setor; no Brasil, 756. " +
        "O PIB por habitante em Picos (PI) é de R$ 28.491 por ano (2023).";

    [Theory]
    [InlineData("Depende. O setor em Picos está crescendo e o poder de compra é menor.", 0)]
    [InlineData("Depende. Os empregos crescem 3,0% ao ano no Piauí.", 1)]
    [InlineData("Depende. Há 4.335 habitantes por emprego, contra 756 no Brasil.", 2)]
    [InlineData("Depende. Cresce 3,0% ao ano e 3,0% de novo.", 1)]          // o mesmo número conta uma vez
    [InlineData("Depende. O PIB por habitante de 2023 é baixo.", 0)]         // ano não conta como número citado
    public void Conta_os_numeros_dos_motivos_citados_no_texto(string texto, int esperado) =>
        Assert.Equal(esperado, ValidadorNumeros.NumerosCitados(texto, Motivos));

    [Fact]
    public void Numeros_disponiveis_nos_motivos_ignoram_anos_e_contagens() =>
        Assert.Equal(5, ValidadorNumeros.NumerosCitaveis(Motivos)); // 3,0 · 1,6 · 4.335 · 756 · 28.491
}
