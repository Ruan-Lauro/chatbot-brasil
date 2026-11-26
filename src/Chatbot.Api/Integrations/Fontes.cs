using Chatbot.Api.Models;

namespace Chatbot.Api.Integrations;

// Contratos das fontes externas. Services dependem só destas interfaces,
// então dá para trocar a fonte (ou colocar cache na frente) sem mexer no resto.

/// <summary>Emprego formal por ocupação e município (RAIS).</summary>
public interface IFonteEmprego
{
    Task<ResultadoFonte<SerieEmprego>> ObterSerieOcupacaoAsync(string cboFamilia, Municipio municipio, CancellationToken ct = default);
    Task<ResultadoFonte<SerieEmprego>> ObterSerieTotalAsync(Municipio municipio, CancellationToken ct = default);
}

/// <summary>Dados demográficos do município.</summary>
public interface IFonteDemografia
{
    Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Municipio municipio, CancellationToken ct = default);
}

/// <summary>Catálogo de ocupações (CBO), usado para carregar a busca por nome.</summary>
public interface IFonteOcupacoes
{
    Task<ResultadoFonte<IReadOnlyList<OcupacaoCatalogo>>> ListarOcupacoesAsync(CancellationToken ct = default);
}

/// <summary>Lista de municípios, usada para carregar a busca por nome.</summary>
public interface IFonteMunicipios
{
    Task<ResultadoFonte<IReadOnlyList<Municipio>>> ListarMunicipiosAsync(CancellationToken ct = default);
}
