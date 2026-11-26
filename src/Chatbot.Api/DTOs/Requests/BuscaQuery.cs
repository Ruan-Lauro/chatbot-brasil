using System.ComponentModel.DataAnnotations;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>Query string de busca por nome: <c>?busca=juiz de fora</c>.</summary>
public sealed class BuscaQuery
{
    [Required(ErrorMessage = "Informe o texto da busca.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "A busca deve ter entre 2 e 100 caracteres.")]
    public string Busca { get; init; } = "";

    [Range(1, 50, ErrorMessage = "O limite deve ficar entre 1 e 50.")]
    public int Limite { get; init; } = 10;
}
