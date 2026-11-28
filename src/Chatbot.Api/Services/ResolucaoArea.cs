using Chatbot.Api.Data;
using Chatbot.Api.DTOs.Requests;
using Chatbot.Api.Models;

namespace Chatbot.Api.Services;

/// <summary>Transforma os filtros de lugar da consulta (município, UF ou região) em <see cref="Localidade"/>.</summary>
public static class ResolucaoArea
{
    /// <summary>Município pelo código IBGE, estado pela sigla/nome, região pelo nome; sem nada, o Brasil.</summary>
    /// <returns>A área, ou o erro (lugar que não existe).</returns>
    public static async Task<(Localidade? Area, string? Erro)> ResolverAsync(
        IRepositorioReferencia repositorio, AnaliseQuery query, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(query.Municipio))
        {
            var municipio = await repositorio.ObterMunicipioAsync(query.Municipio, ct);
            return municipio is null ? (null, $"Não existe município com código IBGE {query.Municipio}.") : (municipio, null);
        }

        if (!string.IsNullOrWhiteSpace(query.Uf))
        {
            var estado = Geografia.Estado(query.Uf);
            return estado is null ? (null, $"Não existe o estado \"{query.Uf}\".") : (estado.Localidade, null);
        }

        if (!string.IsNullOrWhiteSpace(query.Regiao))
        {
            var regiao = Geografia.Regiao(query.Regiao);
            return regiao is null
                ? (null, $"Não existe a região \"{query.Regiao}\". Use norte, nordeste, sudeste, sul ou centro-oeste.")
                : (regiao.Localidade, null);
        }

        return (Localidade.Brasil, null);
    }
}
