using System.Text.Json;
using Chatbot.Api.Data;
using Chatbot.Api.Data.Entities;
using Microsoft.Extensions.Caching.Memory;

namespace Chatbot.Api.Integrations.Cache;

/// <summary>Valor guardado no cache, com a fonte e as datas.</summary>
public sealed record EntradaCache<T>(T Valor, string Fonte, DateTimeOffset CriadoEm, DateTimeOffset ExpiraEm)
{
    public bool Vencida(DateTimeOffset agora) => agora >= ExpiraEm;
}

public interface ICacheDados
{
    /// <summary>Devolve a entrada mesmo vencida (quem chama decide se usa).</summary>
    Task<EntradaCache<T>?> ObterAsync<T>(string chave, CancellationToken ct = default);
    Task GravarAsync<T>(string chave, EntradaCache<T> entrada, CancellationToken ct = default);
}

/// <summary>
/// Cache em duas camadas: memória (L1, rápido) e PostgreSQL (L2, sobrevive a reinícios).
/// </summary>
public sealed class CacheDados(AppDbContext db, IMemoryCache memoria, TimeProvider relogio) : ICacheDados
{
    private static readonly TimeSpan TempoMaximoNaMemoria = TimeSpan.FromHours(6);

    public async Task<EntradaCache<T>?> ObterAsync<T>(string chave, CancellationToken ct = default)
    {
        if (memoria.TryGetValue(chave, out EntradaCache<T>? emMemoria))
            return emMemoria;

        var linha = await db.CacheConsultas.FindAsync([chave], ct);
        if (linha is null) return null;

        var valor = JsonSerializer.Deserialize<T>(linha.Payload);
        if (valor is null) return null;

        var entrada = new EntradaCache<T>(valor, linha.Fonte, linha.CriadoEm, linha.ExpiraEm);
        GuardarNaMemoria(chave, entrada);
        return entrada;
    }

    public async Task GravarAsync<T>(string chave, EntradaCache<T> entrada, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(entrada.Valor);
        var linha = await db.CacheConsultas.FindAsync([chave], ct);
        if (linha is null)
        {
            linha = new CacheConsulta { Chave = chave };
            db.CacheConsultas.Add(linha);
        }

        linha.Fonte = entrada.Fonte;
        linha.Payload = payload;
        linha.CriadoEm = entrada.CriadoEm;
        linha.ExpiraEm = entrada.ExpiraEm;
        await db.SaveChangesAsync(ct);

        GuardarNaMemoria(chave, entrada);
    }

    private void GuardarNaMemoria<T>(string chave, EntradaCache<T> entrada) =>
        memoria.Set(chave, entrada, relogio.GetUtcNow() + TempoMaximoNaMemoria);
}
