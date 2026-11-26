using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class AvaliadorCarreiraTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");
    private static readonly Ocupacao Enfermagem = new("3222", "Técnicos e auxiliares de enfermagem");
    private readonly AvaliadorCarreira _avaliador = new(new RegrasCarreira());

    /// <summary>Série que cresce a uma taxa fixa por ano, de 2020 a 2025.</summary>
    private static SerieTemporal Crescendo(decimal inicial, double taxaAnual, string nome = "Empregos formais") =>
        new(nome, "x", Enumerable.Range(0, 6)
            .Select(i => new PontoSerie(2020 + i, Math.Round(inicial * (decimal)Math.Pow(1 + taxaAnual, i), 4))));

    private static SerieEmprego Emprego(decimal vinculos, double crescimento, decimal salario, double crescimentoSalario) =>
        new(Crescendo(vinculos, crescimento), Crescendo(salario, crescimentoSalario, "Salário médio mensal"));

    /// <summary>Cenário base: ocupação local saudável, com todos os dados disponíveis.</summary>
    private static DadosCarreira Cenario(
        SerieEmprego? local = null,
        SerieEmprego? estado = null,
        SerieEmprego? totalLocal = null,
        SerieTemporal? ipca = null,
        bool semIpca = false) => new(
        Enfermagem, JuizDeFora, Anos: 5,
        Local: local ?? Emprego(5000, 0.05, 3300, 0.06),
        Estado: estado ?? Emprego(100000, 0.04, 3000, 0.05),
        Brasil: Emprego(1000000, 0.02, 3100, 0.05),
        TotalLocal: totalLocal ?? Emprego(150000, 0.02, 2700, 0.05),
        TotalBrasil: Emprego(60000000, 0.02, 3500, 0.05),
        Ipca: semIpca ? null : ipca ?? Crescendo(6000, 0.045, "IPCA"),
        FonteRais: "RAIS", FonteIpca: "IPCA");

    private static Indicador Ind(Avaliacao a, string codigo) => a.Indicadores.Single(i => i.Codigo == codigo);

    [Fact]
    public void Ocupacao_crescendo_bem_paga_e_concentrada_na_cidade_e_verde_com_confianca_alta()
    {
        var avaliacao = _avaliador.Avaliar(Cenario());

        Assert.True(avaliacao.DadosSuficientes);
        var veredito = avaliacao.Veredito!;
        Assert.Equal(NivelVeredito.Verde, veredito.Nivel);
        Assert.Equal("Boa aposta", veredito.Rotulo);
        Assert.Equal(Confianca.Alta, veredito.Confianca);
        // crescimento 5% (+2) + salário 122% da cidade (+1) + ganho real 1,4% (+1) + QL 1,33 (+1)
        Assert.Equal(5, veredito.Pontos);
    }

    [Fact]
    public void Emprego_encolhendo_e_salario_baixo_e_vermelho()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(5000, -0.04, 2000, 0.03)));

        Assert.Equal(NivelVeredito.Vermelho, avaliacao.Veredito!.Nivel);
        Assert.Equal("Cuidado", avaliacao.Veredito.Rotulo);
    }

    [Fact]
    public void Crescimento_fraco_e_salario_na_media_e_amarelo()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(4000, 0.01, 2700, 0.045)));

        Assert.Equal(NivelVeredito.Amarelo, avaliacao.Veredito!.Nivel);
        Assert.Equal("Depende", avaliacao.Veredito.Rotulo);
    }

    [Theory]
    [InlineData(0.035, 2)]   // acima de 3% ao ano
    [InlineData(0.03, 1)]    // exatamente 3%: ainda é "crescimento moderado"
    [InlineData(0.0, 1)]     // estável
    [InlineData(-0.01, -2)]  // encolhendo
    public void Pontos_da_tendencia_do_emprego(double crescimento, int pontosEsperados)
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(5000, crescimento, 2700, 0.045)));

        Assert.Equal(pontosEsperados, Ind(avaliacao, "crescimento_anual_emprego").Pontos);
    }

    [Fact]
    public void Indicadores_mostram_valores_calculados()
    {
        var avaliacao = _avaliador.Avaliar(Cenario());

        Assert.Equal(5.0m, Ind(avaliacao, "crescimento_anual_emprego").Valor);
        Assert.Equal(2.0m, Ind(avaliacao, "crescimento_anual_emprego_brasil").Valor);
        Assert.Equal(1.4m, Ind(avaliacao, "crescimento_real_salario").Valor);
        Assert.Equal(StatusDado.Ok, Ind(avaliacao, "quociente_locacional").Status);
    }

    [Fact]
    public void Motivos_explicam_a_nota_em_portugues_simples()
    {
        var motivos = _avaliador.Avaliar(Cenario()).Veredito!.Motivos;

        Assert.Contains(motivos, m => m.Contains("5,0% ao ano") && m.Contains("Brasil"));
        Assert.Contains(motivos, m => m.Contains("acima da média da cidade"));
        Assert.Contains(motivos, m => m.Contains("inflação"));
    }

    [Theory]
    // cidade,   Brasil,  frase esperada
    [InlineData(0.05, 0.02, "Empregos crescendo 5,0% ao ano em Juiz de Fora (MG), mais que a média do Brasil (2,0% ao ano).")]
    [InlineData(0.01, 0.02, "Empregos crescendo 1,0% ao ano em Juiz de Fora (MG), menos que a média do Brasil (2,0% ao ano).")]
    [InlineData(0.02, -0.03, "Empregos crescendo 2,0% ao ano em Juiz de Fora (MG), enquanto no Brasil diminuem 3,0% ao ano.")]
    [InlineData(-0.01, 0.02, "Empregos diminuindo 1,0% ao ano em Juiz de Fora (MG), enquanto no Brasil crescem 2,0% ao ano.")]
    [InlineData(-0.05, -0.02, "Empregos diminuindo 5,0% ao ano em Juiz de Fora (MG), mais rápido que no Brasil (2,0% ao ano).")]
    [InlineData(-0.01, -0.02, "Empregos diminuindo 1,0% ao ano em Juiz de Fora (MG), mais devagar que no Brasil (2,0% ao ano).")]
    public void Comparacao_com_o_Brasil_e_escrita_sem_ambiguidade(double cidade, double brasil, string esperado)
    {
        var dados = Cenario(local: Emprego(5000, cidade, 2700, 0.045)) with { Brasil = Emprego(1000000, brasil, 3100, 0.05) };

        var avaliacao = _avaliador.Avaliar(dados);

        Assert.Contains(esperado, avaliacao.Veredito!.Motivos);
    }

    /// <summary>Série real de técnicos de enfermagem em Picos (PI), RAIS 2020–2025.</summary>
    private static SerieEmprego Picos() => new(
        new SerieTemporal("Empregos formais", "vínculos",
            [new(2020, 199), new(2021, 220), new(2022, 232), new(2023, 231), new(2024, 321), new(2025, 709)]),
        new SerieTemporal("Salário médio mensal", "R$",
            [new(2020, 1471), new(2021, 1714), new(2022, 1912), new(2023, 2601), new(2024, 2924), new(2025, 3055)]));

    [Fact]
    public void Salto_num_ano_so_pontua_pelo_ritmo_tipico_e_avisa()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Picos()));

        var tendencia = Ind(avaliacao, "crescimento_anual_emprego");
        Assert.Equal(28.9m, tendencia.Valor);   // o número do período continua visível
        Assert.Equal(2, tendencia.Pontos);      // ritmo típico 10,6% ainda é forte
        Assert.Contains("2025", tendencia.Interpretacao);
        Assert.Contains("120,9%", tendencia.Interpretacao);
        Assert.Contains("pontual", tendencia.Interpretacao);
        Assert.Contains("10,6% ao ano", tendencia.Interpretacao);
        Assert.Equal(10.6m, Ind(avaliacao, "crescimento_tipico_emprego").Valor);
    }

    [Fact]
    public void Salto_derruba_a_confianca_para_no_maximo_media()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Picos()));

        Assert.Equal(Confianca.Media, avaliacao.Veredito!.Confianca);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("salto", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Salto_de_salario_num_ano_so_tambem_e_explicado()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Picos()));

        var ganho = Ind(avaliacao, "crescimento_real_salario");
        Assert.Contains("2023", ganho.Interpretacao);
        Assert.Contains("pontual", ganho.Interpretacao);
    }

    [Fact]
    public void Queda_abrupta_num_ano_so_pontua_pelo_ritmo_tipico()
    {
        var queda = new SerieEmprego(
            new SerieTemporal("Empregos formais", "vínculos",
                [new(2020, 1000), new(2021, 1030), new(2022, 1060), new(2023, 1090), new(2024, 1120), new(2025, 500)]),
            Crescendo(3300, 0.06, "Salário médio mensal"));

        var tendencia = Ind(_avaliador.Avaliar(Cenario(local: queda)), "crescimento_anual_emprego");

        Assert.True(tendencia.Valor < 0);
        Assert.Equal(1, tendencia.Pontos); // antes do tombo crescia ~2,9% ao ano
        Assert.Contains("queda", tendencia.Interpretacao);
    }

    [Fact]
    public void Ser_polo_de_uma_profissao_que_esta_encolhendo_nao_conta_como_vantagem()
    {
        // Ocupação concentrada na cidade (QL alto), mas perdendo empregos todo ano.
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(5000, -0.05, 2700, 0.045)));

        var concentracao = Ind(avaliacao, "quociente_locacional");
        Assert.True(concentracao.Valor >= 1.2m);
        Assert.Equal(0, concentracao.Pontos);
        Assert.Contains("diminuindo", concentracao.Interpretacao);
    }

    [Fact]
    public void Poucos_empregos_na_cidade_usa_a_tendencia_do_estado_e_baixa_a_confianca()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(
            local: Emprego(5, 0.20, 3000, 0.05),          // 5 vagas crescendo 20%: enganoso
            estado: Emprego(100000, -0.01, 3000, 0.05))); // o estado está encolhendo

        Assert.Equal(Confianca.Baixa, avaliacao.Veredito!.Confianca);
        var tendencia = Ind(avaliacao, "crescimento_anual_emprego");
        Assert.Equal(-1.0m, tendencia.Valor);
        Assert.Contains("MG", tendencia.Nome);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("poucos empregos", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Sem_IPCA_o_ganho_real_fica_sem_dado_e_a_confianca_cai_para_media()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(semIpca: true));

        Assert.Equal(StatusDado.SemDado, Ind(avaliacao, "crescimento_real_salario").Status);
        Assert.Null(Ind(avaliacao, "crescimento_real_salario").Pontos);
        Assert.Equal(Confianca.Media, avaliacao.Veredito!.Confianca);
    }

    [Fact]
    public void Sem_dados_da_ocupacao_na_cidade_nao_da_veredito()
    {
        var dados = Cenario() with { Local = null };

        var avaliacao = _avaliador.Avaliar(dados);

        Assert.False(avaliacao.DadosSuficientes);
        Assert.Null(avaliacao.Veredito);
        Assert.False(string.IsNullOrWhiteSpace(avaliacao.MotivoSemDados));
    }

    [Fact]
    public void Sempre_avisa_que_ainda_nao_avalia_formados_na_area()
    {
        var avisos = _avaliador.Avaliar(Cenario()).Avisos;

        Assert.Contains(avisos, a => a.Contains("formam", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(avisos, a => a.Contains("formais"));
    }
}
