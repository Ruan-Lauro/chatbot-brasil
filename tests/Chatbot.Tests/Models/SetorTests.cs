using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class SetorTests
{
    [Fact]
    public void Classe_CNAE_tem_5_digitos()
    {
        Assert.True(Setor.ClasseValida("47211"));
        Assert.False(Setor.ClasseValida("4721"));
        Assert.False(Setor.ClasseValida("4721-1"));
        Assert.Throws<ArgumentException>(() => new Setor("472", "Padaria", "G"));
    }

    [Theory]
    [InlineData("G", true)]   // comércio
    [InlineData("I", true)]   // alimentação e hospedagem
    [InlineData("S", true)]   // cabeleireiros e outros serviços pessoais
    [InlineData("Q", true)]   // saúde
    [InlineData("C", false)]  // indústria: vende para fora da cidade
    [InlineData("A", false)]  // agropecuária
    [InlineData("J", false)]  // informação e comunicação
    public void Setores_que_vendem_para_quem_mora_no_lugar(string secao, bool esperado) =>
        Assert.Equal(esperado, new Setor("47211", "Teste", secao).AtendeMoradores);

    [Fact]
    public void Empresa_usa_os_5_primeiros_digitos_da_subclasse_como_classe()
    {
        var empresa = new Empresa("00000000000191", "BANCO DO BRASIL SA", "DIRECAO GERAL", "ATIVA",
            "6422100", "Bancos múltiplos, com carteira comercial", "5300108", "BRASILIA", "DF", "DEMAIS",
            new DateOnly(1966, 8, 1), Matriz: true);

        Assert.Equal("64221", empresa.CnaeClasse);
        Assert.True(empresa.Ativa);
    }

    [Fact]
    public void Subclasse_com_6_digitos_ganha_o_zero_da_esquerda() =>
        Assert.Equal("0111301", Empresa.SubclasseCnae(111301));
}
