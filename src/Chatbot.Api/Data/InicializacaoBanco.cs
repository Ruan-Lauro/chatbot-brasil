using Chatbot.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Chatbot.Api.Data;

/// <summary>
/// Ao iniciar a API: aplica as migrations e carrega as tabelas de referência.
/// Roda em segundo plano para a API responder enquanto a carga acontece.
/// </summary>
public sealed class InicializacaoBancoHostedService(
    IServiceScopeFactory escopos, IConfiguration configuracao, ILogger<InicializacaoBancoHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var escopo = escopos.CreateScope();

            if (configuracao.GetValue("Banco:AplicarMigrationsAoIniciar", false))
            {
                var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.MigrateAsync(stoppingToken);
                logger.LogInformation("Migrations aplicadas.");
            }

            await escopo.ServiceProvider.GetRequiredService<CargaReferenciaService>().GarantirCargaAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha ao preparar o banco. Confira se o PostgreSQL está rodando (docker compose up -d).");
        }
    }
}

/// <summary>Health check: o banco responde?</summary>
public sealed class BancoHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy("PostgreSQL acessível.")
            : HealthCheckResult.Unhealthy("PostgreSQL inacessível.");
}
