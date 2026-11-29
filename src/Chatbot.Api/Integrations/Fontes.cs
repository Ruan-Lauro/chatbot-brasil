using Chatbot.Api.Models;

namespace Chatbot.Api.Integrations;

// Contratos das fontes externas. Services dependem só destas interfaces,
// então dá para trocar a fonte (ou colocar cache na frente) sem mexer no resto.

/// <summary>Emprego formal (RAIS) por ocupação, no município, no estado ou no Brasil.</summary>
public interface IFonteEmprego
{
    Task<ResultadoFonte<SerieEmprego>> ObterSerieOcupacaoAsync(string cboFamilia, Localidade local, CancellationToken ct = default);
    Task<ResultadoFonte<SerieEmprego>> ObterSerieTotalAsync(Localidade local, CancellationToken ct = default);

    /// <summary>Emprego formal de um setor (classe CNAE de 5 dígitos) no lugar.</summary>
    Task<ResultadoFonte<SerieEmprego>> ObterSerieSetorAsync(string cnaeClasse, Localidade local, CancellationToken ct = default);
}

/// <summary>População estimada da cidade, do estado, da região ou do Brasil.</summary>
public interface IFonteDemografia
{
    Task<ResultadoFonte<SerieTemporal>> ObterPopulacaoAsync(Localidade local, CancellationToken ct = default);
}

/// <summary>Produto Interno Bruto (em reais) do lugar, para medir a renda local.</summary>
public interface IFonteRenda
{
    Task<ResultadoFonte<SerieTemporal>> ObterPibAsync(Localidade local, CancellationToken ct = default);
}

/// <summary>Catálogo de setores (CNAE), usado para carregar a busca por nome ("padaria" → 47211).</summary>
public interface IFonteSetores
{
    Task<ResultadoFonte<IReadOnlyList<SetorCatalogo>>> ListarSetoresAsync(CancellationToken ct = default);
}

/// <summary>Dados cadastrais públicos de um CNPJ (sem os sócios).</summary>
public interface IFonteEmpresas
{
    Task<ResultadoFonte<Empresa>> ObterEmpresaAsync(string cnpj, CancellationToken ct = default);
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

/// <summary>Estabelecimentos de uma atividade (classe CNAE) num lugar: IBGE, Cadastro Central de Empresas.</summary>
public interface IFonteEstabelecimentos
{
    Task<ResultadoFonte<DadosEstabelecimentos>> ObterEstabelecimentosAsync(string cnaeClasse, Localidade area, CancellationToken ct = default);
}

/// <summary>Momento atual do emprego: admissões e desligamentos dos últimos 12 meses (Novo CAGED, importado para o banco).</summary>
public interface IFonteMomento
{
    Task<ResultadoFonte<MomentoEmprego>> ObterOcupacaoAsync(string cboFamilia, Localidade area, CancellationToken ct = default);
    Task<ResultadoFonte<MomentoEmprego>> ObterSetorAsync(string cnaeClasse, Localidade area, CancellationToken ct = default);

    /// <summary>As cidades da área que mais contrataram na profissão nos últimos 12 meses.</summary>
    Task<ResultadoFonte<RankingCidades>> RankingCidadesOcupacaoAsync(string cboFamilia, Localidade area, int limite, CancellationToken ct = default);

    /// <summary>As cidades da área que mais contrataram no setor nos últimos 12 meses.</summary>
    Task<ResultadoFonte<RankingCidades>> RankingCidadesSetorAsync(string cnaeClasse, Localidade area, int limite, CancellationToken ct = default);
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
