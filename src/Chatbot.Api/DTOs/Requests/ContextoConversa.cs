using System.ComponentModel.DataAnnotations;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>
/// O assunto da conversa até aqui (o "entendimento" da resposta anterior), mandado pela tela
/// junto com a pergunta nova. O código completa com ele o que a pergunta nova não disser:
/// em "E em Teresina?", a profissão vem do contexto; em "E técnico de enfermagem?", o lugar.
/// </summary>
public sealed record ContextoConversa
{
    /// <summary>"carreira" ou "negocio".</summary>
    [RegularExpression("^(carreira|negocio)$", ErrorMessage = "A intenção do contexto deve ser carreira ou negocio.")]
    public string? Intencao { get; init; }

    [StringLength(200)]
    public string? Ocupacao { get; init; }

    [RegularExpression(@"^\d{4}$", ErrorMessage = "A família CBO do contexto tem 4 dígitos.")]
    public string? CboFamilia { get; init; }

    [StringLength(200)]
    public string? Setor { get; init; }

    [RegularExpression(@"^\d{5}$", ErrorMessage = "A classe CNAE do contexto tem 5 dígitos.")]
    public string? CnaeClasse { get; init; }

    /// <summary>Nome do lugar, para a IA: "Juiz de Fora (MG)", "MG", "Nordeste", "Brasil".</summary>
    [StringLength(100)]
    public string? Local { get; init; }

    [RegularExpression("^(municipio|estado|regiao|brasil)$", ErrorMessage = "Nível do lugar inválido.")]
    public string? NivelLocal { get; init; }

    /// <summary>Código IBGE do lugar: município (7 dígitos), UF (2), região (1) ou vazio para o Brasil.</summary>
    [RegularExpression(@"^\d{0,7}$", ErrorMessage = "Código do lugar inválido.")]
    public string? CodigoLocal { get; init; }

    /// <summary>Resumo para a IA entender a continuação ("e em Teresina?").</summary>
    public string Descrever()
    {
        var assunto = Intencao == "negocio" ? Setor is null ? null : $"o negócio \"{Setor}\""
            : Ocupacao is null ? null : $"a profissão \"{Ocupacao}\"";
        var lugar = Local is null ? "" : $" em {Local}";
        return assunto is null ? "" : $"Conversa até aqui: a pessoa estava perguntando sobre {assunto}{lugar}.";
    }
}

/// <summary>Um lugar escolhido na tela (botões), com o código IBGE: usado para comparar dois lugares.</summary>
public sealed record LugarConversa
{
    [StringLength(100)]
    public string? Local { get; init; }

    [Required]
    [RegularExpression("^(municipio|estado|regiao|brasil)$", ErrorMessage = "Nível do lugar inválido.")]
    public string NivelLocal { get; init; } = "brasil";

    [RegularExpression(@"^\d{0,7}$", ErrorMessage = "Código do lugar inválido.")]
    public string? CodigoLocal { get; init; }
}
