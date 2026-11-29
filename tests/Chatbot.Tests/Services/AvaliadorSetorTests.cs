using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class AvaliadorSetorTests
{
    private static readonly Municipio JuizDeFora = new("3136702", "Juiz de Fora", "MG");
    private static readonly Setor Padaria = new("47211", "Comércio varejista de produtos de padaria", "G");
    private static readonly Setor Fabrica = new("10911", "Fabricação de produtos de panificação", "C");
    private readonly AvaliadorSetor _avaliador = new(new RegrasSetor());

    private static SerieTemporal Crescendo(decimal inicial, double taxaAnual, string nome = "Empregos formais") =>
        new(nome, "x", Enumerable.Range(0, 6)
            .Select(i => new PontoSerie(2020 + i, Math.Round(inicial * (decimal)Math.Pow(1 + taxaAnual, i), 4))));

    private static SerieEmprego Emprego(decimal vinculos, double crescimento, decimal salario = 2000) =>
        new(Crescendo(vinculos, crescimento), Crescendo(salario, 0.05, "Salário médio mensal"));

    private static SerieTemporal Fixa(decimal valor, int ano = 2025) => new("x", "x", [new PontoSerie(ano, valor)]);

    /// <summary>
    /// Cidade de 500 mil habitantes com 2.000 empregos no setor (250 hab./emprego);
    /// Brasil com 200 milhões e 1 milhão de empregos (200 hab./emprego); PIB por habitante igual ao do Brasil.
    /// </summary>
    private static DadosSetor Cenario(
        Setor? setor = null, SerieEmprego? local = null, decimal populacao = 500_000, decimal pibLocal = 25_000_000_000m) => new(
        setor ?? Padaria, JuizDeFora, Anos: 5,
        Local: local ?? Emprego(2000 / (decimal)Math.Pow(1.04, 5), 0.04),
        Superior: Emprego(30000, 0.03),
        Brasil: Emprego(1_000_000 / (decimal)Math.Pow(1.02, 5), 0.02),
        TotalLocal: Emprego(150000, 0.02),
        TotalBrasil: Emprego(60_000_000, 0.02),
        PopulacaoLocal: Fixa(populacao), PopulacaoBrasil: Fixa(200_000_000),
        PibLocal: Fixa(pibLocal, 2023), PibBrasil: Fixa(10_000_000_000_000m, 2023),
        FonteRais: "RAIS", FontePopulacao: "IBGE", FontePib: "IBGE PIB");

    private static Indicador Ind(Avaliacao a, string codigo) => a.Indicadores.Single(i => i.Codigo == codigo);

    [Fact]
    public void Setor_crescendo_com_espaco_e_verde()
    {
        // crescimento 4% (+2) + 250 vs 200 hab./emprego (1,25×: 0) + renda igual ao Brasil (0)
        var avaliacao = _avaliador.Avaliar(Cenario());

        var v = avaliacao.Veredito!;
        Assert.Equal(NivelVeredito.Verde, v.Nivel);
        Assert.Equal(2, v.Pontos);
        Assert.Equal(Confianca.Alta, v.Confianca);
        Assert.Equal(2, Ind(avaliacao, "crescimento_anual_emprego").Pontos);
    }

    [Fact]
    public void Setor_encolhendo_e_vermelho()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(2000, -0.03)));

        Assert.Equal(NivelVeredito.Vermelho, avaliacao.Veredito!.Nivel);
    }

    [Theory]
    [InlineData(800_000, 1)]   // 400 hab./emprego, 2× o Brasil: espaço
    [InlineData(500_000, 0)]   // 250, 1,25×: parecido
    [InlineData(200_000, -1)]  // 100, 0,5×: muita oferta para a população
    public void Habitantes_por_emprego_comparado_com_o_Brasil(decimal populacao, int pontos)
    {
        var avaliacao = _avaliador.Avaliar(Cenario(populacao: populacao));

        var indicador = Ind(avaliacao, "habitantes_por_emprego");
        Assert.Equal(pontos, indicador.Pontos);
        Assert.Contains("Brasil", indicador.Interpretacao);
        Assert.NotNull(Ind(avaliacao, "habitantes_por_emprego_brasil").Valor);
    }

    [Theory]
    [InlineData(40_000_000_000, 1)]   // R$ 80 mil por habitante, 1,6× o Brasil
    [InlineData(25_000_000_000, 0)]   // R$ 50 mil, igual
    [InlineData(10_000_000_000, -1)]  // R$ 20 mil, 0,4×
    public void Renda_do_lugar_comparada_com_o_Brasil(decimal pib, int pontos)
    {
        var avaliacao = _avaliador.Avaliar(Cenario(pibLocal: pib));

        var indicador = Ind(avaliacao, "pib_per_capita");
        Assert.Equal(pontos, indicador.Pontos);
        Assert.Equal(pib / 500_000, indicador.Valor);
    }

    [Fact]
    public void Industria_nao_usa_populacao_nem_renda_e_sim_a_concentracao()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(setor: Fabrica));

        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo is "habitantes_por_emprego" or "pib_per_capita");
        Assert.NotNull(Ind(avaliacao, "quociente_locacional").Pontos);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("vende para fora", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Brasil_inteiro_usa_so_a_tendencia()
    {
        var dados = Cenario() with { Area = Localidade.Brasil, Local = Emprego(1_000_000, 0.02) };

        var avaliacao = _avaliador.Avaliar(dados);

        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Pontos is not null && i.Codigo != "crescimento_anual_emprego");
        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
    }

    [Fact]
    public void Sem_populacao_o_indicador_fica_sem_dado_e_a_confianca_cai()
    {
        var avaliacao = _avaliador.Avaliar(Cenario() with { PopulacaoLocal = null });

        Assert.Equal(StatusDado.SemDado, Ind(avaliacao, "habitantes_por_emprego").Status);
        Assert.Equal(Confianca.Media, avaliacao.Veredito!.Confianca);
    }

    [Fact]
    public void Sem_empregos_no_setor_nao_ha_dados_suficientes()
    {
        var avaliacao = _avaliador.Avaliar(Cenario() with { Local = null });

        Assert.False(avaliacao.DadosSuficientes);
        Assert.Contains("setor", avaliacao.MotivoSemDados);
    }

    [Fact]
    public void Poucos_empregos_no_setor_usa_a_tendencia_do_estado_com_confianca_baixa()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(20, 0.10)));

        Assert.Equal(Confianca.Baixa, avaliacao.Veredito!.Confianca);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("poucos empregos"));
    }

    [Fact]
    public void Sempre_avisa_que_nao_e_recomendacao_de_investimento()
    {
        var avaliacao = _avaliador.Avaliar(Cenario());

        Assert.Contains(avaliacao.Avisos, a => a.Contains("não é recomendação de investimento"));
        Assert.Contains(avaliacao.Avisos, a => a.Contains("RAIS"));
    }

    [Fact]
    public void Salario_do_setor_e_informativo()
    {
        var indicador = Ind(_avaliador.Avaliar(Cenario()), "salario_medio");

        Assert.Null(indicador.Pontos);
        Assert.NotNull(indicador.Valor);
    }

    [Fact]
    public void PIB_por_habitante_aparece_em_reais_inteiros()
    {
        var frase = Ind(_avaliador.Avaliar(Cenario(pibLocal: 20_555_555_555m)), "pib_per_capita").Interpretacao!;

        Assert.Contains("R$ 41.111 por ano", frase);
    }

    [Fact]
    public void Saldo_do_CAGED_do_setor_entra_como_motivo_sem_pontos()
    {
        var momento = ResultadoFonte<MomentoEmprego>.Sucesso(new MomentoEmprego(202510, 202609, 500, 450), "Novo CAGED", DateTimeOffset.UnixEpoch);

        var sem = _avaliador.Avaliar(Cenario());
        var com = _avaliador.Avaliar(Cenario() with { MomentoLocal = momento });

        Assert.Equal(sem.Veredito!.Pontos, com.Veredito!.Pontos);
        var indicador = com.Indicadores.Single(i => i.Codigo == "saldo_12_meses");
        Assert.Equal(50, indicador.Valor);
        Assert.Contains(com.Veredito.Motivos, m => m.StartsWith("Nos últimos 12 meses"));
    }

    // ---- CEMPRE: quantos estabelecimentos do ramo existem (pedido: negócio genérico demais) ----

    private static DadosEstabelecimentos Estab(decimal u2022, decimal u2024, decimal pessoal2024) => new(
        new SerieTemporal("Estabelecimentos", "unidades", [new PontoSerie(2022, u2022), new PontoSerie(2024, u2024)]),
        new SerieTemporal("Pessoal ocupado", "pessoas", [new PontoSerie(2024, pessoal2024)]),
        new SerieTemporal("Assalariados", "pessoas", [new PontoSerie(2024, pessoal2024 / 2)]));

    private static DadosSetor ComEstabelecimentos(DadosEstabelecimentos local, DadosEstabelecimentos brasil) =>
        Cenario() with { EstabelecimentosLocal = local, EstabelecimentosBrasil = brasil, FonteEstabelecimentos = "CEMPRE" };

    [Fact]
    public void Concorrencia_passa_a_ser_habitantes_por_estabelecimento_comparado_com_o_Brasil()
    {
        // Cidade: 500 mil hab. / 100 lojas = 5.000; Brasil: 200 milhões / 100 mil = 2.000 → poucas lojas: +1.
        var a = _avaliador.Avaliar(ComEstabelecimentos(Estab(90, 100, 300), Estab(95_000, 100_000, 400_000)));

        var lojas = Ind(a, "habitantes_por_estabelecimento");
        Assert.Equal(5000, lojas.Valor);
        Assert.Equal(1, lojas.Pontos);
        Assert.Contains("500.000 habitantes", lojas.Calculo);
        Assert.Null(Ind(a, "habitantes_por_emprego").Pontos); // vira só informação, para não contar duas vezes
        Assert.Contains(a.Veredito!.Motivos, m => m.Contains("100 estabelecimentos") && m.Contains("90 em 2022"));
        Assert.DoesNotContain(a.Veredito.Motivos, m => m.StartsWith("Em Juiz de Fora (MG) há 250 habitantes"));
    }

    [Fact]
    public void Muitas_lojas_para_a_populacao_e_concorrencia_alta()
    {
        // 500 mil / 500 = 1.000 hab. por loja; Brasil 2.000 → muitas lojas: −1.
        var a = _avaliador.Avaliar(ComEstabelecimentos(Estab(500, 500, 1000), Estab(100_000, 100_000, 400_000)));

        Assert.Equal(-1, Ind(a, "habitantes_por_estabelecimento").Pontos);
        Assert.Contains(a.Veredito!.Motivos, m => m.Contains("muitos estabelecimentos para o tamanho da população"));
    }

    [Fact]
    public void Tamanho_medio_dos_estabelecimentos_conta_os_donos()
    {
        var a = _avaliador.Avaliar(ComEstabelecimentos(Estab(90, 100, 300), Estab(95_000, 100_000, 400_000)));

        var tamanho = Ind(a, "pessoas_por_estabelecimento");
        Assert.Equal(3.0m, tamanho.Valor);
        Assert.Contains(a.Veredito!.Motivos, m => m.Contains("3,0 pessoas por estabelecimento") && m.Contains("4,0"));
    }

    [Fact]
    public void Sem_CEMPRE_a_concorrencia_continua_por_habitantes_por_emprego()
    {
        var a = _avaliador.Avaliar(Cenario());

        Assert.NotNull(Ind(a, "habitantes_por_emprego").Pontos);
        Assert.DoesNotContain(a.Indicadores, i => i.Codigo == "habitantes_por_estabelecimento");
    }
}
