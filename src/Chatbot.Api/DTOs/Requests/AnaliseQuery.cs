using System.ComponentModel.DataAnnotations;

namespace Chatbot.Api.DTOs.Requests;

/// <summary>
/// Onde analisar a profissão: <c>?municipio=3136702</c>, <c>?uf=PI</c>, <c>?regiao=nordeste</c>
/// ou nenhum deles para o Brasil inteiro. Só um local por vez.
/// </summary>
public sealed class AnaliseQuery : IValidatableObject
{
    /// <summary>Código IBGE do município (7 dígitos).</summary>
    [RegularExpression(@"^\d{7}$", ErrorMessage = "O município deve ser o código IBGE de 7 dígitos.")]
    public string? Municipio { get; init; }

    /// <summary>Estado: sigla (PI), nome (Piauí) ou código IBGE (22).</summary>
    [StringLength(30)]
    public string? Uf { get; init; }

    /// <summary>Região: norte, nordeste, sudeste, sul ou centro-oeste (ou o código IBGE de 1 a 5).</summary>
    [StringLength(20)]
    public string? Regiao { get; init; }

    [Range(2, 15, ErrorMessage = "O período deve ficar entre 2 e 15 anos.")]
    public int Anos { get; init; } = 5;

    /// <summary>Ano inicial (ex.: 2020). Quando informado, vale no lugar de <see cref="Anos"/>.</summary>
    [Range(1990, 2100, ErrorMessage = "Informe um ano entre 1990 e 2100.")]
    public int? Desde { get; init; }

    /// <summary>Ano final pedido (só para avisar quando os dados não chegam até ele).</summary>
    [Range(1990, 2100, ErrorMessage = "Informe um ano entre 1990 e 2100.")]
    public int? Ate { get; init; }

    /// <summary>Quantos anos analisar, dado o último ano com dados.</summary>
    public int AnosAte(int ultimoAno) => Models.Periodo.Anos(Desde, Anos, ultimoAno);

    public string? AvisoPeriodo(int ultimoAno) => Models.Periodo.Aviso(Desde, Ate, ultimoAno);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var informados = new[] { Municipio, Uf, Regiao }.Count(v => !string.IsNullOrWhiteSpace(v));
        if (informados > 1)
        {
            yield return new ValidationResult("Informe só um local: municipio, uf ou regiao (sem nenhum, a análise é do Brasil).",
                [nameof(Municipio), nameof(Uf), nameof(Regiao)]);
        }
    }
}
