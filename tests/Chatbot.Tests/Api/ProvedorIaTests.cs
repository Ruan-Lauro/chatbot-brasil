using Chatbot.Api.Agent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Chatbot.Tests.Api;

/// <summary>A troca entre IA local e IA na nuvem é só configuração.</summary>
public class ProvedorIaTests
{
    private static IModeloLinguagem ResolverCom(string? provedor)
    {
        using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            if (provedor is not null) b.UseSetting("Ia:Provedor", provedor);
            b.UseSetting("Ia:ChaveAnthropic", "chave-de-teste");
            b.ConfigureTestServices(s => s.RemoveAll<IHostedService>());
        });

        using var escopo = api.Services.CreateScope();
        return escopo.ServiceProvider.GetRequiredService<IModeloLinguagem>();
    }

    [Fact]
    public void Padrao_e_a_IA_local()
    {
        var modelo = Assert.IsType<ModeloComTetoDeGasto>(ResolverCom(null));
        Assert.IsType<OllamaModeloLinguagem>(modelo.Interno);
    }

    [Fact]
    public void Provedor_Anthropic_usa_a_API_na_nuvem()
    {
        var modelo = Assert.IsType<ModeloComTetoDeGasto>(ResolverCom("Anthropic"));

        Assert.IsType<AnthropicModeloLinguagem>(modelo.Interno);
        Assert.Equal("Anthropic/claude-opus-5-5", modelo.Nome);
    }
}
