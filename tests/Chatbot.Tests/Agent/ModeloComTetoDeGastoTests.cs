using Chatbot.Api.Agent;
using Chatbot.Api.Data;
using Chatbot.Tests.Apoio;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Chatbot.Tests.Agent;

public class ModeloComTetoDeGastoTests
{
    private static readonly PedidoModelo Pedido = new("sistema", [new MensagemModelo("user", "oi")]);
    private readonly IModeloLinguagem _interno = Substitute.For<IModeloLinguagem>();
    private readonly AppDbContext _db = BancoDeTeste.Criar();

    private ModeloComTetoDeGasto Criar(decimal teto = 1m, string nome = "Anthropic/claude-opus-5-5")
    {
        _interno.Nome.Returns(nome);
        _interno.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo("ok", 100_000, 10_000, TimeSpan.FromSeconds(1)));
        return new ModeloComTetoDeGasto(_interno, new RegistroUsoIaBanco(_db), teto, RelogioFixo.Padrao());
    }

    [Fact]
    public async Task Registra_tokens_e_custo_de_cada_chamada()
    {
        var modelo = Criar();

        await modelo.GerarAsync(Pedido);
        await modelo.GerarAsync(Pedido);

        var uso = Assert.Single(_db.UsosIa);
        Assert.Equal(2, uso.Chamadas);
        Assert.Equal(200_000, uso.TokensEntrada);
        Assert.Equal(20_000, uso.TokensSaida);
        Assert.Equal(1.2m, uso.CustoUsd); // 2 × (0,1 M × US$ 4 + 0,01 M × US$ 20)
        Assert.Equal(new DateOnly(2026, 11, 26), uso.Dia);
    }

    [Fact]
    public async Task Acima_do_teto_nao_chama_a_IA()
    {
        var modelo = Criar(teto: 1m);
        await modelo.GerarAsync(Pedido); // US$ 0,60
        await modelo.GerarAsync(Pedido); // US$ 1,20: passou do teto

        await Assert.ThrowsAsync<TetoDeGastoAtingidoException>(() => modelo.GerarAsync(Pedido));
        await _interno.Received(2).GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IA_local_nao_tem_custo_e_nunca_bate_no_teto()
    {
        var modelo = Criar(teto: 0.01m, nome: "Ollama/qwen3.5:4b");

        for (var i = 0; i < 5; i++) await modelo.GerarAsync(Pedido);

        Assert.Equal(0m, Assert.Single(_db.UsosIa).CustoUsd);
    }

    [Fact]
    public async Task Chamada_que_falha_nao_e_registrada()
    {
        var modelo = Criar();
        _interno.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>()).ThrowsAsync(new ModeloIndisponivelException("fora"));

        await Assert.ThrowsAsync<ModeloIndisponivelException>(() => modelo.GerarAsync(Pedido));
        Assert.Empty(_db.UsosIa);
    }

    [Theory]
    [InlineData("Anthropic/claude-opus-5-5", 4, 20)]
    [InlineData("Anthropic/claude-sonnet-5-5", 2, 10)]
    [InlineData("Anthropic/claude-haiku-5-5", 0.10, 0.50)]
    [InlineData("Ollama/qwen3.5:4b", 0, 0)]
    [InlineData("Anthropic/modelo-desconhecido", 4, 20)] // na dúvida, o preço mais alto da tabela
    public void Preco_por_milhao_de_tokens(string modelo, decimal entrada, decimal saida) =>
        Assert.Equal((entrada, saida), PrecosIa.PorMilhao(modelo));
}
