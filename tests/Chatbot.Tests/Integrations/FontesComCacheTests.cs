using Chatbot.Api.Configuration;
using Chatbot.Api.Integrations;
using Chatbot.Api.Integrations.Cache;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Tests.Apoio;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Chatbot.Tests.Integrations;

public class FontesComCacheTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");
    private readonly RelogioFixo _relogio = RelogioFixo.Padrao();
    private readonly CacheFalso _cache = new();
    private readonly IFonteDemografia _interna = Substitute.For<IFonteDemografia>();

    private FonteDemografiaComCache Criar() =>
        new(_interna, _cache, _relogio, Options.Create(new CacheOptions { ValidadePopulacaoDias = 90 }));

    private ResultadoFonte<SerieTemporal> Sucesso(decimal valor) =>
        ResultadoFonte<SerieTemporal>.Sucesso(
            new SerieTemporal("População estimada", "pessoas", [new PontoSerie(2026, valor)]), "IBGE", _relogio.Agora);

    [Fact]
    public async Task Primeira_chamada_vai_na_fonte_e_grava_no_cache()
    {
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>()).Returns(Sucesso(100));

        var resultado = await Criar().ObterPopulacaoAsync(JuizDeFora);

        Assert.False(resultado.DoCache);
        Assert.Equal(1, _cache.Gravacoes);
    }

    [Fact]
    public async Task Segunda_chamada_nao_toca_na_fonte()
    {
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>()).Returns(Sucesso(100));
        var fonte = Criar();

        await fonte.ObterPopulacaoAsync(JuizDeFora);
        var segunda = await fonte.ObterPopulacaoAsync(JuizDeFora);

        Assert.True(segunda.DoCache);
        Assert.Equal(100, segunda.Dados!.Ultimo!.Valor);
        await _interna.Received(1).ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cache_vencido_busca_de_novo_na_fonte()
    {
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>()).Returns(Sucesso(100), Sucesso(200));
        var fonte = Criar();

        await fonte.ObterPopulacaoAsync(JuizDeFora);
        _relogio.Agora = _relogio.Agora.AddDays(91);
        var depois = await fonte.ObterPopulacaoAsync(JuizDeFora);

        Assert.False(depois.DoCache);
        Assert.Equal(200, depois.Dados!.Ultimo!.Valor);
    }

    [Fact]
    public async Task Fonte_fora_do_ar_usa_o_cache_vencido_em_vez_de_dar_erro()
    {
        var criadoEm = _relogio.Agora;
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(Sucesso(100), ResultadoFonte<SerieTemporal>.Erro("fora do ar", "IBGE", criadoEm));
        var fonte = Criar();

        await fonte.ObterPopulacaoAsync(JuizDeFora);
        _relogio.Agora = _relogio.Agora.AddDays(91);
        var depois = await fonte.ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(StatusDado.Ok, depois.Status);
        Assert.True(depois.DoCache);
        Assert.Equal(criadoEm, depois.ConsultadoEm); // mostra a data real do dado
    }

    [Fact]
    public async Task Fonte_fora_do_ar_e_sem_cache_devolve_o_erro()
    {
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieTemporal>.Erro("fora do ar", "IBGE", _relogio.Agora));

        var resultado = await Criar().ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(StatusDado.Erro, resultado.Status);
    }

    [Fact]
    public async Task SemDado_nao_e_gravado_no_cache()
    {
        _interna.ObterPopulacaoAsync(JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieTemporal>.SemDado("sem estimativa", "IBGE", _relogio.Agora));

        await Criar().ObterPopulacaoAsync(JuizDeFora);

        Assert.Equal(0, _cache.Gravacoes);
    }

    [Fact]
    public async Task Inflacao_tambem_passa_pelo_cache()
    {
        var interna = Substitute.For<IFonteInflacao>();
        interna.ObterIpcaAnualAsync(Arg.Any<CancellationToken>()).Returns(
            ResultadoFonte<SerieTemporal>.Sucesso(
                new SerieTemporal("IPCA", "índice", [new PontoSerie(2025, 7300)]), "IBGE", _relogio.Agora));
        var fonte = new FonteInflacaoComCache(interna, _cache, _relogio, Options.Create(new CacheOptions()));

        await fonte.ObterIpcaAnualAsync();
        var segunda = await fonte.ObterIpcaAnualAsync();

        Assert.True(segunda.DoCache);
        await interna.Received(1).ObterIpcaAnualAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Emprego_do_estado_e_do_municipio_tem_chaves_diferentes()
    {
        var interna = Substitute.For<IFonteEmprego>();
        var serie = new SerieEmprego(
            new SerieTemporal("Empregos formais", "vínculos", [new PontoSerie(2025, 10)]),
            new SerieTemporal("Salário médio mensal", "R$", [new PontoSerie(2025, 3000)]));
        interna.ObterSerieOcupacaoAsync(Arg.Any<string>(), Arg.Any<Localidade>(), Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Sucesso(serie, "RAIS", _relogio.Agora));
        var fonte = new FonteEmpregoComCache(interna, _cache, _relogio, Options.Create(new CacheOptions()));

        await fonte.ObterSerieOcupacaoAsync("3222", JuizDeFora);
        await fonte.ObterSerieOcupacaoAsync("3222", JuizDeFora.Estado);

        await interna.Received(2).ObterSerieOcupacaoAsync("3222", Arg.Any<Localidade>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Emprego_usa_chaves_diferentes_por_ocupacao_e_municipio()
    {
        var interna = Substitute.For<IFonteEmprego>();
        var serie = new SerieEmprego(
            new SerieTemporal("Empregos formais", "vínculos", [new PontoSerie(2025, 10)]),
            new SerieTemporal("Salário médio mensal", "R$", [new PontoSerie(2025, 3000)]));
        interna.ObterSerieOcupacaoAsync(Arg.Any<string>(), JuizDeFora, Arg.Any<CancellationToken>())
            .Returns(ResultadoFonte<SerieEmprego>.Sucesso(serie, "RAIS", _relogio.Agora));
        var fonte = new FonteEmpregoComCache(interna, _cache, _relogio, Options.Create(new CacheOptions()));

        await fonte.ObterSerieOcupacaoAsync("3222", JuizDeFora);
        await fonte.ObterSerieOcupacaoAsync("2124", JuizDeFora);
        var repetida = await fonte.ObterSerieOcupacaoAsync("3222", JuizDeFora);

        Assert.True(repetida.DoCache);
        await interna.Received(2).ObterSerieOcupacaoAsync(Arg.Any<string>(), JuizDeFora, Arg.Any<CancellationToken>());
    }
}
