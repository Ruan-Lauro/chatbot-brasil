using System.ComponentModel.DataAnnotations;
using Chatbot.Api.Models;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>Valida o CNPJ (14 dígitos com dígitos verificadores corretos) antes de chamar a Receita.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class CnpjValidoAttribute : ValidationAttribute
{
    public CnpjValidoAttribute() : base("CNPJ inválido: informe os 14 dígitos (os dígitos verificadores precisam conferir).") { }

    public override bool IsValid(object? value) => value is string texto && Cnpj.Normalizar(texto) is not null;
}
