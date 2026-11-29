using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class PedidoDeRankingTests
{
    [Theory]
    [InlineData("Quais cidades do Nordeste oferecem mais oportunidades de emprego formal na área de TI?")]
    [InlineData("Que cidades de Minas mais contratam enfermeiro?")]
    [InlineData("Em quais cidades tem mais vaga de motorista?")]
    [InlineData("Quais as melhores cidades para abrir uma padaria no Piauí?")]
    [InlineData("Onde tem mais emprego de eletricista no Sul?")]
    public void Reconhece_pedido_de_ranking_de_cidades(string pergunta) => Assert.True(PedidoDeRanking.Pede(pergunta));

    [Theory]
    [InlineData("Vale a pena ser enfermeiro em Picos?")]
    [InlineData("Compare Picos e Teresina")]
    [InlineData("Como está o mercado de TI no Nordeste?")]
    public void Pergunta_comum_nao_e_ranking(string pergunta) => Assert.False(PedidoDeRanking.Pede(pergunta));
}
