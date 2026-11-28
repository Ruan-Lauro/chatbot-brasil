using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class NomesDeNegocioTests
{
    [Theory]
    [InlineData("farmácia", "47717")]
    [InlineData("drogaria", "47717")]
    [InlineData("academia", "93131")]
    [InlineData("pet shop", "47890")]
    [InlineData("oficina mecânica", "45200")]
    [InlineData("salão de beleza", "96025")]
    [InlineData("barbearia", "96025")]
    [InlineData("hamburgueria", "56112")]
    [InlineData("uma loja de roupas", "47814")]
    [InlineData("Ótica", "47741")]
    [InlineData("loja de material de construção", "47440")]
    [InlineData("posto de gasolina", "47318")]
    [InlineData("pousada", "55108")]
    [InlineData("escritório de advocacia", "69117")]
    [InlineData("empresa de software", "62015")]
    [InlineData("empresa de construção de software", "62015")] // caso real (Picos)
    [InlineData("abrir uma empresa de construir software", "62015")]
    [InlineData("fábrica de software", "62015")]
    public void Nome_popular_vira_a_classe_CNAE(string nome, string classe) =>
        Assert.Equal(classe, NomesDeNegocio.Classe(nome));

    [Theory]
    [InlineData("fabricação de cerveja")]
    [InlineData("")]
    public void Nome_sem_apelido_cadastrado_devolve_nulo(string nome) => Assert.Null(NomesDeNegocio.Classe(nome));

    [Fact]
    public void O_nome_mais_especifico_ganha()
    {
        // "clínica veterinária" não pode cair em "clínica" (médica)
        Assert.Equal("75001", NomesDeNegocio.Classe("clínica veterinária"));
        Assert.Equal("86305", NomesDeNegocio.Classe("clínica odontológica"));
    }

    [Fact]
    public void Todas_as_classes_tem_5_digitos() =>
        Assert.All(NomesDeNegocio.Todos.Values, c => Assert.True(Setor.ClasseValida(c), c));
}
