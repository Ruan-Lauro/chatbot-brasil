using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Chatbot.Tests.Apoio;
using NSubstitute;

namespace Chatbot.Tests.Services;

public class EmpregoOcupacaoServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    private readonly IRepositorioReferencia _repositorio = Substitute.For<IRepositorioReferencia>();
    private readonly IFonteEmprego _emprego = Substitute.For<IFonteEmprego>();
    private readonly IFonteDemografia _demografia = Substitute.For<IFonteDemografia>();

    public EmpregoOcupacaoServiceTests()
    {
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);
        _repositorio.ObterOcupacaoAsync("3222", Arg.Any<CancellationToken>())
            .Returns(new Ocupacao("3222", "Técnicos e auxiliares de enfermagem"));
        _demografia.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<SerieTemporal>.Sucesso(
                new SerieTemporal("População estimada", "pessoas", [new PontoSerie(2025, 567730)]), "IBGE", Agora));
        _emprego.ObterSerieTotalAsync(JuizDeFora, Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<SerieEmprego>.Sucesso(Emprego((2020, 150000, 2500), (2025, 200000, 3000)), "RAIS", Agora));
    }

    private static SerieEmprego Emprego(params (int ano, decimal vinculos, decimal salario)[] pontos) =>
        new(new SerieTemporal("Empregos formais", "vínculos", pontos.Select(p => new PontoSerie(p.ano, p.vinculos))),
            new SerieTemporal("Salário médio mensal", "R$", pontos.Select(p => new PontoSerie(p.ano, p.salario))));

    private EmpregoOcupacaoService Criar() => new(_repositorio, _emprego, _demografia);

    [Fact]
    public async Task Monta_series_e_indicadores_do_periodo_pedido()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora, Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<SerieEmprego>.Sucesso(
                Emprego((2018, 1, 1), (2020, 4000, 2000), (2025, 5000, 3300)), "RAIS", Agora));

        var resposta = (await Criar().ObterAsync("3222", new EmpregoQuery { Municipio = "3136702", Anos = 5 })).Valor!;

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal("Juiz de Fora", resposta.Municipio.Nome);
        Assert.Equal("3222", resposta.Ocupacao.CboFamilia);
        // recorte de 5 anos: 2018 fica de fora
        Assert.All(resposta.Series, s => Assert.DoesNotContain(s.Pontos, p => p.Ano == 2018));

        var indicadores = resposta.Indicadores.ToDictionary(i => i.Codigo);
        Assert.Equal(5000, indicadores["empregos_formais"].Valor);
        Assert.Equal(4.6m, indicadores["crescimento_anual_emprego"].Valor); // (5000/4000)^(1/5)-1 = 4,56%
        Assert.Equal(3300, indicadores["salario_medio"].Valor);
        Assert.Equal(110.0m, indicadores["salario_vs_media_cidade"].Valor); // 3300 / 3000
        Assert.Equal(2.5m, indicadores["participacao_emprego_cidade"].Valor); // 5000 / 200000
        Assert.Contains(resposta.Fontes, f => f.Nome == "RAIS");
        Assert.Contains(resposta.Avisos, a => a.Contains("formais"));
    }

    [Fact]
    public async Task Sem_dados_da_ocupacao_responde_com_sugestao_e_nao_com_erro()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.SemDado("Sem vínculos formais", "RAIS", Agora));

        var resultado = await Criar().ObterAsync("3222", new EmpregoQuery { Municipio = "3136702" });

        Assert.Equal(StatusServico.Ok, resultado.Status);
        var resposta = resultado.Valor!;
        Assert.False(resposta.DadosSuficientes);
        Assert.NotNull(resposta.Sugestao);
        Assert.Equal("Sem vínculos formais", resposta.Sugestao.Motivo);
        Assert.NotEmpty(resposta.Sugestao.DadosDisponiveis);
        Assert.Contains("[ocupação]", resposta.Sugestao.ModeloPergunta);
    }

    [Fact]
    public async Task Fonte_fora_do_ar_vira_indisponivel()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Erro("fora do ar", "RAIS", Agora));

        var resultado = await Criar().ObterAsync("3222", new EmpregoQuery { Municipio = "3136702" });

        Assert.Equal(StatusServico.Indisponivel, resultado.Status);
    }

    [Theory]
    [InlineData("9999", "3136702")]
    [InlineData("3222", "9999999")]
    public async Task Ocupacao_ou_municipio_inexistente_e_NaoEncontrado(string cbo, string municipio)
    {
        var resultado = await Criar().ObterAsync(cbo, new EmpregoQuery { Municipio = municipio });

        Assert.Equal(StatusServico.NaoEncontrado, resultado.Status);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Mensagem));
    }
}
