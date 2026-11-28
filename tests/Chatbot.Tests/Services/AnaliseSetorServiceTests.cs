using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Chatbot.Api.Services.Analise;
using NSubstitute;

namespace Chatbot.Tests.Services;

public class AnaliseSetorServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");
    private static readonly Setor Padaria = new("47211", "Comércio varejista de produtos de padaria", "G");

    private readonly IRepositorioReferencia _repositorio = Substitute.For<IRepositorioReferencia>();
    private readonly IFonteEmprego _emprego = Substitute.For<IFonteEmprego>();
    private readonly IFonteDemografia _demografia = Substitute.For<IFonteDemografia>();
    private readonly IFonteRenda _renda = Substitute.For<IFonteRenda>();

    public AnaliseSetorServiceTests()
    {
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);
        _repositorio.ObterSetorAsync("47211", Arg.Any<CancellationToken>()).Returns(Padaria);
        Setor(JuizDeFora, Emprego(1800, 2000));
        Setor(JuizDeFora.Estado, Emprego(28000, 30000));
        Setor(Localidade.Brasil, Emprego(900000, 1000000));
        Total(JuizDeFora, Emprego(140000, 150000));
        Total(JuizDeFora.Estado, Emprego(4500000, 5000000));
        Total(Localidade.Brasil, Emprego(55000000, 60000000));
        Serie(_demografia, JuizDeFora, 2025, 580000);
        Serie(_demografia, Localidade.Brasil, 2025, 213000000);
        _renda.ObterPibAsync(Arg.Is<Localidade>(l => l.Codigo == "3136702"), Arg.Any<CancellationToken>())
            .Returns(Sucesso(new SerieTemporal("PIB", "R$", [new PontoSerie(2023, 23_000_000_000m)])));
        _renda.ObterPibAsync(Localidade.Brasil, Arg.Any<CancellationToken>())
            .Returns(Sucesso(new SerieTemporal("PIB", "R$", [new PontoSerie(2023, 10_900_000_000_000m)])));
    }

    private static SerieEmprego Emprego(decimal v2020, decimal v2025) =>
        new(new SerieTemporal("Empregos formais", "vínculos",
                [new PontoSerie(2020, v2020), new PontoSerie(2022, (v2020 + v2025) / 2), new PontoSerie(2025, v2025)]),
            new SerieTemporal("Salário médio mensal", "R$",
                [new PontoSerie(2020, 1800), new PontoSerie(2022, 1900), new PontoSerie(2025, 2100)]));

    private static ResultadoFonte<T> Sucesso<T>(T dados) => ResultadoFonte<T>.Sucesso(dados, "fonte", Agora);

    private void Setor(Localidade local, SerieEmprego serie) =>
        _emprego.ObterSerieSetorAsync("47211", local, Arg.Any<CancellationToken>()).Returns(Sucesso(serie));

    private void Total(Localidade local, SerieEmprego serie) =>
        _emprego.ObterSerieTotalAsync(local, Arg.Any<CancellationToken>()).Returns(Sucesso(serie));

    private static void Serie(IFonteDemografia fonte, Localidade local, int ano, decimal valor) =>
        fonte.ObterPopulacaoAsync(local, Arg.Any<CancellationToken>())
            .Returns(Sucesso(new SerieTemporal("População", "pessoas", [new PontoSerie(ano, valor)])));

    private AnaliseSetorService Criar() =>
        new(_repositorio, _emprego, _demografia, _renda, new AvaliadorSetor(new RegrasSetor()));

    private static AnaliseQuery NaCidade => new() { Municipio = "3136702", Anos = 5 };

    [Fact]
    public async Task Junta_emprego_populacao_e_renda_e_devolve_veredito()
    {
        var resposta = (await Criar().ObterAsync("47211", NaCidade)).Valor!;

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal("47211", resposta.Setor.CnaeClasse);
        Assert.Equal("municipio", resposta.Local.Nivel);
        Assert.Contains(resposta.Indicadores, i => i.Codigo == "habitantes_por_emprego" && i.Status == "ok");
        Assert.Contains(resposta.Indicadores, i => i.Codigo == "pib_per_capita" && i.Status == "ok");
        Assert.Contains(resposta.Series, s => s.Nome == "Empregos formais");
        Assert.Equal(3, resposta.Fontes.Count); // RAIS, população e PIB
        Assert.Contains(resposta.Avisos, a => a.Contains("não é recomendação de investimento"));
    }

    [Fact]
    public async Task Setor_que_nao_existe_e_404()
    {
        var resultado = await Criar().ObterAsync("99999", NaCidade);

        Assert.Equal(StatusServico.NaoEncontrado, resultado.Status);
        Assert.Contains("99999", resultado.Mensagem);
    }

    [Fact]
    public async Task Sem_empregos_no_setor_responde_200_com_sugestao()
    {
        _emprego.ObterSerieSetorAsync("47211", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.SemDado("A RAIS não registra empregos formais nesse setor.", "RAIS", Agora));

        var resposta = (await Criar().ObterAsync("47211", NaCidade)).Valor!;

        Assert.False(resposta.DadosSuficientes);
        Assert.NotNull(resposta.Sugestao);
        Assert.Null(resposta.Veredito);
    }

    [Fact]
    public async Task Fonte_fora_do_ar_sem_cache_e_503()
    {
        _emprego.ObterSerieSetorAsync("47211", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Erro("DataViva fora do ar.", "RAIS", Agora));

        Assert.Equal(StatusServico.Indisponivel, (await Criar().ObterAsync("47211", NaCidade)).Status);
    }

    [Fact]
    public async Task Industria_nao_busca_populacao_nem_PIB()
    {
        _repositorio.ObterSetorAsync("10911", Arg.Any<CancellationToken>())
            .Returns(new Setor("10911", "Fabricação de produtos de panificação", "C"));
        _emprego.ObterSerieSetorAsync("10911", Arg.Any<Localidade>(), Arg.Any<CancellationToken>())
            .Returns(Sucesso(Emprego(400, 500)));

        var resposta = (await Criar().ObterAsync("10911", NaCidade)).Valor!;

        Assert.True(resposta.DadosSuficientes);
        await _demografia.DidNotReceive().ObterPopulacaoAsync(Arg.Any<Localidade>(), Arg.Any<CancellationToken>());
        await _renda.DidNotReceive().ObterPibAsync(Arg.Any<Localidade>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sem_lugar_analisa_o_Brasil()
    {
        var resposta = (await Criar().ObterAsync("47211", new AnaliseQuery())).Valor!;

        Assert.Equal("brasil", resposta.Local.Nivel);
        Assert.True(resposta.DadosSuficientes);
    }
}
