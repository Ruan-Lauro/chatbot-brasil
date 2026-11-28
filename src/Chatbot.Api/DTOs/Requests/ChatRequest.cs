using System.ComponentModel.DataAnnotations;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>Corpo do <c>POST /api/v1/chat</c>.</summary>
public sealed class ChatRequest
{
    /// <example>Vale a pena ser técnico de enfermagem em Juiz de Fora?</example>
    [Required(ErrorMessage = "Escreva a pergunta.")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "A pergunta deve ter entre 5 e 500 caracteres.")]
    public string Pergunta { get; init; } = "";

    /// <summary>Assunto da conversa até aqui (o "entendimento" da resposta anterior). Opcional.</summary>
    public ContextoConversa? Contexto { get; init; }

    /// <summary>Segundo lugar, para comparar com o lugar da pergunta (ou da conversa). Opcional.</summary>
    public LugarConversa? CompararCom { get; init; }
}
