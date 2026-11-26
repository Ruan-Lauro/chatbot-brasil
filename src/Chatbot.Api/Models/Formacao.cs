namespace Chatbot.Api.Models;

/// <summary>Um curso superior gratuito (rede pública) que forma para a ocupação.</summary>
public sealed record OfertaPublica(string Instituicao, string Curso, string Municipio, bool Presencial);

/// <summary>
/// Quantas pessoas se formam na área e onde dá para estudar de graça, segundo o Censo da
/// Educação Superior (INEP). Só existe para ocupações ligadas a um curso superior.
/// </summary>
/// <param name="Ano">Ano do Censo.</param>
/// <param name="Cursos">Nomes dos cursos considerados (ex.: "Enfermagem").</param>
/// <param name="ConcluintesEstado">Formados no ano em cursos presenciais e a distância com sede no estado.</param>
/// <param name="ConcluintesBrasil">Formados no ano no Brasil inteiro.</param>
/// <param name="PublicasNaCidade">Cursos públicos e gratuitos na própria cidade.</param>
/// <param name="CidadesComPublicaNoEstado">Quantas cidades do estado têm curso público presencial na área.</param>
public sealed record DadosFormacao(
    int Ano,
    IReadOnlyList<string> Cursos,
    decimal ConcluintesEstado,
    decimal ConcluintesBrasil,
    IReadOnlyList<OfertaPublica> PublicasNaCidade,
    int CidadesComPublicaNoEstado);
