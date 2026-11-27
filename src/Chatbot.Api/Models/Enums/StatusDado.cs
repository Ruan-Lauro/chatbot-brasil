namespace Chatbot.Api.Models.Enums;

/// <summary>Situação de um dado vindo de uma fonte externa.</summary>
public enum StatusDado
{
    /// <summary>Dado disponível.</summary>
    Ok,
    /// <summary>A fonte respondeu, mas não existe dado para o recorte pedido (não é erro).</summary>
    SemDado,
    /// <summary>A fonte falhou (fora do ar, tempo esgotado, formato inesperado).</summary>
    Erro,
}

public enum NivelLocalidade
{
    Municipio,
    Estado,
    Brasil,
    Regiao,
}
