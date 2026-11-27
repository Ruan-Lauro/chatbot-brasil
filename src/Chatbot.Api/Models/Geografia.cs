using System.Text.RegularExpressions;
using Chatbot.Api.Models.Enums;

namespace Chatbot.Api.Models;

/// <summary>Estado (UF) com o código IBGE de 2 dígitos e a região a que pertence.</summary>
public sealed record Estado(string Codigo, string Sigla, string Nome, string CodigoRegiao)
{
    public Localidade Localidade => Localidade.DoEstado(Codigo, Sigla);
}

/// <summary>Grande região do IBGE (1 = Norte … 5 = Centro-Oeste).</summary>
public sealed record Regiao(string Codigo, string Nome)
{
    public Localidade Localidade => Localidade.DoRegiao(Codigo, Nome);
}

/// <summary>
/// Os 27 estados e as 5 regiões do Brasil, com os códigos do IBGE (os mesmos do DataViva).
/// Também acha estado ou região escritos numa pergunta, sem depender da IA.
/// </summary>
public static partial class Geografia
{
    public static readonly IReadOnlyList<Regiao> Regioes =
    [
        new("1", "Norte"), new("2", "Nordeste"), new("3", "Sudeste"), new("4", "Sul"), new("5", "Centro-Oeste"),
    ];

    public static readonly IReadOnlyList<Estado> Estados =
    [
        new("11", "RO", "Rondônia", "1"), new("12", "AC", "Acre", "1"), new("13", "AM", "Amazonas", "1"),
        new("14", "RR", "Roraima", "1"), new("15", "PA", "Pará", "1"), new("16", "AP", "Amapá", "1"),
        new("17", "TO", "Tocantins", "1"),
        new("21", "MA", "Maranhão", "2"), new("22", "PI", "Piauí", "2"), new("23", "CE", "Ceará", "2"),
        new("24", "RN", "Rio Grande do Norte", "2"), new("25", "PB", "Paraíba", "2"), new("26", "PE", "Pernambuco", "2"),
        new("27", "AL", "Alagoas", "2"), new("28", "SE", "Sergipe", "2"), new("29", "BA", "Bahia", "2"),
        new("31", "MG", "Minas Gerais", "3"), new("32", "ES", "Espírito Santo", "3"), new("33", "RJ", "Rio de Janeiro", "3"),
        new("35", "SP", "São Paulo", "3"),
        new("41", "PR", "Paraná", "4"), new("42", "SC", "Santa Catarina", "4"), new("43", "RS", "Rio Grande do Sul", "4"),
        new("50", "MS", "Mato Grosso do Sul", "5"), new("51", "MT", "Mato Grosso", "5"), new("52", "GO", "Goiás", "5"),
        new("53", "DF", "Distrito Federal", "5"),
    ];

    /// <summary>Estados cujo nome também é o nome da capital: só contam como estado com "estado de/do".</summary>
    private static readonly HashSet<string> NomeIgualAoDaCapitalCodigos = ["35", "33"];

    /// <summary>São Paulo e Rio de Janeiro: o nome do estado é também o da capital.</summary>
    public static bool NomeIgualAoDaCapital(Estado estado) => NomeIgualAoDaCapitalCodigos.Contains(estado.Codigo);

    /// <summary>Estado pela sigla ("PI"), nome com ou sem acento ("piaui") ou código IBGE ("22").</summary>
    public static Estado? Estado(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = TextoBusca.Normalizar(texto.Trim());
        return Estados.FirstOrDefault(e =>
            e.Codigo == t || e.Sigla.Equals(t, StringComparison.OrdinalIgnoreCase) || TextoBusca.Normalizar(e.Nome) == t);
    }

    /// <summary>Região pelo nome ("Nordeste", "centro-oeste", "centro_oeste") ou código IBGE ("2").</summary>
    public static Regiao? Regiao(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = SemSeparadores(TextoBusca.Normalizar(texto.Trim()));
        return Regioes.FirstOrDefault(r => r.Codigo == t || SemSeparadores(TextoBusca.Normalizar(r.Nome)) == t);
    }

    /// <summary>
    /// A área "de cima", usada para comparar e quando o lugar tem poucos empregos: o estado da
    /// cidade; o Brasil para estado e região; nenhuma para o Brasil.
    /// </summary>
    public static Localidade? AreaAcima(Localidade area) => area.Nivel switch
    {
        NivelLocalidade.Municipio => EstadoDoMunicipio(area.Codigo)?.Localidade,
        NivelLocalidade.Estado or NivelLocalidade.Regiao => Localidade.Brasil,
        _ => null,
    };

    public static Estado? EstadoDoMunicipio(string codigoIbge) =>
        codigoIbge.Length >= 2 ? Estados.FirstOrDefault(e => e.Codigo == codigoIbge[..2]) : null;

    public static IEnumerable<Estado> EstadosDaRegiao(string codigoRegiao) => Estados.Where(e => e.CodigoRegiao == codigoRegiao);

    /// <summary>
    /// Estado escrito na pergunta: sigla em maiúsculas ("no RJ") ou nome completo ("no Piauí").
    /// "São Paulo" e "Rio de Janeiro" sozinhos são a cidade; o estado precisa de "estado de".
    /// </summary>
    public static Estado? EstadoNaPergunta(string pergunta)
    {
        var normalizada = TextoBusca.Normalizar(pergunta);
        foreach (var e in Estados.OrderByDescending(e => e.Nome.Length)) // "Mato Grosso do Sul" antes de "Mato Grosso"
        {
            var nome = Regex.Escape(TextoBusca.Normalizar(e.Nome));
            var padrao = NomeIgualAoDaCapitalCodigos.Contains(e.Codigo) ? $@"\bestado (de|do) {nome}\b" : $@"\b{nome}\b";
            if (Regex.IsMatch(normalizada, padrao)) return e;
        }

        // Sigla só em maiúsculas e como palavra inteira: "pi" em "pintor" ou "es" em "estudar" não contam.
        return Estados.FirstOrDefault(e => Regex.IsMatch(pergunta, $@"(?<![\p{{L}}]){e.Sigla}(?![\p{{L}}])"));
    }

    /// <summary>
    /// Região escrita na pergunta ("no Nordeste", "região sul"). Nomes de estados como
    /// "Rio Grande do Sul" são ignorados, e "norte"/"sul" sozinhos exigem "região" ou "no/na".
    /// </summary>
    public static Regiao? RegiaoNaPergunta(string pergunta)
    {
        var texto = SemSeparadores(TextoBusca.Normalizar(pergunta));
        foreach (var e in Estados)
            texto = texto.Replace(SemSeparadores(TextoBusca.Normalizar(e.Nome)), " ");

        if (RegexRegiaoComposta().Match(texto) is { Success: true } m) return Regiao(m.Value);
        if (RegexRegiaoSimples().Match(texto) is { Success: true } s) return Regiao(s.Groups[1].Value);
        return null;
    }

    private static string SemSeparadores(string texto) => texto.Replace('-', ' ').Replace('_', ' ');

    [GeneratedRegex(@"\b(nordeste|sudeste|centro oeste)\b")]
    private static partial Regex RegexRegiaoComposta();

    [GeneratedRegex(@"\b(?:regiao|no|na)\s+(norte|sul)\b")]
    private static partial Regex RegexRegiaoSimples();
}
