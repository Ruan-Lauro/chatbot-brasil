using Chatbot.Api.Integrations;
using Chatbot.Api.Models;
using Chatbot.Api.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

/// <summary>
/// Admissões e desligamentos dos últimos 12 meses a partir do Novo CAGED já importado
/// (comando <c>importar-caged</c>). A janela termina no mês mais recente importado; o que foi
/// declarado fora do prazo conta no mês em que a movimentação aconteceu, e as exclusões descontam.
/// </summary>
public sealed class FonteMomentoBanco(AppDbContext db, TimeProvider relogio) : IFonteMomento
{
    public const string NomeFonte = "Novo CAGED (Ministério do Trabalho)";
    public const int MesesNaJanela = 12;

    public Task<ResultadoFonte<MomentoEmprego>> ObterOcupacaoAsync(string cboFamilia, Localidade area, CancellationToken ct = default) =>
        SomarAsync(db.CagedOcupacoes.Where(c => c.Familia == cboFamilia)
            .Select(c => new Linha { Arquivo = c.Arquivo, Competencia = c.Competencia, Uf = c.Uf, Municipio = c.Municipio,
                                     Admissoes = c.Admissoes, Desligamentos = c.Desligamentos }), area, ct);

    public Task<ResultadoFonte<MomentoEmprego>> ObterSetorAsync(string cnaeClasse, Localidade area, CancellationToken ct = default) =>
        SomarAsync(db.CagedSetores.Where(c => c.Classe == cnaeClasse)
            .Select(c => new Linha { Arquivo = c.Arquivo, Competencia = c.Competencia, Uf = c.Uf, Municipio = c.Municipio,
                                     Admissoes = c.Admissoes, Desligamentos = c.Desligamentos }), area, ct);

    private async Task<ResultadoFonte<MomentoEmprego>> SomarAsync(IQueryable<Linha> linhas, Localidade area, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var meses = db.CagedOcupacoes.Where(c => c.Arquivo.StartsWith("CAGEDMOV")).Select(c => c.Competencia);
        if (!await meses.AnyAsync(ct))
        {
            return ResultadoFonte<MomentoEmprego>.SemDado(
                "O Novo CAGED ainda não foi importado (dotnet run --project src/Chatbot.Api -- importar-caged <pasta com os .7z>).",
                NomeFonte, agora);
        }

        var fim = await meses.MaxAsync(ct);
        var inicio = Competencia.MesesAntes(fim, MesesNaJanela - 1);
        var consulta = Filtrar(linhas.AsNoTracking(), area).Where(l => l.Competencia >= inicio && l.Competencia <= fim);

        if (!await consulta.AnyAsync(ct))
        {
            return ResultadoFonte<MomentoEmprego>.SemDado(
                $"O CAGED não registra admissões nem desligamentos {area.Em} de {Competencia.Curta(inicio)} a {Competencia.Curta(fim)}.",
                NomeFonte, agora);
        }

        var admissoes = await consulta.SumAsync(l => l.Admissoes, ct);
        var desligamentos = await consulta.SumAsync(l => l.Desligamentos, ct);
        return ResultadoFonte<MomentoEmprego>.Sucesso(new MomentoEmprego(inicio, fim, admissoes, desligamentos), NomeFonte, agora);
    }

    private static IQueryable<Linha> Filtrar(IQueryable<Linha> linhas, Localidade area)
    {
        switch (area.Nivel)
        {
            case NivelLocalidade.Municipio:
                var municipio = area.Codigo[..6]; // o CAGED usa o código IBGE sem o dígito verificador
                return linhas.Where(l => l.Municipio == municipio);
            case NivelLocalidade.Estado:
                return linhas.Where(l => l.Uf == area.Codigo);
            case NivelLocalidade.Regiao:
                var ufs = Geografia.EstadosDaRegiao(area.Codigo).Select(e => e.Codigo).ToList();
                return linhas.Where(l => ufs.Contains(l.Uf));
            default:
                return linhas;
        }
    }

    private sealed class Linha
    {
        public string Arquivo { get; init; } = "";
        public int Competencia { get; init; }
        public string Uf { get; init; } = "";
        public string Municipio { get; init; } = "";
        public int Admissoes { get; init; }
        public int Desligamentos { get; init; }
    }
}
