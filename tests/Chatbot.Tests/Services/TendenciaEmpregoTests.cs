using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class TendenciaEmpregoTests
{
    [Theory]
    [InlineData(0.0161, 0.0158, "igual à média do Brasil (1,6% ao ano)")]  // iguais depois de arredondar
    [InlineData(0.05, 0.02, "mais que a média do Brasil (2,0% ao ano)")]
    [InlineData(0.01, 0.02, "menos que a média do Brasil (2,0% ao ano)")]
    [InlineData(0.01, -0.02, "enquanto no Brasil diminuem 2,0% ao ano")]
    public void Compara_com_o_Brasil_por_extenso(double local, double brasil, string esperado) =>
        Assert.Contains(esperado, TendenciaEmprego.CompararComBrasil((decimal)local, (decimal)brasil));
}
