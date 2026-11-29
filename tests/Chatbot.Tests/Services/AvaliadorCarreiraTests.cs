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
        Superior: estado ?? Emprego(100000, 0.04, 3000, 0.05),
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
    public void Sobe_e_desce_nao_e_salto_quando_o_ritmo_tipico_e_maior_que_a_media()
    {
        // Enfermeiros em Picos (salário real, R$ de 2025): +29%, +21%, +13%, −11%, −15%.
        // O maior ano "explica" a variação total, mas não a infla: a mediana (12,7%) é maior que a média (6,1%).
        var salario = new SerieTemporal("Salário médio mensal", "R$",
        [
            new PontoSerie(2020, 4031.97m), new PontoSerie(2021, 5202.82m), new PontoSerie(2022, 6316.68m),
            new PontoSerie(2023, 7118.22m), new PontoSerie(2024, 6340.91m), new PontoSerie(2025, 5413.47m),
        ]);
        var local = new SerieEmprego(Crescendo(5000, 0.05), salario);

        var avaliacao = _avaliador.Avaliar(Cenario(local: local, ipca: Crescendo(6000, 0.0, "IPCA")));

        var ganho = Ind(avaliacao, "crescimento_real_salario");
        Assert.DoesNotContain("se concentra", ganho.Interpretacao);
        Assert.Equal(1, ganho.Pontos);
        Assert.DoesNotContain(avaliacao.Avisos, a => a.Contains("salto"));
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

    // ---- Fase 3: formação (Censo da Educação Superior) ----

    private static readonly Ocupacao Enfermeiros = new("2235", "Enfermeiros e afins");

    /// <summary>Estado com 100 mil empregos na área em 2024 (série de 2020 a 2025, crescendo 4% ao ano).</summary>
    private static ResultadoFonte<DadosFormacao> Formacao(
        decimal concluintesEstado, decimal concluintesBrasil = 50000, IReadOnlyList<OfertaPublica>? publicas = null, int cidadesNoEstado = 3) =>
        ResultadoFonte<DadosFormacao>.Sucesso(
            new DadosFormacao(2024, ["Enfermagem"], concluintesEstado, concluintesBrasil, publicas ?? [], cidadesNoEstado),
            "INEP", DateTimeOffset.UnixEpoch);

    private static decimal EmpregosEstadoEm2024 => Math.Round(100000 * (decimal)Math.Pow(1.04, 4), 4);

    private static DadosCarreira ComFormacao(ResultadoFonte<DadosFormacao>? formacao) =>
        Cenario() with { Ocupacao = Enfermeiros, Formacao = formacao };

    /// <summary>Formados no estado ano a ano, de 2020 a 2024.</summary>
    private static ResultadoFonte<DadosFormacao> FormacaoComHistorico(decimal em2020, decimal em2024)
    {
        var historico = new SerieTemporal("Formados", "pessoas",
            [new PontoSerie(2020, em2020), new PontoSerie(2022, (em2020 + em2024) / 2), new PontoSerie(2024, em2024)]);
        return ResultadoFonte<DadosFormacao>.Sucesso(
            new DadosFormacao(2024, ["Enfermagem"], em2024, 50000, [], 3) { HistoricoArea = historico },
            "INEP", DateTimeOffset.UnixEpoch);
    }

    [Fact]
    public void Formados_crescendo_mais_que_os_empregos_avisa_que_a_concorrencia_tende_a_aumentar()
    {
        // Formados +50% de 2020 a 2024; empregos do estado +17% (4% ao ano)
        var avaliacao = _avaliador.Avaliar(ComFormacao(FormacaoComHistorico(2000, 3000)));

        var evolucao = Ind(avaliacao, "variacao_formados");
        Assert.Equal(50.0m, evolucao.Valor);
        Assert.Null(evolucao.Pontos); // informativo: não muda o veredito
        Assert.Contains("2020", evolucao.Interpretacao);
        Assert.Contains("tende a aumentar", evolucao.Interpretacao);
        Assert.Contains(avaliacao.Veredito!.Motivos, m => m.Contains("tende a aumentar"));
    }

    [Fact]
    public void Formados_estaveis_com_empregos_crescendo_avisa_que_a_concorrencia_tende_a_diminuir()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(FormacaoComHistorico(2000, 2000)));

        Assert.Contains("tende a diminuir", Ind(avaliacao, "variacao_formados").Interpretacao);
    }

    [Fact]
    public void Formados_e_empregos_no_mesmo_ritmo()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(FormacaoComHistorico(2000, 2400)));

        Assert.Contains("mesmo ritmo", Ind(avaliacao, "variacao_formados").Interpretacao);
    }

    [Fact]
    public void Salto_nos_empregos_impede_concluir_sobre_a_concorrencia()
    {
        // Empregos do estado quase dobram em 2023: a comparação com os formados não vale.
        var vinculos = new SerieTemporal("Empregos formais", "x",
            [new PontoSerie(2020, 100000), new PontoSerie(2021, 101000), new PontoSerie(2022, 102000),
             new PontoSerie(2023, 200000), new PontoSerie(2024, 202000), new PontoSerie(2025, 204000)]);
        var estado = new SerieEmprego(vinculos, Crescendo(3000, 0.05, "Salário médio mensal"));
        var dados = Cenario(estado: estado) with { Ocupacao = Enfermeiros, Formacao = FormacaoComHistorico(2000, 2000) };

        var frase = Ind(_avaliador.Avaliar(dados), "variacao_formados").Interpretacao!;

        Assert.Contains("salto", frase);
        Assert.Contains("2023", frase);
        Assert.DoesNotContain("tende a", frase);
    }

    [Fact]
    public void Sem_historico_de_formados_nao_ha_indicador_de_evolucao()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000)));

        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo == "variacao_formados");
    }

    [Fact]
    public void Indicador_de_evolucao_dos_formados_nao_conta_na_confianca()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(FormacaoComHistorico(2000, 3000)));

        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
        Assert.Equal(_avaliador.Avaliar(ComFormacao(Formacao(3000))).Veredito!.Pontos, avaliacao.Veredito.Pontos);
    }

    [Fact]
    public void Poucos_formados_para_as_vagas_do_estado_soma_ponto()
    {
        // 2.000 formados para ~117 mil empregos: 1,7 por 100 empregos
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000)));

        var pressao = Ind(avaliacao, "formados_por_100_empregos");
        Assert.Equal(1, pressao.Pontos);
        Assert.Equal(Math.Round(2000 / EmpregosEstadoEm2024 * 100, 1), pressao.Valor);
        Assert.Contains(avaliacao.Veredito!.Motivos, m => m.Contains("se formam", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Muitos_formados_para_as_vagas_do_estado_tira_ponto()
    {
        // 20.000 formados para ~117 mil empregos: 17 por 100 empregos
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(20000)));

        var pressao = Ind(avaliacao, "formados_por_100_empregos");
        Assert.Equal(-1, pressao.Pontos);
        Assert.Contains("concorrência", pressao.Interpretacao, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Pressao_de_formados_compara_com_o_Brasil()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(8000)));

        Assert.Contains("Brasil", Ind(avaliacao, "formados_por_100_empregos").Interpretacao);
        Assert.NotNull(Ind(avaliacao, "formados_por_100_empregos_brasil").Valor);
    }

    [Fact]
    public void Profissao_que_forma_muito_mais_que_as_vagas_formais_do_pais_ganha_alerta()
    {
        // Ex.: Direito, com ~77 formados por 100 empregos formais no Brasil (muitos autônomos).
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000, concluintesBrasil: 700000)));

        Assert.Contains("autônoma", Ind(avaliacao, "formados_por_100_empregos").Interpretacao);
    }

    [Fact]
    public void Curso_publico_na_cidade_aparece_nos_motivos()
    {
        var publicas = new[] { new OfertaPublica("Universidade Federal de Juiz de Fora", "Enfermagem", "Juiz de Fora", true) };

        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000, publicas: publicas)));

        Assert.Contains(avaliacao.Veredito!.Motivos, m => m.Contains("Universidade Federal de Juiz de Fora"));
        Assert.Equal(1, Ind(avaliacao, "cursos_publicos_cidade").Valor);
        Assert.Null(Ind(avaliacao, "cursos_publicos_cidade").Pontos); // estudar de graça ajuda, mas não muda o mercado
    }

    [Fact]
    public void Muitos_cursos_viram_um_resumo_curto()
    {
        var formacao = ResultadoFonte<DadosFormacao>.Sucesso(
            new DadosFormacao(2024, ["História", "Letras", "Matemática", "Biologia", "Física"], 2000, 50000, [], 3),
            "INEP", DateTimeOffset.UnixEpoch);

        var frase = Ind(_avaliador.Avaliar(ComFormacao(formacao)), "formados_por_100_empregos").Interpretacao;

        Assert.Contains("História, Letras, Matemática e mais 2 cursos", frase);
        Assert.DoesNotContain("Física", frase);
    }

    [Fact]
    public void Sem_curso_publico_na_cidade_diz_quantas_cidades_do_estado_tem()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000, cidadesNoEstado: 4)));

        Assert.Contains(avaliacao.Veredito!.Motivos, m => m.Contains("4 cidades"));
    }

    [Fact]
    public void Com_formacao_avaliada_nao_avisa_mais_que_falta_avaliar_formados()
    {
        var avaliacao = _avaliador.Avaliar(ComFormacao(Formacao(2000)));

        Assert.DoesNotContain(avaliacao.Avisos, a => a.Contains("Ainda não avaliamos"));
        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("formais"));
    }

    [Fact]
    public void Ocupacao_sem_curso_superior_nao_perde_confianca_e_explica_o_motivo()
    {
        // Técnicos de enfermagem se formam no ensino médio técnico, que o Censo Superior não cobre.
        var avaliacao = _avaliador.Avaliar(Cenario() with { Formacao = null });

        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo == "formados_por_100_empregos");
        Assert.Contains(avaliacao.Avisos, a => a.Contains("curso superior", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Formacao_sem_dado_vira_indicador_sem_dado_e_confianca_media()
    {
        var semDado = ResultadoFonte<DadosFormacao>.SemDado("Censo da Educação Superior não importado.", "INEP", DateTimeOffset.UnixEpoch);

        var avaliacao = _avaliador.Avaliar(ComFormacao(semDado));

        var pressao = Ind(avaliacao, "formados_por_100_empregos");
        Assert.Equal(StatusDado.SemDado, pressao.Status);
        Assert.Null(pressao.Pontos);
        Assert.Equal(Confianca.Media, avaliacao.Veredito!.Confianca);
    }

    // ---- Estado, região e Brasil (não só cidade) ----

    private static readonly Localidade Piaui = Geografia.Estado("PI")!.Localidade;
    private static readonly Localidade Nordeste = Geografia.Regiao("Nordeste")!.Localidade;

    /// <summary>Pergunta sobre uma área maior: a série "local" é a da área e a de cima é o Brasil.</summary>
    private static DadosCarreira NaArea(Localidade area, ResultadoFonte<DadosFormacao>? formacao = null)
    {
        var brasil = Emprego(1000000, 0.02, 3100, 0.05);
        var ehBrasil = area.Nivel == NivelLocalidade.Brasil;
        return new DadosCarreira(
            Enfermeiros, area, Anos: 5,
            Local: ehBrasil ? brasil : Emprego(30000, 0.05, 3300, 0.06),
            Superior: ehBrasil ? null : brasil,
            Brasil: brasil,
            TotalLocal: ehBrasil ? Emprego(60000000, 0.02, 3500, 0.05) : Emprego(900000, 0.02, 2700, 0.05),
            TotalBrasil: Emprego(60000000, 0.02, 3500, 0.05),
            Ipca: Crescendo(6000, 0.045, "IPCA"),
            FonteRais: "RAIS", FonteIpca: "IPCA", Formacao: formacao);
    }

    [Fact]
    public void Estado_e_comparado_com_o_Brasil()
    {
        var avaliacao = _avaliador.Avaliar(NaArea(Piaui));

        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
        Assert.Contains("em PI", Ind(avaliacao, "crescimento_anual_emprego").Interpretacao);
        Assert.Contains("do estado", Ind(avaliacao, "salario_vs_media_cidade").Interpretacao);
        Assert.StartsWith("O estado", Ind(avaliacao, "quociente_locacional").Interpretacao);
    }

    [Fact]
    public void Regiao_usa_a_preposicao_certa()
    {
        var avaliacao = _avaliador.Avaliar(NaArea(Nordeste));

        Assert.Contains("no Nordeste", Ind(avaliacao, "crescimento_anual_emprego").Interpretacao);
        Assert.StartsWith("A região", Ind(avaliacao, "quociente_locacional").Interpretacao);
    }

    [Fact]
    public void Brasil_nao_se_compara_com_ele_mesmo()
    {
        var avaliacao = _avaliador.Avaliar(NaArea(Localidade.Brasil));

        Assert.True(avaliacao.DadosSuficientes);
        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo == "quociente_locacional");
        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo == "crescimento_anual_emprego_brasil");
        var tendencia = Ind(avaliacao, "crescimento_anual_emprego").Interpretacao!;
        Assert.Contains("no Brasil", tendencia);
        Assert.DoesNotContain("média do Brasil", tendencia);
        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca); // os 3 indicadores que se aplicam
    }

    [Fact]
    public void Formacao_no_estado_lista_cidades_para_estudar_de_graca()
    {
        var formacao = ResultadoFonte<DadosFormacao>.Sucesso(
            new DadosFormacao(2024, ["Enfermagem"], 1200, 50000, [], 12, ["Teresina", "Picos", "Parnaíba", "Floriano"]),
            "INEP", DateTimeOffset.UnixEpoch);

        var avaliacao = _avaliador.Avaliar(NaArea(Piaui, formacao));

        Assert.NotNull(Ind(avaliacao, "formados_por_100_empregos").Pontos);
        Assert.Contains(avaliacao.Veredito!.Motivos, m => m.Contains("12 cidades de PI, como Teresina, Picos e Parnaíba"));
        Assert.Equal(12, Ind(avaliacao, "cidades_com_curso_publico").Valor);
    }

    [Fact]
    public void Formacao_no_Brasil_e_informativa_sem_pontos()
    {
        var formacao = ResultadoFonte<DadosFormacao>.Sucesso(
            new DadosFormacao(2024, ["Enfermagem"], 50000, 50000, [], 500, ["São Paulo"]), "INEP", DateTimeOffset.UnixEpoch);

        var avaliacao = _avaliador.Avaliar(NaArea(Localidade.Brasil, formacao));

        var pressao = Ind(avaliacao, "formados_por_100_empregos");
        Assert.Null(pressao.Pontos);
        Assert.StartsWith("No Brasil se formam", pressao.Interpretacao);
        Assert.Contains("não indica muita nem pouca concorrência", pressao.Interpretacao);
        Assert.Equal(Confianca.Alta, avaliacao.Veredito!.Confianca);
    }

    [Fact]
    public void Estado_com_poucos_empregos_usa_a_tendencia_do_Brasil()
    {
        var dados = NaArea(Piaui) with { Local = Emprego(10, 0.10, 3000, 0.05) }; // 16 empregos em 2025

        var avaliacao = _avaliador.Avaliar(dados);

        Assert.Contains("no Brasil", Ind(avaliacao, "crescimento_anual_emprego").Nome);
        Assert.Contains(avaliacao.Avisos, a => a.Contains("tendência considerada é a do Brasil"));
    }

    // ---- Fase 5: momento atual (CAGED) ----

    private static ResultadoFonte<MomentoEmprego> Momento(int adm, int desl) =>
        ResultadoFonte<MomentoEmprego>.Sucesso(new MomentoEmprego(202510, 202609, adm, desl), "Novo CAGED", DateTimeOffset.UnixEpoch);

    [Fact]
    public void Saldo_dos_ultimos_12_meses_entra_como_motivo_sem_mudar_os_pontos()
    {
        var sem = _avaliador.Avaliar(Cenario());
        var com = _avaliador.Avaliar(Cenario() with { MomentoLocal = Momento(1200, 1000) });

        Assert.Equal(sem.Veredito!.Pontos, com.Veredito!.Pontos);
        Assert.Null(Ind(com, "saldo_12_meses").Pontos);
        Assert.Contains(com.Veredito.Motivos, m => m.StartsWith("Nos últimos 12 meses") && m.Contains("em Juiz de Fora"));
        Assert.Contains(com.Avisos, a => a.Contains("CAGED conta só empregos com carteira"));
    }

    [Fact]
    public void Lugar_com_poucos_empregos_usa_o_CAGED_da_mesma_area_da_tendencia()
    {
        var avaliacao = _avaliador.Avaliar(Cenario(local: Emprego(30, 0.05, 3300, 0.06)) with
        {
            MomentoLocal = Momento(3, 1), MomentoAcima = Momento(9000, 8000),
        });

        Assert.Equal(1000, Ind(avaliacao, "saldo_12_meses").Valor);
    }

    [Fact]
    public void Sem_CAGED_nao_ha_indicador_nem_aviso()
    {
        var avaliacao = _avaliador.Avaliar(Cenario());

        Assert.DoesNotContain(avaliacao.Indicadores, i => i.Codigo == "saldo_12_meses");
        Assert.DoesNotContain(avaliacao.Avisos, a => a.Contains("CAGED"));
    }

    // ---- Transparência: cada indicador mostra a conta (feedback de uma revisão externa) ----

    [Fact]
    public void Formados_por_100_empregos_mostra_numerador_denominador_e_os_anos()
    {
        // A revisão dividiu os formados de 2024 pelos empregos de 2025 e achou outro número: a conta
        // usa os empregos do mesmo ano dos formados, e agora isso aparece.
        var indicador = Ind(_avaliador.Avaliar(ComFormacao(FormacaoComHistorico(2000, 3000))), "formados_por_100_empregos");

        Assert.Contains("(2024)", indicador.Nome);
        Assert.Matches(@"3\.000 formados em 2024 ÷ [\d.]+ empregos formais em 2024 × 100", indicador.Calculo);
    }

    [Fact]
    public void Crescimento_do_emprego_diz_que_e_taxa_anual_composta_e_os_extremos()
    {
        var indicador = Ind(_avaliador.Avaliar(Cenario()), "crescimento_anual_emprego");

        Assert.StartsWith("Taxa anual composta", indicador.Calculo);
        Assert.Contains("2020", indicador.Calculo);
        Assert.Contains("2025", indicador.Calculo);
    }

    [Theory]
    [InlineData("salario_vs_media_cidade", "÷")]
    [InlineData("crescimento_real_salario", "IPCA")]
    [InlineData("quociente_locacional", "÷")]
    public void Indicadores_que_pontuam_mostram_a_conta(string codigo, string trecho) =>
        Assert.Contains(trecho, Ind(_avaliador.Avaliar(Cenario()), codigo).Calculo);
}
