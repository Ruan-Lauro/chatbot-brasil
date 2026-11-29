using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Services.Analise;

/// <summary>
/// "Está contratando agora?": admissões e desligamentos dos últimos 12 meses (Novo CAGED),
/// comparados com o tamanho do emprego formal no lugar (RAIS). Só informa, sem pontos, e alerta
/// quando o momento atual vai no sentido contrário da tendência dos últimos anos.
/// Usado pela análise de carreira e pela de setor.
/// </summary>
public static class MomentoAtual
{
    /// <summary>Saldo, em % dos empregos formais, abaixo do qual contratações e demissões estão quase empatadas.</summary>
    public const decimal LimiteEquilibrio = 0.5m;

    /// <summary>Abaixo disto (admissões + desligamentos em 12 meses), o saldo muda muito de um mês para outro.</summary>
    public const int MinimoMovimentacoes = 30;

    public static (Indicador Indicador, string Motivo)? Avaliar(
        MomentoEmprego? momento, Localidade lugar, decimal? empregosBase, int anoBase, int? pontosTendencia, string fonte)
    {
        if (momento is null) return null;

        var frase = $"Nos últimos 12 meses ({momento.Periodo}), o CAGED registrou {Formatar.Numero(momento.Admissoes)} admissões " +
                    $"e {Formatar.Numero(momento.Desligamentos)} desligamentos com carteira assinada {lugar.Em}: " +
                    $"saldo de {Sinal(momento.Saldo)}";

        if (empregosBase is > 0)
        {
            var percentual = momento.Saldo / empregosBase.Value * 100;
            var direcao = percentual >= LimiteEquilibrio ? "com mais contratações que demissões"
                : percentual <= -LimiteEquilibrio ? "com mais demissões que contratações"
                : "com contratações e demissões quase empatadas";
            frase += $", {Formatar.Decimal1(percentual)}% dos empregos formais de {anoBase}, {direcao}.";

            if (pontosTendencia > 0 && percentual <= -LimiteEquilibrio)
                frase += " Atenção: é o contrário do crescimento dos últimos anos, e pode ser o começo de uma mudança.";
            else if (pontosTendencia < 0 && percentual >= LimiteEquilibrio)
                frase += " É o contrário da queda dos últimos anos, e pode ser sinal de recuperação.";
        }
        else
        {
            frase += ".";
        }

        if (momento.Movimentacoes < MinimoMovimentacoes)
            frase += " Mas são poucos registros, então esse número muda muito de um mês para outro.";

        var conta = $"{Formatar.Numero(momento.Admissoes)} admissões − {Formatar.Numero(momento.Desligamentos)} desligamentos = {Sinal(momento.Saldo)}";
        if (empregosBase is > 0)
            conta += $"; {Sinal(momento.Saldo)} ÷ {Formatar.Numero(empregosBase.Value)} empregos formais de {anoBase} = " +
                     $"{Formatar.Decimal1(momento.Saldo / empregosBase.Value * 100)}%";
        var indicador = new Indicador("saldo_12_meses", $"Saldo de empregos com carteira {lugar.Em} ({momento.Periodo})",
            momento.Saldo, "vínculos", StatusDado.Ok, frase, fonte, Pontos: null) { Calculo = conta };
        return (indicador, frase);
    }

    /// <summary>
    /// Acrescenta o indicador, o motivo e o aviso à análise. Usa o CAGED da mesma área da tendência
    /// (a área de cima quando o lugar tem poucos empregos), para o alerta comparar coisas iguais.
    /// </summary>
    public static void Adicionar(ResultadoFonte<MomentoEmprego>? resultado, Localidade lugar, SerieEmprego baseTendencia,
        int? pontosTendencia, List<string> motivos, List<Indicador> indicadores, List<string> avisos)
    {
        if (resultado is not { TemDados: true }) return;

        var ultimo = baseTendencia.Vinculos.Ultimo;
        if (Avaliar(resultado.Dados, lugar, ultimo?.Valor, ultimo?.Ano ?? 0, pontosTendencia, resultado.Fonte) is not { } avaliado)
            return;

        indicadores.Add(avaliado.Indicador);
        motivos.Add(avaliado.Motivo);
        avisos.Add(Aviso);
    }

    public const string Aviso =
        "O CAGED conta só empregos com carteira assinada (CLT): servidores públicos estatutários não entram, " +
        "então em áreas com muitos servidores o saldo dos últimos 12 meses parece menor do que é.";

    private static string Sinal(int valor) => valor > 0 ? "+" + Formatar.Numero(valor) : Formatar.Numero(valor);
}
