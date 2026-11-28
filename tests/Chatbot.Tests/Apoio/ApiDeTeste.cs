using Chatbot.Api.Agent;
using Chatbot.Api.Data;
using Chatbot.Api.Integrations.BrasilApi;
using Chatbot.Api.Integrations.DataViva;
using Chatbot.Api.Integrations.Ibge;
using Chatbot.Api.Integrations.Sidra;
using Chatbot.Api.Models;
using Chatbot.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Chatbot.Tests.Apoio;

/// <summary>
/// Sobe a API inteira em memória: banco InMemory, sem carga inicial automática e
/// com as APIs externas respondendo a partir dos arquivos em Fixtures/.
/// </summary>
public sealed class ApiDeTeste : WebApplicationFactory<Program>
{
    private readonly string _nomeBanco = Guid.NewGuid().ToString();

    /// <summary>IA falsa usada pelo POST /chat nos testes.</summary>
    public ModeloFalso Modelo { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll(typeof(IDbContextOptionsConfiguration<AppDbContext>));
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_nomeBanco));

            services.RemoveAll<IHostedService>();

            services.RemoveAll<IModeloLinguagem>();
            services.AddSingleton<IModeloLinguagem>(Modelo);

            services.AddHttpClient<DataVivaClient>().ConfigurePrimaryHttpMessageHandler(() => HttpFalso.ComRotas(
                ("metadados_cnae_classe", "dataviva_setores_amostra.json"),
                ("nivel=estado&loc=31&cnae=47211", "dataviva_rais_evolucao_mg_47211.txt"),
                ("nivel=regiao&cnae=47211", "dataviva_rais_evolucao_brasil_47211.txt"),
                ("cnae=47211", "dataviva_rais_evolucao_jf_47211.txt"),
                ("nivel=estado&loc=31&cbo=3222", "dataviva_rais_evolucao_mg_3222.txt"),
                ("nivel=estado&loc=31&group_by=loc", "dataviva_rais_evolucao_mg_total.txt"),
                ("nivel=regiao&cbo=3222", "dataviva_rais_evolucao_brasil_3222.txt"),
                ("nivel=regiao&group_by=loc", "dataviva_rais_evolucao_brasil_total.txt"),
                ("cbo=3222", "dataviva_rais_evolucao_jf_3222.txt"),
                ("cbo=2124", "dataviva_rais_evolucao_vazia.txt"),
                ("group_by=loc", "dataviva_rais_evolucao_jf_total.txt")));
            services.AddHttpClient<SidraClient>().ConfigurePrimaryHttpMessageHandler(() => HttpFalso.ComRotas(
                ("agregados/6579", "sidra_populacao_jf.json"),
                ("agregados/5938", "sidra_pib_jf.json"),
                ("agregados/1737", "sidra_ipca.json")));
            // CNPJ fictício (11.222.333/0001-81, número de exemplo) de uma padaria em Juiz de Fora.
            services.AddHttpClient<BrasilApiClient>().ConfigurePrimaryHttpMessageHandler(() => HttpFalso.ComRotas(
                ("api/cnpj/v1/11222333000181", "brasilapi_cnpj_padaria_ficticia.json")));
            services.AddHttpClient<IbgeLocalidadesClient>().ConfigurePrimaryHttpMessageHandler(() => HttpFalso.ComRotas(
                ("localidades/municipios", "ibge_municipios_amostra.json")));
        });
    }

    /// <summary>Preenche as tabelas de referência como a carga inicial faria.</summary>
    public async Task PopularReferenciasAsync()
    {
        using var escopo = Services.CreateScope();
        var repositorio = escopo.ServiceProvider.GetRequiredService<IRepositorioReferencia>();
        if ((await repositorio.ContarAsync()).Municipios > 0) return;

        await escopo.ServiceProvider.GetRequiredService<CargaReferenciaService>().GarantirCargaAsync();
        await repositorio.SalvarOcupacoesAsync(
        [
            new OcupacaoCatalogo("322205", "Técnico de enfermagem", "3222", "Técnicos e auxiliares de enfermagem"),
            new OcupacaoCatalogo("212405", "Analista de desenvolvimento de sistemas", "2124", "Analistas de tecnologia da informação"),
        ]);
    }
}
