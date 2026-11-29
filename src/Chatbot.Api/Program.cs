using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;
using Chatbot.Api.Agent;
using Chatbot.Api.Configuration;
using Chatbot.Api.Controllers;
using Chatbot.Api.Data;
using Chatbot.Api.Integrations;
using Chatbot.Api.Integrations.BrasilApi;
using Chatbot.Api.Integrations.Cache;
using Chatbot.Api.Integrations.DataViva;
using Chatbot.Api.Integrations.Ibge;
using Chatbot.Api.Integrations.Sidra;
using Chatbot.Api.Services;
using Chatbot.Api.Services.Analise;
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

builder.Services.AddHttpClient<BrasilApiClient>((sp, http) =>
    {
        http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<FontesOptions>>().Value.BrasilApi.UrlBase);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ValeAPena-Chatbot/1.0"); // a BrasilAPI limita clientes sem identificação
    })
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
builder.Services.AddScoped<IFonteInflacao>(sp => ActivatorUtilities.CreateInstance<FonteInflacaoComCache>(
    sp, sp.GetRequiredService<SidraClient>()));
builder.Services.AddScoped<IFonteRenda>(sp => ActivatorUtilities.CreateInstance<FonteRendaComCache>(
    sp, sp.GetRequiredService<SidraClient>()));
builder.Services.AddScoped<IFonteEstabelecimentos>(sp => ActivatorUtilities.CreateInstance<FonteEstabelecimentosComCache>(
    sp, sp.GetRequiredService<SidraClient>()));
builder.Services.AddScoped<IFonteEmpresas>(sp => ActivatorUtilities.CreateInstance<FonteEmpresasComCache>(
    sp, sp.GetRequiredService<BrasilApiClient>()));
builder.Services.AddScoped<IFonteSetores>(sp => sp.GetRequiredService<DataVivaClient>());
builder.Services.AddScoped<IFonteOcupacoes>(sp => sp.GetRequiredService<DataVivaClient>());
builder.Services.AddScoped<IFonteMunicipios>(sp => sp.GetRequiredService<IbgeLocalidadesClient>());
builder.Services.AddScoped<IFonteEducacao, FonteEducacaoBanco>();   // Censo Superior já importado no banco
builder.Services.AddScoped<IFonteMomento, FonteMomentoBanco>();      // Novo CAGED já importado no banco

// ---- Casos de uso ----
builder.Services.AddScoped<CargaReferenciaService>();
builder.Services.AddScoped<ImportacaoCensoSuperiorService>();
builder.Services.AddScoped<ImportacaoCagedService>();
builder.Services.AddSingleton<AvaliacaoChatService>();
builder.Services.AddScoped<BuscaService>();
builder.Services.AddScoped<PerfilMunicipioService>();
builder.Services.AddScoped<EmpregoOcupacaoService>();
builder.Services.AddSingleton(builder.Configuration.GetSection("RegrasCarreira").Get<RegrasCarreira>() ?? new RegrasCarreira());
builder.Services.AddSingleton<IAvaliador<DadosCarreira>, AvaliadorCarreira>();
builder.Services.AddScoped<IAnaliseCarreiraService, AnaliseCarreiraService>();
builder.Services.AddSingleton(builder.Configuration.GetSection("RegrasSetor").Get<RegrasSetor>() ?? new RegrasSetor());
builder.Services.AddSingleton<IAvaliador<DadosSetor>, AvaliadorSetor>();
builder.Services.AddScoped<IAnaliseSetorService, AnaliseSetorService>();
builder.Services.AddScoped<IAnaliseEmpresaService, AnaliseEmpresaService>();

// ---- Agente de chat: IA local (Ollama) ou na nuvem (Anthropic), escolhida em Ia:Provedor ----
builder.Services.Configure<IaOptions>(builder.Configuration.GetSection(IaOptions.Secao));
var provedorIa = builder.Configuration.GetValue("Ia:Provedor", "Ollama");
if (string.Equals(provedorIa, "Anthropic", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton(sp =>
    {
        var ia = sp.GetRequiredService<IOptions<IaOptions>>().Value;
        // Sem chave em Ia:ChaveAnthropic, o SDK usa a variável de ambiente ANTHROPIC_API_KEY.
        return string.IsNullOrWhiteSpace(ia.ChaveAnthropic)
            ? new Anthropic.AnthropicClient { Timeout = TimeSpan.FromSeconds(ia.TimeoutSegundos) }
            : new Anthropic.AnthropicClient { ApiKey = ia.ChaveAnthropic, Timeout = TimeSpan.FromSeconds(ia.TimeoutSegundos) };
    });
    builder.Services.AddScoped<AnthropicModeloLinguagem>();
}
else
{
    builder.Services.AddHttpClient<OllamaModeloLinguagem>((sp, http) =>
    {
        var ia = sp.GetRequiredService<IOptions<IaOptions>>().Value;
        http.BaseAddress = new Uri(ia.UrlOllama);
        http.Timeout = TimeSpan.FromSeconds(ia.TimeoutSegundos);
    });
}

// Decorator: registra tokens e custo de cada chamada (tabela uso_ia) e para no teto diário (Ia:TetoDiarioUsd).
var usaAnthropic = string.Equals(provedorIa, "Anthropic", StringComparison.OrdinalIgnoreCase);
builder.Services.AddScoped<IRegistroUsoIa, RegistroUsoIaBanco>();
builder.Services.AddScoped<IModeloLinguagem>(sp => new ModeloComTetoDeGasto(
    usaAnthropic ? sp.GetRequiredService<AnthropicModeloLinguagem>() : sp.GetRequiredService<OllamaModeloLinguagem>(),
    sp.GetRequiredService<IRegistroUsoIa>(),
    sp.GetRequiredService<IOptions<IaOptions>>().Value.TetoDiarioUsd,
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddScoped<ExtratorIntencao>();
builder.Services.AddScoped<RedatorResposta>();
builder.Services.AddScoped<AgenteChat>();

// Limite de perguntas por IP: protege a máquina (IA local) e, no futuro, o custo da IA na nuvem.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(ChatController.PoliticaLimite, contexto => RateLimitPartition.GetFixedWindowLimiter(
        contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Chat:PerguntasPorHora", 30),
            Window = TimeSpan.FromHours(1),
        }));
});
builder.Services.AddHostedService<InicializacaoBancoHostedService>();

// ---- API ----
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer((documento, _, _) =>
{
    documento.Info.Title = "Vale a pena? — API";
    documento.Info.Version = "v1";
    documento.Info.Description =
        "Analisa se vale a pena trabalhar em uma profissão em uma cidade, com dados públicos " +
        "(RAIS via DataViva e IBGE/SIDRA). Fluxo sugerido: busque o município e a ocupação para " +
        "obter os códigos e depois chame a análise.";
    return Task.CompletedTask;
}));
builder.Services.AddHealthChecks().AddCheck<BancoHealthCheck>("postgres");

var app = builder.Build();

// A chave da Anthropic ainda não foi configurada neste projeto: avisa em vez de falhar só na 1ª pergunta.
if (string.Equals(provedorIa, "Anthropic", StringComparison.OrdinalIgnoreCase)
    && string.IsNullOrWhiteSpace(app.Configuration["Ia:ChaveAnthropic"])
    && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
{
    app.Logger.LogWarning(
        "Ia:Provedor é Anthropic, mas nenhuma chave foi enviada (Ia:ChaveAnthropic ou ANTHROPIC_API_KEY). " +
        "O chat vai responder 'IA indisponível' até a chave ser configurada.");
}

// Comando de linha: importa os microdados do Censo da Educação Superior e sai, sem subir a API.
//   dotnet run --project src/Chatbot.Api -- importar-inep C:\caminho\microdados_censo_da_educacao_superior_2024.zip
if (args is ["importar-inep", var caminhoZip, ..])
{
    using var escopo = app.Services.CreateScope();
    var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await using var arquivo = File.OpenRead(caminhoZip);
    var resumo = await escopo.ServiceProvider.GetRequiredService<ImportacaoCensoSuperiorService>().ImportarAsync(arquivo);
    app.Logger.LogInformation("Censo da Educação Superior {Ano} importado: {Formados} totais por estado e curso, {Publicos} cursos públicos.",
        resumo.Ano, resumo.LinhasFormados, resumo.CursosPublicos);
    return;
}

// Comando de linha: importa os arquivos mensais do Novo CAGED (.7z do PDET) de uma pasta e sai.
//   dotnet run --project src/Chatbot.Api -- importar-caged C:\caminho\pasta-com-os-7z
if (args is ["importar-caged", var pasta, ..])
{
    var arquivos = Directory.GetFiles(pasta, "CAGED*.7z").OrderBy(a => a).ToList();
    if (arquivos.Count == 0)
    {
        app.Logger.LogError("Nenhum arquivo CAGEDMOV/CAGEDFOR/CAGEDEXC*.7z em {Pasta}.", pasta);
        return;
    }

    using (var escopo = app.Services.CreateScope())
        await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

    foreach (var caminho in arquivos)
    {
        using var escopo = app.Services.CreateScope(); // um DbContext por arquivo: memória não acumula
        await using var arquivo = File.OpenRead(caminho);
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var resumo = await escopo.ServiceProvider.GetRequiredService<ImportacaoCagedService>()
            .ImportarAsync(arquivo, Path.GetFileName(caminho));
        app.Logger.LogInformation("{Arquivo} importado em {Segundos:0} s: {Ocupacao} linhas por família CBO, {Setor} por classe CNAE.",
            resumo.Arquivo, relogio.Elapsed.TotalSeconds, resumo.LinhasOcupacao, resumo.LinhasSetor);
    }
    return;
}

// Comando de linha: roda as perguntas de avaliação no chat com a IA configurada e grava o relatório.
//   dotnet run --project src/Chatbot.Api -- avaliar-chat avaliacao/perguntas.json docs/AVALIACAO.md
if (args is ["avaliar-chat", var arquivoPerguntas, var arquivoRelatorio, ..])
{
    var avaliacao = app.Services.GetRequiredService<AvaliacaoChatService>();
    var resultados = await avaliacao.RodarAsync(AvaliacaoChatService.LerCasos(arquivoPerguntas));
    using (var escopo = app.Services.CreateScope())
    {
        var nomeModelo = escopo.ServiceProvider.GetRequiredService<IModeloLinguagem>().Nome;
        var relatorio = Chatbot.Api.Agent.Avaliacao.ConferenciaResposta.Relatorio(
            resultados, nomeModelo, app.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        await File.WriteAllTextAsync(arquivoRelatorio, relatorio);
    }
    app.Logger.LogInformation("Avaliação: {Acertos} de {Total} sem falhas. Relatório em {Arquivo}.",
        resultados.Count(r => r.Passou), resultados.Count, arquivoRelatorio);
    return;
}

// Atrás do proxy da hospedagem, o IP de quem pergunta vem em X-Forwarded-For: sem isto, o limite
// de perguntas por IP contaria todo mundo como um só (o IP do proxy).
if (app.Configuration.GetValue("Publicacao:AtrasDeProxy", false))
{
    var encaminhados = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    };
    encaminhados.KnownIPNetworks.Clear(); // o proxy da plataforma tem IP variável
    encaminhados.KnownProxies.Clear();
    app.UseForwardedHeaders(encaminhados);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

// Documentação da API pública também na versão publicada: é um projeto de portfólio.
app.MapOpenApi();                                        // contrato em /openapi/v1.json
app.UseSwaggerUI(o =>                                    // tela de testes em /swagger
{
    o.SwaggerEndpoint("/openapi/v1.json", "Vale a pena? v1");
    o.DocumentTitle = "Vale a pena? — Swagger";
});
app.MapScalarApiReference(o => o.WithTitle("Vale a pena? — API")); // alternativa em /scalar

app.UseHttpsRedirection();
app.UseStaticFiles();    // tela do chat em React (web/), gerada com `npm run build` dentro do wwwroot

// "/" abre a tela. Sem o build do React, explica como gerar, em vez de um 404.
app.MapGet("/", (IWebHostEnvironment ambiente) =>
{
    var tela = ambiente.WebRootFileProvider.GetFileInfo("index.html");
    return tela is { Exists: true, PhysicalPath: not null }
        ? Results.File(tela.PhysicalPath, "text/html; charset=utf-8")
        : Results.Content(TelaNaoGerada, "text/html; charset=utf-8");
}).ExcludeFromDescription();
app.UseRateLimiter();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

/// <summary>Visível para os testes de ponta a ponta (WebApplicationFactory).</summary>
public partial class Program
{
    /// <summary>Página mostrada em "/" quando a tela em React ainda não foi gerada.</summary>
    private const string TelaNaoGerada =
        "<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Vale a pena?</title></head>" +
        "<body style=\"font-family:system-ui;max-width:40rem;margin:3rem auto;padding:0 1rem\">" +
        "<h1>Vale a pena?</h1><p>A API está no ar, mas a tela do chat ainda não foi gerada. Na pasta <code>web</code>, rode " +
        "<code>npm install</code> e <code>npm run build</code> (ou <code>npm run dev</code> para desenvolver em " +
        "http://localhost:5173).</p><p>A API pode ser testada em <a href=\"/swagger\">/swagger</a>.</p></body></html>";
}
