using Chatbot.Api.Data;
using Chatbot.Api.Integrations.Cache;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Tests.Apoio;

public static class BancoDeTeste
{
    /// <summary>Banco em memória novo e isolado (cada nome é um banco separado).</summary>
    public static AppDbContext Criar(string? nome = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(nome ?? Guid.NewGuid().ToString())
            .Options);
}

/// <summary>Cache simples num dicionário, para testar os decorators sem banco.</summary>
public sealed class CacheFalso : ICacheDados
{
    private readonly Dictionary<string, object> _itens = [];
    public int Gravacoes { get; private set; }

    public Task<EntradaCache<T>?> ObterAsync<T>(string chave, CancellationToken ct = default) =>
        Task.FromResult(_itens.TryGetValue(chave, out var item) ? (EntradaCache<T>?)item : null);

    public Task GravarAsync<T>(string chave, EntradaCache<T> entrada, CancellationToken ct = default)
    {
        _itens[chave] = entrada;
        Gravacoes++;
        return Task.CompletedTask;
    }
}
