using Chatbot.Api.Models;

namespace Chatbot.Api.Services.Analise;

/// <summary>Textos que mostram a conta de um indicador, com os números e os anos usados.</summary>
public static class Calculos
{
    /// <summary>"Taxa anual composta: 25.702 empregos em 2020 → 38.245 em 2025, (38.245 ÷ 25.702)^(1/5) − 1".</summary>
    public static string? TaxaComposta(SerieTemporal serie, string oQue)
    {
        if (serie.Primeiro is not { } ini || serie.Ultimo is not { } fim || fim.Ano <= ini.Ano) return null;
        var dinheiro = oQue.Contains("salário");
        string V(decimal v) => dinheiro ? Formatar.Dinheiro(v) : Formatar.Numero(v);
        return $"Taxa anual composta: {oQue} de {V(ini.Valor)} em {ini.Ano} para {V(fim.Valor)} em {fim.Ano}, " +
               $"({V(fim.Valor)} ÷ {V(ini.Valor)})^(1/{fim.Ano - ini.Ano}) − 1";
    }

    /// <summary>Quociente locacional: a parte dos empregos do lugar na área ÷ a mesma parte no Brasil.</summary>
    public static string Quociente(decimal area, decimal totalArea, decimal brasil, decimal totalBrasil, string doLugar, int ano) =>
        $"({Formatar.Numero(area)} ÷ {Formatar.Numero(totalArea)} empregos formais {doLugar}) ÷ " +
        $"({Formatar.Numero(brasil)} ÷ {Formatar.Numero(totalBrasil)} empregos formais do Brasil), em {ano}";
}
