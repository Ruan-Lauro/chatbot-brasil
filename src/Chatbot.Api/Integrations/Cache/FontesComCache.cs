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

    public Task<ResultadoFonte<SerieEmprego>> ObterSerieSetorAsync(string cnaeClasse, Localidade local, CancellationToken ct = default) =>
        _cache.ObterAsync($"rais:setor:{cnaeClasse}:{local.Chave}", _validade,
            () => interna.ObterSerieSetorAsync(cnaeClasse, local, ct), ct);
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

    public Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Localidade local, CancellationToken ct = default) =>
        _cache.ObterAsync($"populacao:{local.Chave}", _validade,
            () => interna.ObterPopulacaoAsync(local, ct), ct);
}

/// <summary>Decorator: coloca cache na frente de qualquer <see cref="IFonteRenda"/> (o PIB sai uma vez por ano).</summary>
public sealed class FonteRendaComCache(
    IFonteRenda interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteRenda
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadePopulacaoDias);

    public Task<ResultadoFonte<SerieTemporal>> ObterPibAsync(Localidade local, CancellationToken ct = default) =>
        _cache.ObterAsync($"pib:{local.Chave}", _validade, () => interna.ObterPibAsync(local, ct), ct);
}

/// <summary>Decorator: cache do CEMPRE (sai uma vez por ano; mesma validade da população).</summary>
public sealed class FonteEstabelecimentosComCache(
    IFonteEstabelecimentos interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteEstabelecimentos
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadePopulacaoDias);

    public Task<ResultadoFonte<DadosEstabelecimentos>> ObterEstabelecimentosAsync(string cnaeClasse, Localidade area, CancellationToken ct = default) =>
        _cache.ObterAsync($"cempre:{cnaeClasse}:{area.Chave}", _validade, () => interna.ObterEstabelecimentosAsync(cnaeClasse, area, ct), ct);
}

/// <summary>Decorator: coloca cache na frente de qualquer <see cref="IFonteEmpresas"/>.</summary>
public sealed class FonteEmpresasComCache(
    IFonteEmpresas interna, ICacheDados cache, TimeProvider relogio, IOptions<CacheOptions> opcoes) : IFonteEmpresas
{
    private readonly CacheDeFonte _cache = new(cache, relogio);
    private readonly TimeSpan _validade = TimeSpan.FromDays(opcoes.Value.ValidadeCnpjDias);

    public Task<ResultadoFonte<Empresa>> ObterEmpresaAsync(string cnpj, CancellationToken ct = default) =>
        _cache.ObterAsync($"cnpj:{cnpj}", _validade, () => interna.ObterEmpresaAsync(cnpj, ct), ct);
}
