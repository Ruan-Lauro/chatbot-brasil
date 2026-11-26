using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Models;

/// <summary>
/// Recorte geográfico de uma consulta: município, estado ou Brasil.
/// Permite comparar a cidade com o estado e com o país usando a mesma fonte.
/// </summary>
public sealed record Localidade(NivelLocalidade Nivel, string Codigo, string Nome)
{
    public static readonly Localidade Brasil = new(NivelLocalidade.Brasil, "", "Brasil");

    public static Localidade DoMunicipio(Municipio m) => new(NivelLocalidade.Municipio, m.CodigoIbge, m.NomeCompleto);

    /// <summary>Estado pelo código IBGE da UF (2 dígitos, ex.: 31 = MG) e sigla.</summary>
    public static Localidade DoEstado(string codigoUf, string sigla) => new(NivelLocalidade.Estado, codigoUf, sigla);

    /// <summary>Identificador estável para chaves de cache.</summary>
    public string Chave => Nivel == NivelLocalidade.Brasil ? "brasil" : $"{Nivel.ToString().ToLowerInvariant()}:{Codigo}";
}
