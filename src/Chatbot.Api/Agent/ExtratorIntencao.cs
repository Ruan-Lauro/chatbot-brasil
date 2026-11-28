using System.Text.Json;
using System.Text.RegularExpressions;
using Chatbot.Api.Models;

namespace Chatbot.Api.Agent;

public enum TipoIntencao
{
    Carreira,
    Negocio,
    ForaDoEscopo,
}

/// <summary>O que a IA entendeu da pergunta, já limpo e validado pelo código.</summary>
public sealed record IntencaoExtraida(
    TipoIntencao Tipo,
    IReadOnlyList<string> Ocupacoes,
    string? Municipio,
    string? Uf,
    int Anos,
    string? Regiao = null,
    string? Setor = null,
    string? Cnpj = null,
    int? Desde = null,
    int? Ate = null,
    string? CompararCom = null);

/// <summary>
/// Passo 1 do agente: a IA transforma a pergunta livre em JSON (saída estruturada).
/// O código não confia cegamente: limpa os campos, completa o que a IA esqueceu e
/// limita os valores.
/// </summary>
public sealed partial class ExtratorIntencao(IModeloLinguagem modelo)
{
    public const int AnosPadrao = 5;
    private const int MaxOcupacoes = 3;

    private static readonly JsonElement Esquema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "intencao": { "type": "string", "enum": ["carreira", "negocio", "fora_do_escopo"] },
            "ocupacoes": { "type": "array", "items": { "type": "string" }, "maxItems": 3 },
            "setor": { "type": ["string", "null"] },
            "municipio": { "type": ["string", "null"] },
            "uf": { "type": ["string", "null"] },
            "regiao": { "anyOf": [
              { "type": "string", "enum": ["norte", "nordeste", "sudeste", "sul", "centro_oeste"] },
              { "type": "null" } ] },
            "anos": { "type": ["integer", "null"] },
            "comparar_com": { "type": ["string", "null"] }
          },
          "required": ["intencao", "ocupacoes", "setor", "municipio", "uf", "regiao", "anos"]
        }
        """).RootElement.Clone();

    /// <returns>null quando a IA não devolveu um JSON utilizável.</returns>
    /// <exception cref="ModeloIndisponivelException">A IA está fora do ar.</exception>
    /// <param name="contexto">Resumo da conversa até aqui, para a IA entender uma continuação.</param>
    public async Task<IntencaoExtraida?> ExtrairAsync(string pergunta, CancellationToken ct = default, string? contexto = null)
    {
        var mensagem = string.IsNullOrWhiteSpace(contexto) ? pergunta : contexto + (char)10 + "Nova pergunta: " + pergunta;
        var resposta = await modelo.GerarAsync(
            new PedidoModelo(Prompts.Ler("extracao"), [new MensagemModelo("user", mensagem)], Esquema, MaxTokens: 200), ct);

        return Interpretar(resposta.Texto, pergunta);
    }

    private static IntencaoExtraida? Interpretar(string texto, string pergunta)
    {
        // Alguns modelos embrulham o JSON em texto ou em ```json ... ```: pega do primeiro { ao último }.
        var inicio = texto.IndexOf('{');
        var fim = texto.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio) return null;

        JsonElement raiz;
        try
        {
            using var doc = JsonDocument.Parse(texto[inicio..(fim + 1)]);
            raiz = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }

        var tipo = Texto(raiz, "intencao") switch
        {
            "carreira" => TipoIntencao.Carreira,
            "negocio" => TipoIntencao.Negocio,
            _ => TipoIntencao.ForaDoEscopo,
        };

        var ocupacoes = new List<string>();
        if (raiz.TryGetProperty("ocupacoes", out var lista) && lista.ValueKind == JsonValueKind.Array)
        {
            ocupacoes = lista.EnumerateArray()
                .Where(o => o.ValueKind == JsonValueKind.String)
                .Select(o => o.GetString()!.Trim())
                .Where(o => o.Length > 0)
                .DistinctBy(o => o.ToLowerInvariant())
                .Take(MaxOcupacoes)
                .ToList();
        }

        var uf = Texto(raiz, "uf")?.ToUpperInvariant();
        if (uf is not { Length: 2 } || !uf.All(char.IsAsciiLetter)) uf = null;

        int? anos = raiz.TryGetProperty("anos", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetInt32() : null;
        anos ??= AnosCitados(pergunta); // a IA às vezes esquece; o texto original não mente

        var regiao = Geografia.Regiao(Texto(raiz, "regiao"))?.Nome;

        // CNPJ escrito na pergunta é sempre sobre negócio, mesmo que a IA diga outra coisa.
        var cnpj = Models.Cnpj.NaPergunta(pergunta);
        if (cnpj is not null) tipo = TipoIntencao.Negocio;

        // Avaliação: "Está contratando operador de caixa agora?" virou "negócio" sem negócio nenhum.
        // Sem setor, sem CNPJ e sem nome de negócio na pergunta, mas com profissão: é carreira.
        if (tipo == TipoIntencao.Negocio && cnpj is null && Texto(raiz, "setor") is null
            && Models.NomesDeNegocio.Classe(pergunta) is null && ocupacoes.Count > 0)
            tipo = TipoIntencao.Carreira;

        // Anos escritos ("de 2020 a 2026") são lidos pelo código: a IA fazia a conta e errava o início.
        var periodo = Models.Periodo.NaPergunta(pergunta);

        return new IntencaoExtraida(tipo, ocupacoes, Texto(raiz, "municipio"), uf, Math.Clamp(anos ?? AnosPadrao, 2, 15), regiao,
            Texto(raiz, "setor"), cnpj, periodo?.Desde, periodo?.Ate, Texto(raiz, "comparar_com"));
    }

    private static string? Texto(JsonElement raiz, string campo) =>
        raiz.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static int? AnosCitados(string pergunta)
    {
        var m = RegexAnos().Match(pergunta);
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"(\d{1,2})\s*anos", RegexOptions.IgnoreCase)]
    private static partial Regex RegexAnos();
}
