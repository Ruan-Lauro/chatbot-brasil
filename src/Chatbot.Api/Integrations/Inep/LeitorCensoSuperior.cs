using Chatbot.Api.Models;
using System.Globalization;
using System.Text;

namespace Chatbot.Api.Integrations.Inep;

/// <summary>Formados (concluintes) num ano, somados por estado e curso (código CINE).</summary>
/// <param name="Uf">Sigla do estado; vazio para cursos sem município informado (entram só no total do Brasil).</param>
public sealed record FormadosPorCurso(int Ano, string Uf, string Cine, string NomeCurso, int Concluintes, int Ingressantes, int Matriculas);

/// <summary>Curso de graduação público e gratuito oferecido num município (presencial ou polo a distância).</summary>
public sealed record CursoPublico(
    int Ano, string CodigoMunicipio, string Uf, string Cine, string Instituicao, string NomeCurso,
    bool Presencial, int Concluintes, int Vagas);

public sealed record CensoSuperiorLido(int Ano, IReadOnlyList<FormadosPorCurso> Formados, IReadOnlyList<CursoPublico> Publicos);

/// <summary>
/// Lê os microdados do Censo da Educação Superior (INEP): CSV em Latin-1, separado por ";",
/// uma linha por curso e município (os cursos a distância vêm separados por polo).
/// Guarda só o que o chat usa: formados por estado e curso, e os cursos públicos gratuitos.
/// </summary>
public static class LeitorCensoSuperior
{
    private const string Graduacao = "1";
    private const string RedePublica = "1";
    private const string Presencial = "1";

    /// <summary>Arquivo MICRODADOS_ED_SUP_IES: código da instituição → "Nome (SIGLA)".</summary>
    public static Dictionary<string, string> LerInstituicoes(TextReader leitor)
    {
        var colunas = Cabecalho(leitor);
        int codigo = colunas["CO_IES"], nome = colunas["NO_IES"], sigla = colunas["SG_IES"];

        var instituicoes = new Dictionary<string, string>();
        while (leitor.ReadLine() is { } linha)
        {
            if (linha.Length == 0) continue;
            var c = DividirLinha(linha);
            var nomeProprio = NomeProprio(c[nome]);
            instituicoes[c[codigo]] = string.IsNullOrWhiteSpace(c[sigla]) ? nomeProprio : $"{nomeProprio} ({c[sigla].Trim()})";
        }
        return instituicoes;
    }

    /// <summary>Arquivo MICRODADOS_CADASTRO_CURSOS: soma os formados e separa os cursos públicos gratuitos.</summary>
    public static CensoSuperiorLido LerCursos(TextReader leitor, IReadOnlyDictionary<string, string> instituicoes)
    {
        var col = Cabecalho(leitor);
        int iAno = col["NU_ANO_CENSO"], iUf = col["SG_UF"], iMunicipio = col["CO_MUNICIPIO"], iRede = col["TP_REDE"],
            iIes = col["CO_IES"], iCurso = col["NO_CURSO"], iCine = ColunaCine(col), iNomeCine = col["NO_CINE_ROTULO"],
            iGratuito = col["IN_GRATUITO"], iModalidade = col["TP_MODALIDADE_ENSINO"], iNivel = col["TP_NIVEL_ACADEMICO"],
            iQtCurso = col["QT_CURSO"], iVagas = col["QT_VG_TOTAL"], iIng = col["QT_ING"], iMat = col["QT_MAT"], iConc = col["QT_CONC"];

        var ano = 0;
        var formados = new Dictionary<(string Uf, string Cine), (string Nome, int Conc, int Ing, int Mat)>();
        var publicos = new Dictionary<(string Mun, string Cine, string Ies, string Curso, bool Presencial), CursoPublico>();

        while (leitor.ReadLine() is { } linha)
        {
            if (linha.Length == 0) continue;
            var c = DividirLinha(linha);
            if (c[iNivel] != Graduacao) continue; // cursos sequenciais não são graduação

            ano = Inteiro(c[iAno]);
            var cine = CursosDaOcupacao.CodigoAtual(c[iCine].Trim('"')); // Censos antigos usam códigos de antes de 2024
            int conc = Inteiro(c[iConc]), ing = Inteiro(c[iIng]), mat = Inteiro(c[iMat]);

            var chave = (c[iUf], cine);
            var atual = formados.GetValueOrDefault(chave, (c[iNomeCine], 0, 0, 0));
            formados[chave] = (atual.Item1, atual.Item2 + conc, atual.Item3 + ing, atual.Item4 + mat);

            var ativo = Inteiro(c[iQtCurso]) > 0 || mat > 0;
            if (c[iRede] == RedePublica && c[iGratuito] == "1" && c[iMunicipio].Length == 7 && ativo)
            {
                var instituicao = instituicoes.GetValueOrDefault(c[iIes], $"Instituição {c[iIes]}");
                var nomeCurso = NomeProprio(c[iCurso]);
                var presencial = c[iModalidade] == Presencial;
                var k = (c[iMunicipio], cine, instituicao, nomeCurso, presencial);
                publicos[k] = publicos.TryGetValue(k, out var p)
                    ? p with { Concluintes = p.Concluintes + conc, Vagas = p.Vagas + Inteiro(c[iVagas]) }
                    : new CursoPublico(ano, c[iMunicipio], c[iUf], cine, instituicao, nomeCurso, presencial, conc, Inteiro(c[iVagas]));
            }
        }

        var listaFormados = formados
            .Select(f => new FormadosPorCurso(ano, f.Key.Uf, f.Key.Cine, f.Value.Nome, f.Value.Conc, f.Value.Ing, f.Value.Mat))
            .ToList();
        return new CensoSuperiorLido(ano, listaFormados, publicos.Values.ToList());
    }

    /// <summary>Divide uma linha CSV por ";", respeitando campos entre aspas (com "" como aspas literais).</summary>
    public static string[] DividirLinha(string linha)
    {
        if (!linha.Contains('"')) return linha.Split(';');

        var campos = new List<string>();
        var atual = new StringBuilder();
        var entreAspas = false;
        for (var i = 0; i < linha.Length; i++)
        {
            var ch = linha[i];
            if (entreAspas)
            {
                if (ch != '"') atual.Append(ch);
                else if (i + 1 < linha.Length && linha[i + 1] == '"') { atual.Append('"'); i++; }
                else entreAspas = false;
            }
            else if (ch == '"') entreAspas = true;
            else if (ch == ';') { campos.Add(atual.ToString()); atual.Clear(); }
            else atual.Append(ch);
        }
        campos.Add(atual.ToString());
        return campos.ToArray();
    }

    private static readonly HashSet<string> Conectivos = ["de", "da", "do", "das", "dos", "e", "em", "para"];
    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <summary>"UNIVERSIDADE FEDERAL DO PIAUÍ" → "Universidade Federal do Piauí".</summary>
    public static string NomeProprio(string texto)
    {
        var palavras = texto.Trim().ToLower(PtBr).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < palavras.Length; i++)
        {
            var p = palavras[i];
            if (i > 0 && Conectivos.Contains(p)) continue;
            var inicio = p.TakeWhile(ch => !char.IsLetter(ch)).Count(); // ex.: aspas antes da palavra
            if (inicio < p.Length)
                palavras[i] = p[..inicio] + char.ToUpper(p[inicio], PtBr) + p[(inicio + 1)..];
        }
        return string.Join(' ', palavras);
    }

    /// <summary>Código CINE do curso: no Censo de 2020 a coluna se chama CO_CINE_ROTULO2.</summary>
    private static int ColunaCine(Dictionary<string, int> colunas) =>
        colunas.TryGetValue("CO_CINE_ROTULO", out var i) ? i : colunas["CO_CINE_ROTULO2"];

    private static Dictionary<string, int> Cabecalho(TextReader leitor)
    {
        var linha = leitor.ReadLine() ?? throw new InvalidDataException("Arquivo do INEP vazio.");
        return DividirLinha(linha.TrimStart('﻿'))
            .Select((nome, i) => (nome, i))
            .ToDictionary(x => x.nome, x => x.i);
    }

    private static int Inteiro(string texto) => int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
