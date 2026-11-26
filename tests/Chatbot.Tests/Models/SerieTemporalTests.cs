using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class SerieTemporalTests
{
    private static SerieTemporal Serie(params (int ano, decimal valor)[] pontos) =>
        new("Vínculos", "pessoas", pontos.Select(p => new PontoSerie(p.ano, p.valor)));

    [Fact]
    public void Ordena_os_pontos_por_ano()
    {
        var serie = Serie((2025, 3), (2023, 1), (2024, 2));

        Assert.Equal([2023, 2024, 2025], serie.Pontos.Select(p => p.Ano));
    }

    [Fact]
    public void Rejeita_ano_repetido()
    {
        Assert.Throws<ArgumentException>(() => Serie((2024, 1), (2024, 2)));
    }

    [Fact]
    public void Serie_vazia_nao_tem_ultimo_ponto_nem_CAGR()
    {
        var serie = Serie();

        Assert.True(serie.Vazia);
        Assert.Null(serie.Ultimo);
        Assert.Null(serie.CalcularCagr());
    }

    [Fact]
    public void CAGR_de_100_para_121_em_2_anos_e_10_por_cento()
    {
        var serie = Serie((2023, 100), (2024, 110), (2025, 121));

        Assert.Equal(0.10m, serie.CalcularCagr()!.Value, precision: 4);
    }

    [Fact]
    public void CAGR_considera_os_anos_que_faltam_na_serie()
    {
        // População do IBGE não tem 2022 e 2023 (ano do Censo): 2021 → 2025 são 4 anos, não 3.
        var serie = Serie((2021, 100), (2024, 110), (2025, 121));

        var esperado = (decimal)(Math.Pow(1.21, 1.0 / 4) - 1);
        Assert.Equal(esperado, serie.CalcularCagr()!.Value, precision: 4);
    }

    [Fact]
    public void CAGR_negativo_quando_encolhe()
    {
        var serie = Serie((2024, 100), (2025, 90));

        Assert.Equal(-0.10m, serie.CalcularCagr()!.Value, precision: 4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CAGR_nao_existe_quando_o_valor_inicial_nao_e_positivo(decimal inicial)
    {
        Assert.Null(Serie((2024, inicial), (2025, 10)).CalcularCagr());
    }

    [Fact]
    public void CAGR_nao_existe_com_um_ponto_so()
    {
        Assert.Null(Serie((2025, 10)).CalcularCagr());
    }

    [Fact]
    public void Recorte_pega_os_ultimos_N_anos_contando_do_ultimo_ano()
    {
        var serie = Serie((2019, 1), (2020, 2), (2021, 3), (2022, 4), (2023, 5), (2024, 6), (2025, 7));

        var recorte = serie.Recorte(anos: 5);

        // 5 anos de variação: 2020 → 2025
        Assert.Equal([2020, 2021, 2022, 2023, 2024, 2025], recorte.Pontos.Select(p => p.Ano));
        Assert.Equal(serie.Nome, recorte.Nome);
    }

    [Fact]
    public void Recorte_maior_que_a_serie_devolve_a_serie_inteira()
    {
        var serie = Serie((2024, 1), (2025, 2));

        Assert.Equal(2, serie.Recorte(anos: 10).Pontos.Count);
    }

    [Fact]
    public void Variacoes_anuais_consideram_os_anos_que_faltam()
    {
        // 2021 → 2023 dobrou em 2 anos: ~41,4% ao ano, e não 100%.
        var serie = Serie((2020, 100), (2021, 110), (2023, 220));

        var variacoes = serie.VariacoesAnuais();

        Assert.Equal(2, variacoes.Count);
        Assert.Equal(new VariacaoAnual(2021, 0.10m), variacoes[0] with { Taxa = Math.Round(variacoes[0].Taxa, 4) });
        Assert.Equal(0.4142m, Math.Round(variacoes[1].Taxa, 4));
        Assert.Equal(2023, variacoes[1].Ano);
    }

    [Fact]
    public void Mediana_das_variacoes_e_o_ritmo_tipico()
    {
        // Caso real de Picos (PI): estável e depois +121% em 2025.
        var picos = Serie((2020, 199), (2021, 220), (2022, 232), (2023, 231), (2024, 321), (2025, 709));

        Assert.Equal(0.1055m, Math.Round(picos.MedianaVariacaoAnual()!.Value, 4)); // 220/199
        Assert.Null(Serie((2025, 1)).MedianaVariacaoAnual());
    }

    [Fact]
    public void Detecta_salto_que_concentra_o_crescimento_num_ano_so()
    {
        var picos = Serie((2020, 199), (2021, 220), (2022, 232), (2023, 231), (2024, 321), (2025, 709));

        var salto = picos.DetectarSalto(variacaoMinima: 0.40m, participacaoMinima: 0.5m);

        Assert.NotNull(salto);
        Assert.Equal(2025, salto.Ano);
        Assert.Equal(1.2087m, Math.Round(salto.Taxa, 4)); // 709/321 - 1
    }

    [Fact]
    public void Detecta_queda_abrupta_tambem()
    {
        var serie = Serie((2020, 1000), (2021, 990), (2022, 1000), (2023, 400));

        var salto = serie.DetectarSalto(variacaoMinima: 0.40m, participacaoMinima: 0.5m);

        Assert.Equal(2023, salto!.Ano);
        Assert.True(salto.Taxa < 0);
    }

    [Fact]
    public void Crescimento_forte_e_constante_nao_e_salto()
    {
        // Cresce 30% todo ano: o ritmo é alto, mas não se concentra num ano.
        var serie = Serie((2020, 100), (2021, 130), (2022, 169), (2023, 219.7m), (2024, 285.61m));

        Assert.Null(serie.DetectarSalto(variacaoMinima: 0.40m, participacaoMinima: 0.5m));
    }

    [Fact]
    public void Variacao_grande_mas_compensada_nao_e_salto_da_tendencia()
    {
        // Sobe 60% e volta: o ano grande não explica a variação do período.
        var serie = Serie((2020, 100), (2021, 160), (2022, 100), (2023, 102));

        Assert.Null(serie.DetectarSalto(variacaoMinima: 0.40m, participacaoMinima: 0.5m));
    }

    [Fact]
    public void Periodo_descreve_primeiro_e_ultimo_ano()
    {
        Assert.Equal("2020–2025", Serie((2020, 1), (2025, 2)).Periodo);
        Assert.Equal("", Serie().Periodo);
    }
}
