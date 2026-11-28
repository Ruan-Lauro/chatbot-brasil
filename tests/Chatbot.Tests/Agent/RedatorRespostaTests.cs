using NSubstitute;
using Chatbot.Api.Agent;
using Chatbot.Api.DTOs.Responses;

namespace Chatbot.Tests.Agent;

public class RedatorRespostaTests
{
    private static AnaliseCarreiraResponse Analise() => new(
        new OcupacaoDto("3222", "Técnicos e auxiliares de enfermagem"),
        new LocalDto("municipio", "2208007", "Picos (PI)"),
        true,
        new VereditoDto("verde", "Boa aposta", 3, "media",
            ["Empregos crescendo 28,9% ao ano em Picos (PI), mais que a média do Brasil (5,3% ao ano)."]),
        [
            new IndicadorDto("empregos_formais", "Empregos formais em Picos (PI) (2025)", 709, "vínculos", "ok", null, "RAIS"),
            new IndicadorDto("participacao_emprego_cidade", "Parte dos empregos formais da cidade", 3.5m, "%", "ok", null, "RAIS"),
            new IndicadorDto("salario_medio", "Salário médio mensal (2025)", 3054.87m, "R$", "ok", null, "RAIS"),
        ],
        [], [], [], null);

    [Fact]
    public void Fatos_trazem_veredito_motivos_e_numeros_formatados_em_portugues()
    {
        var fatos = RedatorResposta.MontarFatos(Analise());

        Assert.Contains("Veredito: Boa aposta", fatos);
        Assert.Contains("- Empregos crescendo 28,9% ao ano", fatos);
        Assert.Contains("709 empregos formais", fatos);
        Assert.Contains("R$ 3.054,87", fatos);
    }

    [Fact]
    public void Participacao_no_emprego_da_cidade_fica_fora_dos_fatos()
    {
        // Caso real: a IA leu "3,5% dos empregos da cidade" como "mercado pequeno",
        // quando era 1,6× a proporção do Brasil.
        Assert.DoesNotContain("Parte dos empregos", RedatorResposta.MontarFatos(Analise()));
    }

    [Fact]
    public void Formados_sem_comparacao_ficam_fora_dos_fatos()
    {
        // Caso real (Brasil inteiro): sem com quem comparar, a IA local dizia ora "muita", ora "pouca" concorrência.
        var analise = Analise() with
        {
            Local = new LocalDto("brasil", "", "Brasil"),
            Indicadores = [new IndicadorDto("formados_por_100_empregos", "Formados por ano para cada 100 empregos formais no Brasil",
                11.7m, "formados", "ok", "No Brasil se formam...", "INEP", Pontos: null)],
        };

        var fatos = RedatorResposta.MontarFatos(analise);

        Assert.DoesNotContain("11,7", fatos);
        Assert.Contains("Brasil inteiro", fatos);
    }

    // ---- Fase 4: negócio ----

    private static AnaliseSetorResponse Setor() => new(
        new SetorDto("47211", "Comércio varejista de produtos de padaria", "G"),
        new LocalDto("municipio", "3136702", "Juiz de Fora (MG)"),
        true,
        new VereditoDto("amarelo", "Depende", 0, "alta",
            ["Em Juiz de Fora (MG) há 291 habitantes para cada emprego formal no setor; no Brasil, 756."]),
        [new IndicadorDto("pib_per_capita_brasil", "PIB por habitante no Brasil", 51478m, "R$", "ok", null, "IBGE")],
        [], [], [], null);

    [Fact]
    public void Fatos_de_negocio_trazem_setor_lugar_e_motivos()
    {
        var fatos = RedatorResposta.MontarFatos(Setor());

        Assert.Contains("Setor: Comércio varejista de produtos de padaria. Cidade: Juiz de Fora (MG).", fatos);
        Assert.Contains("Veredito do mercado: Depende", fatos);
        Assert.Contains("- PIB por habitante no Brasil: R$ 51.478", fatos);
        Assert.DoesNotContain("Empresa", fatos);
    }

    [Fact]
    public void Fatos_com_CNPJ_dizem_que_a_analise_e_do_setor_e_nao_da_empresa()
    {
        var empresa = new EmpresaDto("11.222.333/0001-81", "PADARIA EXEMPLO LTDA", null, "ATIVA", "4721102",
            "Padaria e confeitaria", "JUIZ DE FORA", "MG", null, null);

        var fatos = RedatorResposta.MontarFatos(Setor(), empresa);

        Assert.StartsWith("Empresa citada: PADARIA EXEMPLO LTDA", fatos);
        Assert.Contains("não da empresa", fatos);
    }

    [Fact]
    public void Texto_padrao_de_negocio_fala_do_mercado() =>
        Assert.StartsWith("Mercado de comércio varejista de produtos de padaria em Juiz de Fora (MG): Depende",
            RedatorResposta.TextoPadrao(Setor()));

    // Caso real (Picos, padaria): a IA escreveu "O mercado exige cuidado" com veredito amarelo,
    // falou de "empregos crescentes" em Picos (a tendência era a do PI) e opinou sobre o salário.
    private static AnaliseSetorResponse SetorPicos() => new(
        new SetorDto("47211", "Comércio varejista de produtos de padaria", "G"),
        new LocalDto("municipio", "2208007", "Picos (PI)"),
        true,
        new VereditoDto("amarelo", "Depende", 1, "baixa",
            ["Empregos crescendo 3,0% ao ano em PI, mais que a média do Brasil (1,6% ao ano)."]),
        [new IndicadorDto("salario_medio", "Salário médio mensal no setor (2025)", 1611.68m, "R$", "ok", null, "RAIS")],
        [], [],
        ["A RAIS conta só empregos formais.",
         "Picos (PI) tem poucos empregos formais nesse setor (20). Por isso a tendência considerada é a de PI."],
        null);

    [Theory]
    [InlineData("verde", "O mercado parece favorável")]
    [InlineData("amarelo", "Depende")]
    [InlineData("vermelho", "O mercado exige cuidado")]
    public void Fatos_de_negocio_dizem_com_que_frase_comecar(string nivel, string abertura)
    {
        var analise = Setor() with { Veredito = Setor().Veredito! with { Nivel = nivel } };

        Assert.Contains($"Comece com: \"{abertura}", RedatorResposta.MontarFatos(analise));
    }

    [Fact]
    public void Fatos_de_negocio_explicam_que_empregos_medem_o_tamanho_do_setor()
    {
        var fatos = RedatorResposta.MontarFatos(SetorPicos());

        Assert.Contains("tamanho do setor", fatos);
        Assert.Contains("não são vagas", fatos);
    }

    [Fact]
    public void Fatos_de_negocio_avisam_quando_a_tendencia_e_do_estado()
    {
        var fatos = RedatorResposta.MontarFatos(SetorPicos());

        Assert.Contains("Por isso a tendência considerada é a de PI.", fatos);
        Assert.DoesNotContain("A RAIS conta", fatos);
    }

    [Fact]
    public void Salario_no_negocio_e_o_que_o_setor_paga_aos_empregados()
    {
        Assert.Contains("- Salário médio que o setor paga aos empregados (2025): R$ 1.611,68",
            RedatorResposta.MontarFatos(SetorPicos()));
    }

    [Fact]
    public async Task Texto_de_negocio_com_veredito_diferente_do_calculado_e_descartado()
    {
        var modelo = Substitute.For<IModeloLinguagem>();
        modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo("O mercado exige cuidado. Empregos crescendo 3,0% ao ano em PI.", 1, 1, TimeSpan.Zero));

        var texto = await new RedatorResposta(modelo).RedigirSetorAsync("Vale a pena abrir uma padaria em Picos?", SetorPicos());

        Assert.False(texto.GeradoPorIa);
        Assert.StartsWith("Mercado de comércio varejista", texto.Texto);
    }

    [Fact]
    public async Task Texto_de_negocio_que_comeca_com_o_veredito_certo_e_aceito()
    {
        var modelo = Substitute.For<IModeloLinguagem>();
        modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo("Depende. Os empregos no setor crescem 3,0% ao ano em PI, contra 1,6% no Brasil.", 1, 1, TimeSpan.Zero));

        var texto = await new RedatorResposta(modelo).RedigirSetorAsync("Vale a pena abrir uma padaria em Picos?", SetorPicos());

        Assert.True(texto.GeradoPorIa);
    }

    // ---- Avaliação: abertura da carreira que contradiz o veredito ----

    private static AnaliseCarreiraResponse Amarelo() => Analise() with
    {
        Veredito = new VereditoDto("amarelo", "Depende", 0, "alta", ["Empregos crescendo 28,9% ao ano em Picos (PI), mais que a média do Brasil (5,3% ao ano)."]),
    };

    [Theory]
    [InlineData("verde", "Sim, parece uma boa aposta")]
    [InlineData("amarelo", "Depende")]
    [InlineData("vermelho", "Exige cuidado")]
    public void Fatos_de_carreira_dizem_com_que_frase_comecar(string nivel, string abertura)
    {
        var analise = Analise() with { Veredito = Analise().Veredito! with { Nivel = nivel } };

        Assert.Contains($"Comece com: \"{abertura}", RedatorResposta.MontarFatos(analise));
    }

    [Theory]
    [InlineData("Sim, parece uma boa aposta para o emprego crescer. Empregos crescendo 28,9% ao ano.")]
    [InlineData("Depende, pois o cenário atual exige cuidado. Empregos crescendo 28,9% ao ano.")]
    public async Task Carreira_com_primeira_frase_de_outro_veredito_e_descartada(string textoDaIa)
    {
        var modelo = Substitute.For<IModeloLinguagem>();
        modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo(textoDaIa, 1, 1, TimeSpan.Zero));

        var texto = await new RedatorResposta(modelo).RedigirAsync("Vale a pena?", Amarelo());

        Assert.False(texto.GeradoPorIa);
    }

    [Fact]
    public async Task Carreira_pode_falar_de_cuidado_depois_da_primeira_frase()
    {
        var modelo = Substitute.For<IModeloLinguagem>();
        modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo("Depende. Empregos crescendo 28,9% ao ano, mas a confiança baixa exige cuidado.", 1, 1, TimeSpan.Zero));

        Assert.True((await new RedatorResposta(modelo).RedigirAsync("Vale a pena?", Amarelo())).GeradoPorIa);
    }

    // ---- Avaliação: texto de negócio que não cita os números trocava o sentido das frases ----

    private static AnaliseSetorResponse SetorPicosComMotivos() => SetorPicos() with
    {
        Veredito = SetorPicos().Veredito! with
        {
            Motivos =
            [
                "Empregos crescendo 3,0% ao ano em PI, mais que a média do Brasil (1,6% ao ano).",
                "Em Picos (PI) há 4.335 habitantes para cada emprego formal no setor; no Brasil, 756: o setor é pequeno para o tamanho da população.",
            ],
        },
    };

    private static async Task<TextoRedigido> RedigirNegocio(string textoDaIa)
    {
        var modelo = Substitute.For<IModeloLinguagem>();
        modelo.GerarAsync(Arg.Any<PedidoModelo>(), Arg.Any<CancellationToken>())
            .Returns(new RespostaModelo(textoDaIa, 1, 1, TimeSpan.Zero));
        return await new RedatorResposta(modelo).RedigirSetorAsync("Vale a pena abrir uma padaria em Picos?", SetorPicosComMotivos());
    }

    [Fact]
    public async Task Texto_de_negocio_sem_numeros_dos_motivos_e_descartado()
    {
        // Caso real (avaliação): "O setor em Picos está crescendo mais rápido que a média nacional" — sem número e no lugar errado.
        var texto = await RedigirNegocio("Depende. O setor em Picos está crescendo mais rápido que a média nacional, mas o poder de compra é menor.");

        Assert.False(texto.GeradoPorIa);
    }

    [Fact]
    public async Task Texto_de_negocio_com_um_numero_so_e_descartado() =>
        Assert.False((await RedigirNegocio("Depende. Os empregos crescem 3,0% ao ano no Piauí, mas há pouca renda.")).GeradoPorIa);

    [Fact]
    public async Task Texto_de_negocio_que_cita_dois_numeros_dos_motivos_e_aceito() =>
        Assert.True((await RedigirNegocio("Depende. Os empregos crescem 3,0% ao ano no Piauí, e há 4.335 habitantes por emprego em Picos.")).GeradoPorIa);
}
