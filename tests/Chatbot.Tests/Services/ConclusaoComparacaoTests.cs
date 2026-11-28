using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class ConclusaoComparacaoTests
{
    [Theory]
    [InlineData(1, 3, "Teresina (PI) parece melhor que Picos (PI)")]
    [InlineData(3, 1, "Picos (PI) parece melhor que Teresina (PI)")]
    [InlineData(2, 1, "Picos (PI) está um pouco à frente de Teresina (PI)")]
    [InlineData(1, 1, "Picos (PI) e Teresina (PI) estão parecidos")]
    public void Decide_pelos_pontos_do_veredito(int pontosA, int pontosB, string esperado) =>
        Assert.Equal(esperado, ConclusaoComparacao.Decidir("Picos (PI)", pontosA, "Teresina (PI)", pontosB).Frase);

    [Fact]
    public void Vencedor_e_quem_tem_mais_pontos() =>
        Assert.Equal("Teresina (PI)", ConclusaoComparacao.Decidir("Picos (PI)", 1, "Teresina (PI)", 3).Vencedor);

    [Fact]
    public void Empate_nao_tem_vencedor() => Assert.Null(ConclusaoComparacao.Decidir("A", 1, "B", 1).Vencedor);
}
