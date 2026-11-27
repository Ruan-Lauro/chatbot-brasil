using Chatbot.Api.Models;

namespace Chatbot.Api.Integrations;

// Contratos das fontes externas. Services dependem só destas interfaces,
// então dá para trocar a fonte (ou colocar cache na frente) sem mexer no resto.

/// <summary>Emprego formal (RAIS) por ocupação, no município, no estado ou no Brasil.</summary>
public interface IFonteEmprego
{
    Task<ResultadoFonte<SerieEmprego>> ObterSerieOcupacaoAsync(string cboFamilia, Localidade local, CancellationToken ct = default);
    Task<ResultadoFonte<SerieEmprego>> ObterSerieTotalAsync(Localidade local, CancellationToken ct = default);
}

/// <summary>Dados demográficos do município.</summary>
public interface IFonteDemografia
{
    Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Municipio municipio, CancellationToken ct = default);
}

/// <summary>Índice de preços para corrigir salários pela inflação.</summary>
public interface IFonteInflacao
{
    /// <summary>Média anual do número-índice do IPCA (só anos com os 12 meses).</summary>
    Task<ResultadoFonte<SerieTemporal>> ObterIpcaAnualAsync(CancellationToken ct = default);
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

/// <summary>Formação superior na área (Censo da Educação Superior / INEP, importado para o banco).</summary>
public interface IFonteEducacao
{
    /// <summary>
    /// Formados por ano e cursos públicos ligados à família CBO, na área pedida (cidade, estado,
    /// região ou Brasil). <c>null</c> quando a ocupação
    /// não tem curso superior correspondente (ex.: técnicos, que se formam no ensino médio técnico).
    /// </summary>
    Task<ResultadoFonte<DadosFormacao>?> ObterFormacaoAsync(string cboFamilia, Localidade area, CancellationToken ct = default);
}
