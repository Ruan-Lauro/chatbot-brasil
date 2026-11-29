using Chatbot.Api.Models;
using Chatbot.Api.Services.Analise;

namespace Chatbot.Tests.Services;

public class MomentoAtualTests
{
    private static readonly Localidade JuizDeFora = Localidade.DoMunicipio(new Municipio("3136702", "Juiz de Fora", "MG"));

    private static (Indicador Indicador, string Motivo) Avaliar(int adm, int desl, decimal? empregos = 10_000, int? tendencia = 1) =>
        MomentoAtual.Avaliar(new MomentoEmprego(202510, 202609, adm, desl), JuizDeFora, empregos, 2025, tendencia, "CAGED")!.Value;

    [Fact]
    public void Descreve_admissoes_desligamentos_e_saldo_em_relacao_aos_empregos()
    {
        Assert.Equal(
            "Nos últimos 12 meses (out/2025 a set/2026), o CAGED registrou 1.200 admissões e 1.000 desligamentos com " +
            "carteira assinada em Juiz de Fora (MG): saldo de +200, 2,0% dos empregos formais de 2025, com mais " +
            "contratações que demissões.",
            Avaliar(1200, 1000).Motivo);
    }

    [Fact]
    public void Indicador_e_informativo_sem_pontos()
    {
        var (indicador, motivo) = Avaliar(1200, 1000);

        Assert.Equal("saldo_12_meses", indicador.Codigo);
        Assert.Equal(200, indicador.Valor);
        Assert.Null(indicador.Pontos);
        Assert.Equal(motivo, indicador.Interpretacao);
        Assert.Contains("out/2025 a set/2026", indicador.Nome);
    }

    [Fact]
    public void Saldo_pequeno_perto_de_zero_e_empate()
    {
        Assert.EndsWith("contratações e demissões quase empatadas.", Avaliar(1010, 990).Motivo); // +0,2%
    }

    [Fact]
    public void Demitindo_quando_a_tendencia_era_de_crescimento_vira_alerta()
    {
        var motivo = Avaliar(900, 1000, tendencia: 2).Motivo;

        Assert.Contains("saldo de -100", motivo);
        Assert.Contains("mais demissões que contratações", motivo);
        Assert.EndsWith("Atenção: é o contrário do crescimento dos últimos anos, e pode ser o começo de uma mudança.", motivo);
    }

    [Fact]
    public void Contratando_quando_a_tendencia_era_de_queda_pode_ser_recuperacao()
    {
        Assert.EndsWith("É o contrário da queda dos últimos anos, e pode ser sinal de recuperação.",
            Avaliar(1200, 1000, tendencia: -2).Motivo);
    }

    [Fact]
    public void Poucos_registros_avisam_que_o_numero_oscila()
    {
        Assert.Contains("são poucos registros", Avaliar(10, 5, empregos: 40).Motivo);
    }

    [Fact]
    public void Sem_empregos_de_base_descreve_sem_porcentagem()
    {
        var motivo = Avaliar(1200, 1000, empregos: null).Motivo;

        Assert.Contains("saldo de +200.", motivo);
        Assert.DoesNotContain("%", motivo);
    }

    [Fact]
    public void Sem_dados_do_CAGED_nao_gera_indicador() =>
        Assert.Null(MomentoAtual.Avaliar(null, JuizDeFora, 10_000, 2025, 1, "CAGED"));

    [Fact]
    public void Saldo_mostra_a_conta() =>
        Assert.Equal("1.200 admissões − 1.000 desligamentos = +200; +200 ÷ 10.000 empregos formais de 2025 = 2,0%",
            Avaliar(1200, 1000).Indicador.Calculo);
}
