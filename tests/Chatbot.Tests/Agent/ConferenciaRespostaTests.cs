using Chatbot.Api.Agent.Avaliacao;
using Chatbot.Api.DTOs.Responses;

namespace Chatbot.Tests.Agent;

public class ConferenciaRespostaTests
{
    private static readonly CasoAvaliacao Caso = new("Vale a pena ser técnico de enfermagem em Juiz de Fora?", "carreira",
        CboFamilia: "3222", NivelLocal: "municipio", Local: "Juiz de Fora (MG)");

    private static ChatResponse Resposta(string texto = "Sim, parece uma boa aposta. O emprego cresce 4,9% ao ano.",
        string cbo = "3222", string local = "Juiz de Fora (MG)", string nivel = "verde", bool ia = true, bool dados = true) => new(
        texto, dados,
        new EntendimentoDto("carreira", "Técnicos de enfermagem", cbo, "Juiz de Fora", "3136702", 5, local, "municipio", null, null),
        dados ? new VereditoDto(nivel, "Boa aposta", 3, "alta", ["Empregos crescendo 4,9% ao ano."]) : null,
        [], [], [], null, ia, ia ? "Ollama/qwen3.5:4b" : null);

    [Fact]
    public void Resposta_certa_nao_tem_falhas() => Assert.Empty(ConferenciaResposta.Conferir(Caso, Resposta()));

    [Fact]
    public void Profissao_errada_e_falha()
    {
        var falhas = ConferenciaResposta.Conferir(Caso, Resposta(cbo: "3413"));

        Assert.Contains(falhas, f => f.Contains("CBO 3413") && f.Contains("3222"));
    }

    [Fact]
    public void Lugar_errado_e_falha() =>
        Assert.Contains(ConferenciaResposta.Conferir(Caso, Resposta(local: "MG")), f => f.Contains("lugar"));

    [Fact]
    public void Texto_que_nao_veio_da_IA_e_falha() =>
        Assert.Contains(ConferenciaResposta.Conferir(Caso, Resposta(ia: false)), f => f.Contains("texto padrão"));

    [Theory]
    [InlineData("amarelo", "Sim, parece uma boa aposta.")]
    [InlineData("verde", "Depende. O emprego cresce.")]
    [InlineData("vermelho", "O mercado parece favorável.")]
    public void Abertura_que_contradiz_o_veredito_e_falha(string nivel, string texto) =>
        Assert.Contains(ConferenciaResposta.Conferir(Caso, Resposta(texto, nivel: nivel)), f => f.Contains("abertura"));

    [Theory]
    [InlineData("amarelo", "Depende. O emprego cresce.")]
    [InlineData("vermelho", "Exige cuidado: o emprego cai.")]
    [InlineData("vermelho", "O mercado exige cuidado.")]
    [InlineData("verde", "O mercado parece favorável.")]
    public void Abertura_coerente_passa(string nivel, string texto) =>
        Assert.Empty(ConferenciaResposta.Conferir(Caso, Resposta(texto, nivel: nivel)));

    [Fact]
    public void Caso_sem_dados_espera_dados_insuficientes()
    {
        var caso = new CasoAvaliacao("Vale a pena ser astronauta em Picos?", "carreira", DadosSuficientes: false);

        Assert.Empty(ConferenciaResposta.Conferir(caso, Resposta("Não encontrei a profissão.", ia: false, dados: false)));
        Assert.Contains(ConferenciaResposta.Conferir(caso, Resposta()), f => f.Contains("dados suficientes"));
    }

    [Fact]
    public void Relatorio_resume_acertos_e_lista_as_falhas()
    {
        var resultados = new[]
        {
            new ResultadoCaso(Caso, Resposta(), null, [], TimeSpan.FromSeconds(40)),
            new ResultadoCaso(Caso with { Pergunta = "Eletricista em Curitiba ganha bem?" }, null, "IA fora do ar", ["erro: IA fora do ar"], TimeSpan.FromSeconds(2)),
        };

        var relatorio = ConferenciaResposta.Relatorio(resultados, "Ollama/qwen3.5:4b", new DateTimeOffset(2026, 11, 28, 15, 0, 0, TimeSpan.Zero));

        Assert.Contains("**1 de 2** perguntas sem falhas (50%)", relatorio);
        Assert.Contains("Eletricista em Curitiba ganha bem?", relatorio);
        Assert.Contains("IA fora do ar", relatorio);
        Assert.Contains("Ollama/qwen3.5:4b", relatorio);
    }
}
