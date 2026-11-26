namespace Chatbot.Api.Models;

public sealed record PontoSerie(int Ano, decimal Valor);

/// <summary>Série anual de valores (ex.: vínculos de emprego, população).</summary>
public sealed class SerieTemporal
{
    public string Nome { get; }
    public string Unidade { get; }
    public IReadOnlyList<PontoSerie> Pontos { get; }

    public SerieTemporal(string nome, string unidade, IEnumerable<PontoSerie> pontos)
    {
        var ordenados = pontos.OrderBy(p => p.Ano).ToList();

        if (ordenados.Select(p => p.Ano).Distinct().Count() != ordenados.Count)
            throw new ArgumentException("A série não pode ter o mesmo ano duas vezes.", nameof(pontos));

        Nome = nome;
        Unidade = unidade;
        Pontos = ordenados;
    }

    /// <summary>Usado só para ler a série de volta do cache (JSON).</summary>
    [System.Text.Json.Serialization.JsonConstructor]
    private SerieTemporal(string nome, string unidade, IReadOnlyList<PontoSerie> pontos)
        : this(nome, unidade, pontos.AsEnumerable())
    {
    }

    public bool Vazia => Pontos.Count == 0;

    public PontoSerie? Primeiro => Vazia ? null : Pontos[0];

    public PontoSerie? Ultimo => Vazia ? null : Pontos[^1];

    /// <summary>Texto do período coberto, ex.: "2020–2025".</summary>
    public string Periodo => Vazia ? "" : $"{Primeiro!.Ano}–{Ultimo!.Ano}";

    /// <summary>
    /// Mantém os últimos <paramref name="anos"/> anos de variação, contando a partir
    /// do último ano disponível (5 anos até 2025 = de 2020 a 2025).
    /// </summary>
    public SerieTemporal Recorte(int anos)
    {
        if (Vazia) return this;

        var anoInicial = Ultimo!.Ano - anos;
        return new SerieTemporal(Nome, Unidade, Pontos.Where(p => p.Ano >= anoInicial));
    }

    /// <summary>
    /// Taxa de crescimento anual composta (CAGR) entre o primeiro e o último ponto.
    /// Usa a diferença real de anos, então buracos na série (ex.: ano do Censo) não distorcem.
    /// Devolve null quando não é possível calcular.
    /// </summary>
    public decimal? CalcularCagr()
    {
        if (Pontos.Count < 2) return null;

        var inicio = Primeiro!;
        var fim = Ultimo!;
        if (inicio.Valor <= 0 || fim.Valor < 0) return null;

        var anos = fim.Ano - inicio.Ano;
        var taxa = Math.Pow((double)(fim.Valor / inicio.Valor), 1.0 / anos) - 1;
        return (decimal)taxa;
    }
}
