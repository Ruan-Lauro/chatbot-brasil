namespace Chatbot.Api.Models;

/// <summary>
/// Setor econômico no nível de classe da CNAE (5 dígitos), que é o nível em que a RAIS do
/// DataViva publica os dados. A seção (letra) diz o grande ramo: G = comércio, C = indústria…
/// </summary>
public sealed record Setor
{
    public string CnaeClasse { get; }
    public string Nome { get; }
    public string Secao { get; }

    public Setor(string cnaeClasse, string nome, string secao)
    {
        if (!ClasseValida(cnaeClasse))
            throw new ArgumentException("A classe CNAE deve ter 5 dígitos.", nameof(cnaeClasse));

        CnaeClasse = cnaeClasse;
        Nome = nome;
        Secao = secao;
    }

    /// <summary>
    /// Seções que vendem para quem mora no lugar: comércio (G), alimentação e hospedagem (I),
    /// educação (P), saúde (Q), cultura e lazer (R) e serviços pessoais (S). Para elas faz
    /// sentido contar habitantes por emprego e olhar a renda local; uma indústria vende para fora.
    /// </summary>
    private static readonly HashSet<string> SecoesDoMorador = ["G", "I", "P", "Q", "R", "S"];

    public bool AtendeMoradores => SecoesDoMorador.Contains(Secao);

    public static bool ClasseValida(string? cnae) => cnae is { Length: 5 } && cnae.All(char.IsAsciiDigit);
}

/// <summary>Linha do catálogo CNAE: subclasse (7 dígitos) e a classe (5 dígitos) a que pertence.</summary>
public sealed record SetorCatalogo(string CodigoSubclasse, string NomeSubclasse, string CnaeClasse, string NomeClasse, string Secao);

/// <summary>
/// Dados cadastrais públicos de um CNPJ (Receita Federal, via BrasilAPI). Os sócios (QSA) ficam
/// de fora de propósito: são dados pessoais (LGPD) e não ajudam a analisar o mercado.
/// </summary>
public sealed record Empresa(
    string Cnpj,
    string RazaoSocial,
    string? NomeFantasia,
    string Situacao,
    string CnaeSubclasse,
    string CnaeDescricao,
    string? CodigoMunicipioIbge,
    string Municipio,
    string Uf,
    string? Porte,
    DateOnly? Abertura,
    bool Matriz)
{
    public bool Ativa => Situacao.Equals("ATIVA", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Receita chama de "DEMAIS" quem não é microempresa nem empresa de pequeno porte.</summary>
    public bool GrandePorte => Porte?.Equals("DEMAIS", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Os 5 primeiros dígitos da subclasse são a classe usada pela RAIS.</summary>
    public string CnaeClasse => CnaeSubclasse[..5];

    /// <summary>A Receita manda a subclasse como número (111301); a CNAE tem 7 dígitos (0111301).</summary>
    public static string SubclasseCnae(long codigo) => codigo.ToString("D7");
}

/// <summary>
/// Estabelecimentos de uma atividade num lugar, ano a ano (IBGE, Cadastro Central de Empresas):
/// unidades locais, pessoal ocupado total (inclui sócios e donos) e pessoal assalariado.
/// </summary>
public sealed record DadosEstabelecimentos(SerieTemporal Unidades, SerieTemporal PessoalOcupado, SerieTemporal Assalariados);

