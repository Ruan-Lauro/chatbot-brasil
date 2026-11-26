using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Tests.Models;

public class ResultadoFonteTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sucesso_carrega_os_dados_e_a_fonte()
    {
        var r = ResultadoFonte<int>.Sucesso(42, "RAIS via DataViva", Agora);

        Assert.Equal(StatusDado.Ok, r.Status);
        Assert.True(r.TemDados);
        Assert.Equal(42, r.Dados);
        Assert.Equal("RAIS via DataViva", r.Fonte);
        Assert.False(r.DoCache);
    }

    [Fact]
    public void SemDado_nao_e_erro_e_explica_o_motivo()
    {
        var r = ResultadoFonte<int>.SemDado("Ocupação sem vínculos formais na cidade", "RAIS via DataViva", Agora);

        Assert.Equal(StatusDado.SemDado, r.Status);
        Assert.False(r.TemDados);
        Assert.Equal("Ocupação sem vínculos formais na cidade", r.Motivo);
    }

    [Fact]
    public void Erro_indica_falha_da_fonte()
    {
        var r = ResultadoFonte<int>.Erro("Tempo esgotado", "SIDRA/IBGE", Agora);

        Assert.Equal(StatusDado.Erro, r.Status);
        Assert.False(r.TemDados);
    }

    [Fact]
    public void ComoCache_marca_a_origem_sem_alterar_os_dados()
    {
        var r = ResultadoFonte<int>.Sucesso(42, "RAIS via DataViva", Agora).ComoCache();

        Assert.True(r.DoCache);
        Assert.Equal(42, r.Dados);
    }
}
