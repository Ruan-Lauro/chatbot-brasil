using Chatbot.Api.Models;

namespace Chatbot.Api.Integrations.Caged;

/// <summary>Os três arquivos mensais do Novo CAGED.</summary>
public enum TipoArquivoCaged
{
    /// <summary>CAGEDMOV: movimentações declaradas no prazo.</summary>
    Movimentacao,
    /// <summary>CAGEDFOR: declaradas depois do prazo (contam no mês em que aconteceram).</summary>
    ForaDoPrazo,
    /// <summary>CAGEDEXC: declarações excluídas (descontam).</summary>
    Exclusao,
}

/// <summary>Total de um mês numa cidade, por família CBO (4 dígitos) ou classe CNAE (5 dígitos).</summary>
public sealed record TotalCaged(int Competencia, string Uf, string Municipio, string Codigo, int Admissoes, int Desligamentos);

public sealed record CagedLido(IReadOnlyList<TotalCaged> PorFamilia, IReadOnlyList<TotalCaged> PorClasse);

/// <summary>
/// Lê os microdados do Novo CAGED (texto UTF-8, ";", uma linha por admissão ou desligamento)
/// e soma por mês, cidade e família CBO / classe CNAE. As primeiras colunas são iguais nos três
/// arquivos; o município tem 6 dígitos (999999 = não identificado) e alguns códigos perderam o
/// zero à esquerda (CBO "10105", subclasse "151201").
/// </summary>
public static class LeitorCaged
{
    private const int ColCompetencia = 0, ColUf = 2, ColMunicipio = 3, ColSubclasse = 5, ColSaldo = 6, ColCbo = 7;

    private static readonly (int Coluna, string Nome)[] CabecalhoEsperado =
    [
        (ColCompetencia, "competenciamov"), (ColUf, "uf"), (ColMunicipio, "municipio"),
        (ColSubclasse, "subclasse"), (ColSaldo, "saldomovimentacao"), (ColCbo, "cbo2002ocupacao"),
    ];

    /// <summary>"CAGEDMOV202510.7z" → Movimentacao; null se o nome não é de um arquivo do CAGED.</summary>
    public static TipoArquivoCaged? TipoDoArquivo(string nome)
    {
        var n = Path.GetFileName(nome).ToUpperInvariant();
        return n.StartsWith("CAGEDMOV") ? TipoArquivoCaged.Movimentacao
            : n.StartsWith("CAGEDFOR") ? TipoArquivoCaged.ForaDoPrazo
            : n.StartsWith("CAGEDEXC") ? TipoArquivoCaged.Exclusao
            : null;
    }

    public static CagedLido Ler(TextReader leitor, TipoArquivoCaged tipo)
    {
        ConferirCabecalho(leitor.ReadLine());
        var sinal = tipo == TipoArquivoCaged.Exclusao ? -1 : 1;

        var porFamilia = new Dictionary<(int, string, string), (int Adm, int Desl)>();
        var porClasse = new Dictionary<(int, string, string), (int Adm, int Desl)>();

        while (leitor.ReadLine() is { } linha)
        {
            var c = linha.Split(';');
            if (c.Length <= ColCbo || !int.TryParse(c[ColCompetencia], out var competencia)) continue;

            var municipio = c[ColMunicipio];
            var admissao = c[ColSaldo] == "1";
            var familia = c[ColCbo].PadLeft(6, '0')[..4];
            var classe = c[ColSubclasse].PadLeft(7, '0')[..5];

            Somar(porFamilia, (competencia, municipio, familia), admissao, sinal);
            Somar(porClasse, (competencia, municipio, classe), admissao, sinal);
        }

        return new CagedLido(Totais(porFamilia), Totais(porClasse));
    }

    private static void Somar(Dictionary<(int, string, string), (int Adm, int Desl)> totais,
        (int, string, string) chave, bool admissao, int sinal)
    {
        var (adm, desl) = totais.GetValueOrDefault(chave);
        totais[chave] = admissao ? (adm + sinal, desl) : (adm, desl + sinal);
    }

    private static List<TotalCaged> Totais(Dictionary<(int, string, string), (int Adm, int Desl)> totais) =>
        totais.Select(t => new TotalCaged(t.Key.Item1, t.Key.Item2[..2], t.Key.Item2, t.Key.Item3, t.Value.Adm, t.Value.Desl))
            .ToList();

    private static void ConferirCabecalho(string? cabecalho)
    {
        var colunas = (cabecalho ?? "").Split(';').Select(c => TextoBusca.Normalizar(c.Trim())).ToArray();
        if (CabecalhoEsperado.Any(e => e.Coluna >= colunas.Length || colunas[e.Coluna] != e.Nome))
        {
            throw new InvalidDataException(
                "O arquivo não tem as colunas do Novo CAGED (competênciamov;região;uf;município;seção;subclasse;" +
                "saldomovimentação;cbo2002ocupação…). Use os arquivos CAGEDMOV/CAGEDFOR/CAGEDEXC do PDET.");
        }
    }
}
