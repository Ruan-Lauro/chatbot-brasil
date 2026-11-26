using Chatbot.Api.Integrations.Cache;
using Chatbot.Api.Models;
using Chatbot.Tests.Apoio;
using Microsoft.Extensions.Caching.Memory;

namespace Chatbot.Tests.Integrations;

public class CacheDadosTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);

    private static SerieTemporal Populacao() =>
        new("População estimada", "pessoas", [new PontoSerie(2025, 567730), new PontoSerie(2026, 569588)]);

    [Fact]
    public async Task Grava_e_le_de_volta_a_mesma_serie()
    {
        var cache = new CacheDados(BancoDeTeste.Criar(), new MemoryCache(new MemoryCacheOptions()), RelogioFixo.Padrao());

        await cache.GravarAsync("pop:3136702", new EntradaCache<SerieTemporal>(Populacao(), "IBGE", Agora, Agora.AddDays(90)));
        var lida = await cache.ObterAsync<SerieTemporal>("pop:3136702");

        Assert.NotNull(lida);
        Assert.Equal(569588, lida.Valor.Ultimo!.Valor);
        Assert.Equal("IBGE", lida.Fonte);
    }

    [Fact]
    public async Task Le_do_banco_quando_a_memoria_foi_perdida()
    {
        // Simula reinício do servidor: mesmo banco, memória nova.
        var nomeBanco = Guid.NewGuid().ToString();
        var antes = new CacheDados(BancoDeTeste.Criar(nomeBanco), new MemoryCache(new MemoryCacheOptions()), RelogioFixo.Padrao());
        await antes.GravarAsync("pop:3136702", new EntradaCache<SerieTemporal>(Populacao(), "IBGE", Agora, Agora.AddDays(90)));

        var depois = new CacheDados(BancoDeTeste.Criar(nomeBanco), new MemoryCache(new MemoryCacheOptions()), RelogioFixo.Padrao());
        var lida = await depois.ObterAsync<SerieTemporal>("pop:3136702");

        Assert.Equal([2025, 2026], lida!.Valor.Pontos.Select(p => p.Ano));
    }

    [Fact]
    public async Task Gravar_de_novo_substitui_o_valor()
    {
        var cache = new CacheDados(BancoDeTeste.Criar(), new MemoryCache(new MemoryCacheOptions()), RelogioFixo.Padrao());
        var nova = new SerieTemporal("População estimada", "pessoas", [new PontoSerie(2026, 1)]);

        await cache.GravarAsync("pop:x", new EntradaCache<SerieTemporal>(Populacao(), "IBGE", Agora, Agora.AddDays(1)));
        await cache.GravarAsync("pop:x", new EntradaCache<SerieTemporal>(nova, "IBGE", Agora, Agora.AddDays(1)));

        Assert.Equal(1, (await cache.ObterAsync<SerieTemporal>("pop:x"))!.Valor.Ultimo!.Valor);
    }

    [Fact]
    public async Task Chave_inexistente_devolve_null()
    {
        var cache = new CacheDados(BancoDeTeste.Criar(), new MemoryCache(new MemoryCacheOptions()), RelogioFixo.Padrao());

        Assert.Null(await cache.ObterAsync<SerieTemporal>("nao-existe"));
    }

    [Fact]
    public void Entrada_sabe_se_esta_vencida()
    {
        var entrada = new EntradaCache<int>(1, "X", Agora, Agora.AddDays(30));

        Assert.False(entrada.Vencida(Agora.AddDays(29)));
        Assert.True(entrada.Vencida(Agora.AddDays(31)));
    }
}
