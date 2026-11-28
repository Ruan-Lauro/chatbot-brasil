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

    /// <summary>Cadastro de CNPJ pode mudar (situação, endereço), mas raramente.</summary>
    public int ValidadeCnpjDias { get; init; } = 7;
}

/// <summary>Seção "Fontes" do appsettings: endereço e tempo limite de cada API externa.</summary>
public sealed class FontesOptions
{
    public const string Secao = "Fontes";

    public FonteOptions DataViva { get; init; } = new() { UrlBase = "https://api.dataviva.info/" };
    public FonteOptions Ibge { get; init; } = new() { UrlBase = "https://servicodados.ibge.gov.br/" };
    public FonteOptions BrasilApi { get; init; } = new() { UrlBase = "https://brasilapi.com.br/" };
}

/// <summary>Seção "Ia" do appsettings: qual modelo de linguagem usar e como.</summary>
public sealed class IaOptions
{
    public const string Secao = "Ia";

    /// <summary>"Ollama" (IA local, sem custo) ou "Anthropic" (API na nuvem, paga por uso).</summary>
    public string Provedor { get; init; } = "Ollama";

    public string ModeloOllama { get; init; } = "qwen3.5:4b";

    /// <summary>Modelo da Anthropic. Para custo menor, use "claude-haiku-5-5".</summary>
    public string ModeloAnthropic { get; init; } = "claude-opus-5-5";

    /// <summary>
    /// Chave da API da Anthropic. Nunca no appsettings: use
    /// <c>dotnet user-secrets set "Ia:ChaveAnthropic" "sk-ant-..."</c> ou a variável ANTHROPIC_API_KEY.
    /// </summary>
    public string? ChaveAnthropic { get; init; }

    public string UrlOllama { get; init; } = "http://localhost:11434/";

    /// <summary>Modo de raciocínio (thinking). Desligado: o qwen3.5:4b fica bem mais rápido.</summary>
    public bool Raciocinio { get; init; }

    /// <summary>IA local em CPU leva ~10–30 s por chamada; na nuvem, poucos segundos.</summary>
    public int TimeoutSegundos { get; init; } = 180;

    /// <summary>Limite de tokens do texto final (controla tamanho e custo).</summary>
    public int MaxTokensResposta { get; init; } = 450;

    /// <summary>Gasto máximo por dia com a IA paga, em dólares (estimado pelos tokens). A IA local não conta.</summary>
    public decimal TetoDiarioUsd { get; init; } = 2m;
}

public sealed class FonteOptions
{
    public string UrlBase { get; init; } = "";
    public int TimeoutSegundos { get; init; } = 30;
}
