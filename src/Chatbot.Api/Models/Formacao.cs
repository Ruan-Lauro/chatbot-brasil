namespace Chatbot.Api.Models;

/// <summary>Um curso superior gratuito (rede pública) que forma para a ocupação.</summary>
public sealed record OfertaPublica(string Instituicao, string Curso, string Municipio, bool Presencial);

/// <summary>
/// Quantas pessoas se formam na área e onde dá para estudar de graça, segundo o Censo da
/// Educação Superior (INEP). Só existe para ocupações ligadas a um curso superior.
/// </summary>
/// <param name="Ano">Ano do Censo.</param>
/// <param name="Cursos">Nomes dos cursos considerados (ex.: "Enfermagem").</param>
/// <param name="ConcluintesArea">
/// Formados no ano (presencial e a distância) na área comparada: o estado, quando a pergunta é
/// sobre uma cidade ou um estado; a região; ou o Brasil.
/// </param>
/// <param name="ConcluintesBrasil">Formados no ano no Brasil inteiro.</param>
/// <param name="PublicasNaCidade">Cursos públicos e gratuitos na própria cidade (só quando a pergunta é sobre uma cidade).</param>
/// <param name="CidadesComPublica">Quantas cidades da área têm curso público presencial na área.</param>
/// <param name="PrincipaisCidades">Cidades da área com mais formados em cursos públicos presenciais (até 5).</param>
public sealed record DadosFormacao(
    int Ano,
    IReadOnlyList<string> Cursos,
    decimal ConcluintesArea,
    decimal ConcluintesBrasil,
    IReadOnlyList<OfertaPublica> PublicasNaCidade,
    int CidadesComPublica,
    IReadOnlyList<string>? PrincipaisCidades = null)
{
    public IReadOnlyList<string> PrincipaisCidades { get; init; } = PrincipaisCidades ?? [];

    /// <summary>Formados por ano na área comparada, em todos os Censos importados (null com um ano só).</summary>
    public SerieTemporal? HistoricoArea { get; init; }
}
