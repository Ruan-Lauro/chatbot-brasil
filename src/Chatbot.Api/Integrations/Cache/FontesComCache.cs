using Chatbot.Api.Configuration;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Microsoft.Extensions.Options;

namespace Chatbot.Api.Integrations.Cache;

/// <summary>
/// Regra comum dos decorators: usa o cache válido; senão vai na fonte;
/// se a fonte falhar, devolve o cache vencido (com a data real do dado) em vez de erro.
/// </summary>
public sealed class CacheDeFonte(ICacheDados cache, TimeProvider relogio)
{
    public async Task<ResultadoFonte<T>> ObterAsync<T>(
        string chave, TimeSpan validade, Func<Task<ResultadoFonte<T>>> buscarNaFonte, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var guardado = await cache.ObterAsync<T>(chave, ct);

        if (guardado is not null && !guardado.Vencida(agora))
            return DoCache(guardado);

        var resultado = await buscarNaFonte();

        if (resultado is { Status: StatusDado.Ok, Dados: not null })
        {
            await cache.GravarAsync(chave, new EntradaCache<T>(resultado.Dados, resultado.Fonte, agora, agora + validade), ct);
            return resultado;
        }

        if (resultado.Status == StatusDado.Erro && guardado is not null)
            return DoCache(guardado);

        return resultado;
    }

    private static ResultadoFonte<T> DoCache<T>(EntradaCache<T> entrada) =>
        ResultadoFonte<T>.Sucesso(entrada.Valor, entrada.Fonte, entrada.CriadoEm).ComoCache();
}

/// <summary>Decorator: coloca cache na frente de qualquer <see cref="IFonteEmprego"/>.</summary>
public sealed class FonteEmpregoComCache(
    IFonteEmprego interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteEmprego
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadeRaisDias);

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieOcupacaoAsync(
        string cboFamilia, Localidade local, CancellationToken ct = default) =>
        _cache.ObterAsync($"rais:ocupacao:{cboFamilia}:{local.Chave}", _validade,
            () => interna.ObterSerieOcupacaoAsync(cboFamilia, local, ct), ct);

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieTotalAsync(Localidade local, CancellationToken ct = default) =>
        _cache.ObterAsync($"rais:total:{local.Chave}", _validade,
            () => interna.ObterSerieTotalAsync(local, ct), ct);
}

/// <summary>Decorator: coloca cache na frente de qualquer <see cref="IFonteInflacao"/>.</summary>
public sealed class FonteInflacaoComCache(
    IFonteInflacao interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteInflacao
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadeInflacaoDias);

    public Task<ResultadoFonte<SerieTemporal>> ObterIpcaAnualAsync(CancellationToken ct = default) =>
        _cache.ObterAsync("ipca:anual", _validade, () => interna.ObterIpcaAnualAsync(ct), ct);
}

/// <summary>Decorator: coloca cache na frente de qualquer <see cref="IFonteDemografia"/>.</summary>
public sealed class FonteDemografiaComCache(
    IFonteDemografia interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteDemografia
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadePopulacaoDias);

    public Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Municipio municipio, CancellationToken ct = default) =>
        _cache.ObterAsync($"populacao:{municipio.CodigoIbge}", _validade,
            () => interna.ObterPopulacaoAsync(municipio, ct), ct);
}
