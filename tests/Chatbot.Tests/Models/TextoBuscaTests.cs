using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class TextoBuscaTests
{
    [Theory]
    [InlineData("Técnico de Enfermagem", "tecnico de enfermagem")]
    [InlineData("  SÃO   Paulo ", "sao paulo")]
    [InlineData("Juiz de Fora", "juiz de fora")]
    [InlineData("Ação-Çaí", "acao-cai")]
    [InlineData("", "")]
    public void Normaliza_tirando_acentos_maiusculas_e_espacos_extras(string entrada, string esperado)
    {
        Assert.Equal(esperado, TextoBusca.Normalizar(entrada));
    }

    [Fact]
    public void Separa_em_palavras_ignorando_palavras_curtas_de_ligacao()
    {
        Assert.Equal(["tecnico", "enfermagem"], TextoBusca.Termos("Técnico de enfermagem"));
    }

    [Fact]
    public void Termos_de_texto_vazio_e_lista_vazia()
    {
        Assert.Empty(TextoBusca.Termos("   "));
    }
}
