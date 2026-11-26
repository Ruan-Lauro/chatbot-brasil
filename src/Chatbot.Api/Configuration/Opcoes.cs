namespace Chatbot.Api.Configuration;

/// <summary>Seção "Cache" do appsettings: validade de cada tipo de dado.</summary>
public sealed class CacheOptions
{
    public const string Secao = "Cache";

    /// <summary>RAIS muda 1× por ano.</summary>
    public int ValidadeRaisDias { get; init; } = 30;

    /// <summary>Estimativa de população muda 1× por ano.</summary>
    public int ValidadePopulacaoDias { get; init; } = 90;

    /// <summary>IPCA sai todo mês, mas só usamos anos completos.</summary>
    public int ValidadeInflacaoDias { get; init; } = 30;
}

/// <summary>Seção "Fontes" do appsettings: endereço e tempo limite de cada API externa.</summary>
public sealed class FontesOptions
{
    public const string Secao = "Fontes";

    public FonteOptions DataViva { get; init; } = new() { UrlBase = "https://api.dataviva.info/" };
    public FonteOptions Ibge { get; init; } = new() { UrlBase = "https://servicodados.ibge.gov.br/" };
}

public sealed class FonteOptions
{
    public string UrlBase { get; init; } = "";
    public int TimeoutSegundos { get; init; } = 30;
}
