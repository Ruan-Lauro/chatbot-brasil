using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Models;

/// <summary>
/// Recorte geográfico de uma consulta: município, estado, região ou Brasil.
/// Permite comparar a cidade com o estado e com o país usando a mesma fonte.
/// </summary>
public sealed record Localidade(NivelLocalidade Nivel, string Codigo, string Nome)
{
    public static readonly Localidade Brasil = new(NivelLocalidade.Brasil, "", "Brasil");

    public static Localidade DoMunicipio(Municipio m) => new(NivelLocalidade.Municipio, m.CodigoIbge, m.NomeCompleto);

    /// <summary>Estado pelo código IBGE da UF (2 dígitos, ex.: 31 = MG) e sigla.</summary>
    public static Localidade DoEstado(string codigoUf, string sigla) => new(NivelLocalidade.Estado, codigoUf, sigla);

    /// <summary>Grande região pelo código IBGE (1 = Norte … 5 = Centro-Oeste).</summary>
    public static Localidade DoRegiao(string codigo, string nome) => new(NivelLocalidade.Regiao, codigo, nome);

    /// <summary>Nome com a preposição certa: "em Picos (PI)", "em PI", "no Nordeste", "no Brasil".</summary>
    public string Em => Nivel is NivelLocalidade.Regiao or NivelLocalidade.Brasil ? $"no {Nome}" : $"em {Nome}";

    /// <summary>"de Picos (PI)", "de PI", "do Nordeste", "do Brasil".</summary>
    public string De => Nivel is NivelLocalidade.Regiao or NivelLocalidade.Brasil ? $"do {Nome}" : $"de {Nome}";

    /// <summary>Como o texto se refere ao lugar: "a cidade", "o estado", "a região", "o Brasil".</summary>
    public string Tipo => Nivel switch
    {
        NivelLocalidade.Municipio => "a cidade",
        NivelLocalidade.Estado => "o estado",
        NivelLocalidade.Regiao => "a região",
        _ => "o Brasil",
    };

    /// <summary>"da cidade", "do estado", "da região", "do Brasil".</summary>
    public string DoTipo => Nivel switch
    {
        NivelLocalidade.Municipio => "da cidade",
        NivelLocalidade.Estado => "do estado",
        NivelLocalidade.Regiao => "da região",
        _ => "do Brasil",
    };

    /// <summary>Identificador estável para chaves de cache.</summary>
    public string Chave => Nivel == NivelLocalidade.Brasil ? "brasil" : $"{Nivel.ToString().ToLowerInvariant()}:{Codigo}";
}
