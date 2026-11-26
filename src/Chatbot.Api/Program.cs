using Chatbot.Api.Configuration;
using Chatbot.Api.Data;
using Chatbot.Api.Integrations;
using Chatbot.Api.Integrations.Cache;
using Chatbot.Api.Integrations.DataViva;
using Chatbot.Api.Integrations.Ibge;
using Chatbot.Api.Integrations.Sidra;
using Chatbot.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Configuração tipada (seções do appsettings) ----
builder.Services.Configure<CacheOptions>(builder.Configuration.GetSection(CacheOptions.Secao));
builder.Services.Configure<FontesOptions>(builder.Configuration.GetSection(FontesOptions.Secao));
builder.Services.AddSingleton(TimeProvider.System);

// ---- Banco (PostgreSQL) ----
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));
builder.Services.AddScoped<IRepositorioReferencia, RepositorioReferencia>();

// ---- Fontes externas: cliente HTTP + retry/timeout/circuit breaker ----
static void ConfigurarResiliencia(HttpStandardResilienceOptions o)
{
    o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(20);
    o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
    o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
}

builder.Services.AddHttpClient<DataVivaClient>((sp, http) =>
    {
        var fonte = sp.GetRequiredService<IOptions<FontesOptions>>().Value.DataViva;
        http.BaseAddress = new Uri(fonte.UrlBase);
        http.Timeout = TimeSpan.FromSeconds(fonte.TimeoutSegundos * 3);
    })
    .AddStandardResilienceHandler(ConfigurarResiliencia);

builder.Services.AddHttpClient<SidraClient>((sp, http) =>
        http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<FontesOptions>>().Value.Ibge.UrlBase))
    .AddStandardResilienceHandler(ConfigurarResiliencia);

builder.Services.AddHttpClient<IbgeLocalidadesClient>((sp, http) =>
        http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<FontesOptions>>().Value.Ibge.UrlBase))
    .AddStandardResilienceHandler(ConfigurarResiliencia);

// ---- Cache (memória → PostgreSQL) e decorators ----
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ICacheDados, CacheDados>();
builder.Services.AddScoped<IFonteEmprego>(sp => ActivatorUtilities.CreateInstance<FonteEmpregoComCache>(
    sp, sp.GetRequiredService<DataVivaClient>()));
builder.Services.AddScoped<IFonteDemografia>(sp => ActivatorUtilities.CreateInstance<FonteDemografiaComCache>(
    sp, sp.GetRequiredService<SidraClient>()));
builder.Services.AddScoped<IFonteOcupacoes>(sp => sp.GetRequiredService<DataVivaClient>());
builder.Services.AddScoped<IFonteMunicipios>(sp => sp.GetRequiredService<IbgeLocalidadesClient>());

// ---- Casos de uso ----
builder.Services.AddScoped<CargaReferenciaService>();
builder.Services.AddScoped<BuscaService>();
builder.Services.AddScoped<PerfilMunicipioService>();
builder.Services.AddScoped<EmpregoOcupacaoService>();
builder.Services.AddHostedService<InicializacaoBancoHostedService>();

// ---- API ----
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddCheck<BancoHealthCheck>("postgres");

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(o => o.WithTitle("Vale a pena? — API"));
}

app.UseHttpsRedirection();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

/// <summary>Visível para os testes de ponta a ponta (WebApplicationFactory).</summary>
public partial class Program;
