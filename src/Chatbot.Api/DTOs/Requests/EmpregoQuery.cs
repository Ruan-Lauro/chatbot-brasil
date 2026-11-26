using System.ComponentModel.DataAnnotations;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>Query string da consulta de emprego: <c>?municipio=3136702&amp;anos=5</c>.</summary>
public sealed class EmpregoQuery
{
    [Required(ErrorMessage = "Informe o código IBGE do município.")]
    [RegularExpression(@"^\d{7}$", ErrorMessage = "O município deve ser o código IBGE de 7 dígitos.")]
    public string Municipio { get; init; } = "";

    [Range(2, 15, ErrorMessage = "O período deve ficar entre 2 e 15 anos.")]
    public int Anos { get; init; } = 5;
}
