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

/// <summary>Tabela setor_ref: catálogo CNAE (subclasse de 7 dígitos → classe de 5).</summary>
public class SetorRef
{
    public string CodigoSubclasse { get; set; } = "";
    public string NomeSubclasse { get; set; } = "";
    public string NomeSubclasseNormalizado { get; set; } = "";
    public string CnaeClasse { get; set; } = "";
    public string NomeClasse { get; set; } = "";
    public string NomeClasseNormalizado { get; set; } = "";
    public string Secao { get; set; } = "";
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

/// <summary>Tabela formados_curso_uf: formados no ano por estado e curso (Censo da Educação Superior).</summary>
public class FormadosCursoUf
{
    public int Ano { get; set; }
    /// <summary>Sigla do estado; vazio para cursos sem município (só contam no total do Brasil).</summary>
    public string Uf { get; set; } = "";
    public string Cine { get; set; } = "";
    public string NomeCurso { get; set; } = "";
    public int Concluintes { get; set; }
    public int Ingressantes { get; set; }
    public int Matriculas { get; set; }
}

/// <summary>Tabela curso_publico: cursos de graduação públicos e gratuitos, por município.</summary>
public class CursoPublicoRef
{
    public int Id { get; set; }
    public int Ano { get; set; }
    public string CodigoMunicipio { get; set; } = "";
    public string Uf { get; set; } = "";
    public string Cine { get; set; } = "";
    public string Instituicao { get; set; } = "";
    public string NomeCurso { get; set; } = "";
    public bool Presencial { get; set; }
    public int Concluintes { get; set; }
    public int Vagas { get; set; }
}

/// <summary>
/// Admissões e desligamentos de um mês numa cidade e família CBO, vindos de um arquivo do Novo
/// CAGED (CAGEDMOV/FOR/EXC). Cada arquivo grava as suas linhas; as consultas somam todas.
/// </summary>
public class CagedOcupacaoMes
{
    public string Arquivo { get; set; } = "";
    public int Competencia { get; set; }
    public string Uf { get; set; } = "";
    public string Municipio { get; set; } = "";
    public string Familia { get; set; } = "";
    public int Admissoes { get; set; }
    public int Desligamentos { get; set; }
}

/// <summary>O mesmo que <see cref="CagedOcupacaoMes"/>, por classe CNAE (5 dígitos).</summary>
public class CagedSetorMes
{
    public string Arquivo { get; set; } = "";
    public int Competencia { get; set; }
    public string Uf { get; set; } = "";
    public string Municipio { get; set; } = "";
    public string Classe { get; set; } = "";
    public int Admissoes { get; set; }
    public int Desligamentos { get; set; }
}

/// <summary>Uso da IA por dia (horário de Brasília) e modelo: chamadas, tokens e custo estimado.</summary>
public class UsoIa
{
    public DateOnly Dia { get; set; }
    public string Modelo { get; set; } = "";
    public int Chamadas { get; set; }
    public long TokensEntrada { get; set; }
    public long TokensSaida { get; set; }
    public decimal CustoUsd { get; set; }
}
