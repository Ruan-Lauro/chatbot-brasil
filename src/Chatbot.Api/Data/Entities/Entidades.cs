namespace Chatbot.Api.Data.Entities;

/// <summary>Tabela municipio_ref: lista de municípios do IBGE, para buscar pelo nome.</summary>
public class MunicipioRef
{
    public string CodigoIbge { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Uf { get; set; } = "";
    public string NomeNormalizado { get; set; } = "";
}

/// <summary>Tabela ocupacao_ref: catálogo CBO (ocupação de 6 dígitos → família de 4).</summary>
public class OcupacaoRef
{
    public string CodigoOcupacao { get; set; } = "";
    public string NomeOcupacao { get; set; } = "";
    public string NomeOcupacaoNormalizado { get; set; } = "";
    public string CboFamilia { get; set; } = "";
    public string NomeFamilia { get; set; } = "";
    public string NomeFamiliaNormalizado { get; set; } = "";
}

/// <summary>Tabela cache_consulta: respostas das APIs externas guardadas em JSON.</summary>
public class CacheConsulta
{
    public string Chave { get; set; } = "";
    public string Fonte { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset ExpiraEm { get; set; }
}
