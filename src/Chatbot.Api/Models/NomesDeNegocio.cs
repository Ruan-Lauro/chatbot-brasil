using System.Text.RegularExpressions;

namespace Chatbot.Api.Models;

/// <summary>
/// Nomes populares de negócio → classe CNAE (5 dígitos). Os nomes oficiais da CNAE não usam
/// palavras do dia a dia ("farmácia" é "comércio varejista de produtos farmacêuticos"), então a
/// busca consulta esta lista antes do catálogo. Montada à mão, conferida no catálogo do DataViva.
/// </summary>
public static class NomesDeNegocio
{
    /// <summary>Chaves sem acento, minúsculas e no singular.</summary>
    public static readonly IReadOnlyDictionary<string, string> Todos = new Dictionary<string, string>
    {
        // Comércio (seção G)
        ["farmacia"] = "47717", ["drogaria"] = "47717",
        ["pet shop"] = "47890", ["petshop"] = "47890", ["floricultura"] = "47890",
        ["supermercado"] = "47113",
        ["mercadinho"] = "47121", ["mercearia"] = "47121", ["minimercado"] = "47121",
        ["loja de roupa"] = "47814", ["boutique"] = "47814",
        ["otica"] = "47741",
        ["material de construcao"] = "47440", ["ferragem"] = "47440",
        ["loja de movei"] = "47547",
        ["posto de gasolina"] = "47318", ["posto de combustivel"] = "47318",
        ["acougue"] = "47229", ["hortifruti"] = "47245", ["sacolao"] = "47245", ["quitanda"] = "47245",
        ["papelaria"] = "47610", ["livraria"] = "47610",
        ["loja de celular"] = "47521",
        ["loja de calcado"] = "47822", ["sapataria"] = "47822",
        ["perfumaria"] = "47725", ["loja de cosmetico"] = "47725",
        ["loja de brinquedo"] = "47636",
        ["padaria"] = "47211", ["confeitaria"] = "47211",
        ["oficina mecanica"] = "45200", ["oficina"] = "45200", ["mecanica"] = "45200",
        ["borracharia"] = "45200", ["lava jato"] = "45200", ["funilaria"] = "45200",

        // Alimentação e hospedagem (seção I)
        ["restaurante"] = "56112", ["lanchonete"] = "56112", ["bar"] = "56112", ["pizzaria"] = "56112",
        ["hamburgueria"] = "56112", ["sorveteria"] = "56112", ["cafeteria"] = "56112",
        ["buffet"] = "56201", ["bufe"] = "56201",
        ["hotel"] = "55108", ["pousada"] = "55108", ["motel"] = "55108",

        // Serviços pessoais, saúde e educação (seções S, Q, P, R)
        ["salao de beleza"] = "96025", ["salao"] = "96025", ["barbearia"] = "96025",
        ["cabeleireiro"] = "96025", ["manicure"] = "96025",
        ["clinica de estetica"] = "96092", ["estetica"] = "96092",
        ["lavanderia"] = "96017",
        ["academia"] = "93131",
        ["dentista"] = "86305", ["clinica odontologica"] = "86305", ["consultorio odontologico"] = "86305",
        ["clinica"] = "86305", ["consultorio"] = "86305",
        ["creche"] = "85112", ["escola de idioma"] = "85937", ["curso de ingle"] = "85937",
        ["autoescola"] = "85996", ["auto escola"] = "85996",
        ["assistencia tecnica"] = "95118",

        // Serviços profissionais e outros
        ["clinica veterinaria"] = "75001", ["veterinario"] = "75001",
        ["advocacia"] = "69117", ["escritorio de advocacia"] = "69117",
        ["contabilidade"] = "69206", ["escritorio de contabilidade"] = "69206",
        ["imobiliaria"] = "68218",
        ["transporte escolar"] = "49248",
        ["empresa de software"] = "62015", ["software house"] = "62015", ["desenvolvimento de software"] = "62015",
        // Caso real: "empresa de construir software" não batia com nenhuma chave; "software" sozinho
        // é sempre desenvolvimento de programas na CNAE.
        ["software"] = "62015", ["fabrica de software"] = "62015",
    };

    /// <summary>A classe do nome mais específico (mais longo) citado no texto, ou null.</summary>
    public static string? Classe(string texto)
    {
        var normalizado = " " + string.Join(' ', TextoBusca.Normalizar(texto).Split(' ').Select(Singular)) + " ";
        normalizado = normalizado.Replace('-', ' ');
        return Todos
            .Where(par => Regex.IsMatch(normalizado, $@"\b{Regex.Escape(par.Key)}\b"))
            .OrderByDescending(par => par.Key.Length)
            .Select(par => par.Value)
            .FirstOrDefault();
    }

    /// <summary>"roupas" → "roupa"; palavras curtas ("bar", "mais") ficam como estão.</summary>
    public static string Singular(string palavra) =>
        palavra.Length > 4 && palavra.EndsWith('s') ? palavra[..^1] : palavra;
}
