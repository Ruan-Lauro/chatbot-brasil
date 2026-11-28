using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Chatbot.Api.Services.Analise;
using NSubstitute;

namespace Chatbot.Tests.Services;

public class AnaliseCarreiraServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");

    private readonly IRepositorioReferencia _repositorio = Substitute.For<IRepositorioReferencia>();
    private readonly IFonteEmprego _emprego = Substitute.For<IFonteEmprego>();
    private readonly IFonteInflacao _inflacao = Substitute.For<IFonteInflacao>();
    private readonly IFonteEducacao _educacao = Substitute.For<IFonteEducacao>();

    public AnaliseCarreiraServiceTests()
    {
        _repositorio.ObterMunicipioAsync("3136702", Arg.Any<CancellationToken>()).Returns(JuizDeFora);
        _repositorio.ObterOcupacaoAsync("3222", Arg.Any<CancellationToken>())
            .Returns(new Ocupacao("3222", "Técnicos e auxiliares de enfermagem"));

        RespondeEmprego(JuizDeFora, Emprego(4000, 5000, 2800, 3300));
        RespondeEmprego(JuizDeFora.Estado, Emprego(90000, 100000, 2600, 3000));
        RespondeEmprego(Localidade.Brasil, Emprego(900000, 1000000, 2700, 3100));
        RespondeTotal(JuizDeFora, Emprego(140000, 150000, 2400, 2700));
        RespondeTotal(JuizDeFora.Estado, Emprego(4500000, 5000000, 2500, 2900));
        RespondeTotal(Localidade.Brasil, Emprego(55000000, 60000000, 3000, 3500));
        _inflacao.ObterIpcaAnualAsync(Arg.Any<CancellationToken>()).Returns(ResultadoFonte<SerieTemporal>.Sucesso(
            new SerieTemporal("IPCA", "índice", [new PontoSerie(2020, 5000), new PontoSerie(2025, 6200)]), "IPCA", Agora));
    }

    /// <summary>Três anos (com um ponto intermediário), o mínimo para a confiança não cair para baixa.</summary>
    private static SerieEmprego Emprego(decimal vinc2020, decimal vinc2025, decimal sal2020, decimal sal2025) =>
        new(new SerieTemporal("Empregos formais", "vínculos",
                [new PontoSerie(2020, vinc2020), new PontoSerie(2022, (vinc2020 + vinc2025) / 2), new PontoSerie(2025, vinc2025)]),
            new SerieTemporal("Salário médio mensal", "R$",
                [new PontoSerie(2020, sal2020), new PontoSerie(2022, (sal2020 + sal2025) / 2), new PontoSerie(2025, sal2025)]));

    private void RespondeEmprego(Localidade local, SerieEmprego serie) =>
        _emprego.ObterSerieOcupacaoAsync("3222", local, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Sucesso(serie, "RAIS", Agora));

    private void RespondeTotal(Localidade local, SerieEmprego serie) =>
        _emprego.ObterSerieTotalAsync(local, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Sucesso(serie, "RAIS", Agora));

    private AnaliseCarreiraService Criar() =>
        new(_repositorio, _emprego, _inflacao, new AvaliadorCarreira(new RegrasCarreira()), _educacao);

    private static AnaliseQuery Query => new() { Municipio = "3136702", Anos = 5 };

    [Fact]
    public async Task Junta_cidade_estado_Brasil_e_inflacao_e_devolve_veredito()
    {
        var resposta = (await Criar().ObterAsync("3222", Query)).Valor!;

        Assert.True(resposta.DadosSuficientes);
        Assert.NotNull(resposta.Veredito);
        Assert.Contains(resposta.Veredito.Nivel, new[] { "verde", "amarelo", "vermelho" });
        Assert.NotEmpty(resposta.Veredito.Motivos);
        Assert.Contains(resposta.Indicadores, i => i.Codigo == "quociente_locacional" && i.Status == "ok");
        Assert.Contains(resposta.Fontes, f => f.Nome == "IPCA");
        Assert.Contains(resposta.Series, s => s.Nome.Contains("R$ de 2025"));
    }

    [Fact]
    public async Task Ano_inicial_citado_recorta_a_serie_e_avisa_ate_quando_vao_os_dados()
    {
        var resposta = (await Criar().ObterAsync("3222", new AnaliseQuery { Municipio = "3136702", Desde = 2022, Ate = 2026 })).Valor!;

        Assert.Equal(2022, resposta.Series[0].Pontos[0].Ano);
        Assert.Equal("2022–2025", resposta.Fontes[0].Periodo);
        Assert.Contains(resposta.Avisos, a => a.Contains("os dados mais recentes da RAIS são de 2025"));
    }

    [Fact]
    public async Task Saldo_do_CAGED_entra_nos_indicadores_e_nas_fontes()
    {
        var momento = Substitute.For<IFonteMomento>();
        momento.ObterOcupacaoAsync("3222", Arg.Is<Localidade>(l => l.Codigo == "3136702"), Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<MomentoEmprego>.Sucesso(new MomentoEmprego(202510, 202609, 900, 700), "Novo CAGED", Agora));
        momento.ObterOcupacaoAsync("3222", Arg.Is<Localidade>(l => l.Codigo != "3136702"), Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<MomentoEmprego>.SemDado("sem", "Novo CAGED", Agora));
        var servico = new AnaliseCarreiraService(_repositorio, _emprego, _inflacao, new AvaliadorCarreira(new RegrasCarreira()), _educacao, momento);

        var resposta = (await servico.ObterAsync("3222", Query)).Valor!;

        Assert.Equal(200, resposta.Indicadores.Single(i => i.Codigo == "saldo_12_meses").Valor);
        Assert.Contains(resposta.Fontes, f => f.Nome == "Novo CAGED" && f.Periodo == "out/2025 a set/2026");
    }

    [Fact]
    public async Task Formacao_do_INEP_entra_no_veredito_e_nas_fontes()
    {
        _educacao.ObterFormacaoAsync("3222", Arg.Is<Localidade>(l => l.Codigo == "3136702"), Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<DadosFormacao>.Sucesso(new DadosFormacao(2024, ["Enfermagem"], 4000, 50000, [], 10),
                "Censo da Educação Superior 2024 (INEP)", Agora));

        var resposta = (await Criar().ObterAsync("3222", Query)).Valor!;

        Assert.Contains(resposta.Indicadores, i => i.Codigo == "formados_por_100_empregos" && i.Status == "ok");
        Assert.Contains(resposta.Fontes, f => f.Nome.Contains("INEP"));
    }

    [Fact]
    public async Task Fonte_do_estado_fora_do_ar_nao_impede_a_analise()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora.Estado, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Erro("fora do ar", "RAIS", Agora));

        var resultado = await Criar().ObterAsync("3222", Query);

        Assert.Equal(StatusServico.Ok, resultado.Status);
        Assert.NotNull(resultado.Valor!.Veredito);
    }

    [Fact]
    public async Task Inflacao_fora_do_ar_reduz_a_confianca_mas_responde()
    {
        _inflacao.ObterIpcaAnualAsync(Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieTemporal>.Erro("fora do ar", "IPCA", Agora));

        var resposta = (await Criar().ObterAsync("3222", Query)).Valor!;

        Assert.Equal("media", resposta.Veredito!.Confianca);
    }

    [Fact]
    public async Task Sem_empregos_da_ocupacao_na_cidade_responde_com_sugestao()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.SemDado("Sem vínculos", "RAIS", Agora));

        var resposta = (await Criar().ObterAsync("3222", Query)).Valor!;

        Assert.False(resposta.DadosSuficientes);
        Assert.Null(resposta.Veredito);
        Assert.NotNull(resposta.Sugestao);
    }

    [Fact]
    public async Task Fonte_da_cidade_fora_do_ar_e_sem_cache_vira_indisponivel()
    {
        _emprego.ObterSerieOcupacaoAsync("3222", JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Erro("fora do ar", "RAIS", Agora));

        Assert.Equal(StatusServico.Indisponivel, (await Criar().ObterAsync("3222", Query)).Status);
    }

    [Fact]
    public async Task Estado_compara_com_o_Brasil_sem_buscar_cidade()
    {
        var resposta = (await Criar().ObterAsync("3222", new AnaliseQuery { Uf = "MG" })).Valor!;

        Assert.True(resposta.DadosSuficientes);
        Assert.Equal("estado", resposta.Local.Nivel);
        Assert.Equal("MG", resposta.Local.Nome);
        await _repositorio.DidNotReceive().ObterMunicipioAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _emprego.Received().ObterSerieTotalAsync(JuizDeFora.Estado, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sem_local_analisa_o_Brasil_sem_repetir_consultas()
    {
        var resposta = (await Criar().ObterAsync("3222", new AnaliseQuery())).Valor!;

        Assert.Equal("brasil", resposta.Local.Nivel);
        Assert.NotNull(resposta.Veredito);
        await _emprego.Received(1).ObterSerieOcupacaoAsync("3222", Localidade.Brasil, Arg.Any<CancellationToken>());
        await _emprego.Received(1).ObterSerieTotalAsync(Localidade.Brasil, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Regiao_busca_a_serie_da_regiao()
    {
        var nordeste = Geografia.Regiao("Nordeste")!.Localidade;
        RespondeEmprego(nordeste, Emprego(30000, 36000, 2500, 2900));
        RespondeTotal(nordeste, Emprego(9000000, 10000000, 2200, 2500));

        var resposta = (await Criar().ObterAsync("3222", new AnaliseQuery { Regiao = "nordeste" })).Valor!;

        Assert.Equal("regiao", resposta.Local.Nivel);
        Assert.Equal("Nordeste", resposta.Local.Nome);
        Assert.True(resposta.DadosSuficientes);
    }

    [Fact]
    public async Task Estado_inexistente_e_NaoEncontrado()
    {
        Assert.Equal(StatusServico.NaoEncontrado, (await Criar().ObterAsync("3222", new AnaliseQuery { Uf = "XX" })).Status);
    }

    [Fact]
    public async Task Ocupacao_inexistente_e_NaoEncontrado()
    {
        Assert.Equal(StatusServico.NaoEncontrado, (await Criar().ObterAsync("0000", Query)).Status);
    }
}
