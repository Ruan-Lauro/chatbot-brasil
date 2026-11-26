namespace Chatbot.Api.Models;

public sealed record PontoSerie(int Ano, decimal Valor);

/// <summary>Variação anualizada que termina em <see cref="Ano"/> (0,10 = +10% ao ano).</summary>
public sealed record VariacaoAnual(int Ano, decimal Taxa);

/// <summary>
/// Mudança concentrada num único ano. <see cref="Taxa"/> é a variação daquele ano
/// (1,21 = +121%) e <see cref="Participacao"/> é quanto ela explica da variação do período.
/// </summary>
public sealed record Salto(int Ano, decimal Taxa, decimal Participacao);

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

    /// <summary>Variação de cada ano em relação ao ponto anterior, anualizada quando faltam anos.</summary>
    public IReadOnlyList<VariacaoAnual> VariacoesAnuais()
    {
        var variacoes = new List<VariacaoAnual>();
        for (var i = 1; i < Pontos.Count; i++)
        {
            var (antes, depois) = (Pontos[i - 1], Pontos[i]);
            if (antes.Valor <= 0 || depois.Valor < 0) continue;

            var taxa = Math.Pow((double)(depois.Valor / antes.Valor), 1.0 / (depois.Ano - antes.Ano)) - 1;
            variacoes.Add(new VariacaoAnual(depois.Ano, (decimal)taxa));
        }

        return variacoes;
    }

    /// <summary>
    /// Ritmo típico: a mediana das variações anuais. Diferente do CAGR, um ano fora da curva
    /// (contratação em massa, mudança de lei) não muda o resultado.
    /// </summary>
    public decimal? MedianaVariacaoAnual()
    {
        var taxas = VariacoesAnuais().Select(v => v.Taxa).Order().ToList();
        if (taxas.Count == 0) return null;

        var meio = taxas.Count / 2;
        return taxas.Count % 2 == 1 ? taxas[meio] : (taxas[meio - 1] + taxas[meio]) / 2;
    }

    /// <summary>
    /// Procura um ano que sozinho explica a maior parte da variação do período
    /// (ex.: empregos estáveis por 4 anos e +121% no último).
    /// </summary>
    /// <param name="variacaoMinima">Tamanho mínimo da variação do ano (0,40 = 40%), para cima ou para baixo.</param>
    /// <param name="participacaoMinima">Fração mínima da variação total explicada por esse ano (0,5 = metade).</param>
    /// <returns>O salto, ou null quando a variação está espalhada pelos anos.</returns>
    public Salto? DetectarSalto(decimal variacaoMinima, decimal participacaoMinima)
    {
        // Em logaritmo, as variações de cada período somam a variação total, o que permite
        // medir quanto cada ano "explica" do período.
        var mudancas = new List<(int Ano, double Log)>();
        for (var i = 1; i < Pontos.Count; i++)
        {
            if (Pontos[i - 1].Valor <= 0 || Pontos[i].Valor <= 0) return null;
            mudancas.Add((Pontos[i].Ano, Math.Log((double)(Pontos[i].Valor / Pontos[i - 1].Valor))));
        }

        if (mudancas.Count < 2) return null;

        var total = mudancas.Sum(m => m.Log);
        if (Math.Abs(total) < 1e-9) return null;

        var maior = mudancas.MaxBy(m => Math.Abs(m.Log));
        var participacao = maior.Log / total;
        var taxa = Math.Exp(maior.Log) - 1;

        // Participação acima de 1,5 significa que o resto do período andou forte na direção
        // contrária: é uma série que oscila, não um salto que define a tendência.
        var ehSalto = Math.Abs(taxa) >= (double)variacaoMinima
                      && participacao >= (double)participacaoMinima
                      && participacao <= 1.5;

        return ehSalto ? new Salto(maior.Ano, (decimal)taxa, (decimal)participacao) : null;
    }
}
