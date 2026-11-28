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
}
