using Chatbot.Api.Models;
using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class CalculadoraIndicadoresTests
{
    private static SerieTemporal Serie(params (int ano, decimal valor)[] pontos) =>
        new("Teste", "R$", pontos.Select(p => new PontoSerie(p.ano, p.valor)));

    [Fact]
    public void Quociente_locacional_compara_o_peso_da_ocupacao_na_cidade_com_o_Brasil()
    {
        // Cidade: 100 de 1.000 empregos (10%). Brasil: 1.000 de 100.000 (1%). QL = 10.
        Assert.Equal(10m, CalculadoraIndicadores.QuocienteLocacional(100, 1000, 1000, 100000));
    }

    [Theory]
    [InlineData(null, 1000.0, 1000.0, 100000.0)]
    [InlineData(100.0, 0.0, 1000.0, 100000.0)]
    [InlineData(100.0, 1000.0, 0.0, 100000.0)]
    public void Quociente_locacional_sem_dado_ou_com_zero_e_null(double? local, double totalLocal, double brasil, double totalBrasil)
    {
        Assert.Null(CalculadoraIndicadores.QuocienteLocacional(
            (decimal?)local, (decimal)totalLocal, (decimal)brasil, (decimal)totalBrasil));
    }

    [Fact]
    public void Corrige_valores_para_reais_do_ultimo_ano()
    {
        var salarios = Serie((2024, 100), (2025, 110));
        var ipca = Serie((2024, 100), (2025, 110)); // 10% de inflação

        var real = CalculadoraIndicadores.CorrigirPelaInflacao(salarios, ipca);

        // R$ 100 em 2024 valem R$ 110 em dinheiro de 2025: não houve ganho real.
        Assert.Equal(110m, real.Pontos.Single(p => p.Ano == 2024).Valor);
        Assert.Equal(110m, real.Pontos.Single(p => p.Ano == 2025).Valor);
        Assert.Equal(0m, real.CalcularCagr()!.Value, precision: 6);
        Assert.Contains("2025", real.Nome);
    }

    [Fact]
    public void Ano_sem_indice_de_inflacao_fica_de_fora()
    {
        var salarios = Serie((2023, 90), (2024, 100), (2025, 110));
        var ipca = Serie((2024, 100), (2025, 110));

        var real = CalculadoraIndicadores.CorrigirPelaInflacao(salarios, ipca);

        Assert.Equal([2024, 2025], real.Pontos.Select(p => p.Ano));
    }

    [Fact]
    public void Valor_no_ano_procura_o_ponto_exato()
    {
        var serie = Serie((2024, 1), (2025, 2));

        Assert.Equal(2m, CalculadoraIndicadores.ValorNoAno(serie, 2025));
        Assert.Null(CalculadoraIndicadores.ValorNoAno(serie, 2020));
        Assert.Null(CalculadoraIndicadores.ValorNoAno(null, 2025));
    }

    [Theory]
    [InlineData(0.049, "4,9%")]
    [InlineData(-0.0123, "-1,2%")]
    [InlineData(0.0, "0,0%")]
    public void Formata_percentual_em_portugues(double taxa, string esperado)
    {
        Assert.Equal(esperado, Formatar.Percentual((decimal)taxa));
    }

    [Fact]
    public void Formata_numero_e_dinheiro_em_portugues()
    {
        Assert.Equal("5.958", Formatar.Numero(5958));
        Assert.Equal("R$ 3.448,52", Formatar.Dinheiro(3448.52m));
    }
}
