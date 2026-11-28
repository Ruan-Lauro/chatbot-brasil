using Chatbot.Api.Models;

namespace Chatbot.Tests.Models;

public class PeriodoTests
{
    // Caso real: "De 2020 a 2026" virou anos = 6 (conta feita pela IA) e a análise foi de 2019 a 2025.
    [Theory]
    [InlineData(2020, 5, 2025, 5)]  // 2020–2025
    [InlineData(null, 5, 2025, 5)]  // sem ano citado: o período padrão
    [InlineData(null, 8, 2025, 8)]
    [InlineData(2024, 5, 2025, 2)]  // mínimo de 2 anos para ter tendência
    [InlineData(1990, 5, 2025, 15)] // máximo de 15
    public void Anos_a_partir_do_ano_inicial(int? desde, int anosPadrao, int ultimo, int esperado) =>
        Assert.Equal(esperado, Periodo.Anos(desde, anosPadrao, ultimo));

    [Fact]
    public void Ano_final_depois_do_ultimo_dado_avisa_ate_quando_vao_os_dados()
    {
        var aviso = Periodo.Aviso(2020, 2026, 2025);

        Assert.Equal("Você pediu de 2020 a 2026, mas os dados mais recentes da RAIS são de 2025: a análise vai de 2020 a 2025.", aviso);
    }

    [Fact]
    public void Ano_final_antes_do_ultimo_dado_avisa_que_a_analise_vai_ate_o_dado_mais_recente()
    {
        Assert.Equal("Você pediu de 2018 a 2022; a análise vai de 2018 até o dado mais recente da RAIS (2025).",
            Periodo.Aviso(2018, 2022, 2025));
    }

    [Fact]
    public void Ano_inicial_ajustado_pelo_limite_avisa()
    {
        Assert.Equal("Você pediu desde 2024; para ter tendência, a análise vai de 2023 a 2025.", Periodo.Aviso(2024, null, 2025));
    }

    [Theory]
    [InlineData(2020, null)]
    [InlineData(2020, 2025)]
    [InlineData(null, null)]
    public void Periodo_atendido_nao_gera_aviso(int? desde, int? ate) => Assert.Null(Periodo.Aviso(desde, ate, 2025));

    [Theory]
    [InlineData("De 2020 a 2026 o mercado de desenvolvedor cresceu?", 2020, 2026)]
    [InlineData("Como está o emprego de enfermeiro desde 2018?", 2018, null)]
    [InlineData("entre 2015 e 2020 o salário de advogado subiu?", 2015, 2020)]
    [InlineData("a partir de 2021, vale a pena ser médico?", 2021, null)]
    [InlineData("de 2019 até 2024 cresceu?", 2019, 2024)]
    public void Le_os_anos_citados_na_pergunta(string pergunta, int desde, int? ate) =>
        Assert.Equal<(int, int?)?>((desde, ate), Periodo.NaPergunta(pergunta));

    [Theory]
    [InlineData("Vale a pena ser enfermeiro nos últimos 10 anos?")]
    [InlineData("O CNPJ 00.000.000/0001-91 em 2025")]
    public void Sem_ano_inicial_na_pergunta_devolve_nulo(string pergunta) => Assert.Null(Periodo.NaPergunta(pergunta));
}
