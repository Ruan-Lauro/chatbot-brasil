namespace Chatbot.Api.Models;

/// <summary>Emprego formal (RAIS) ao longo dos anos: quantidade de vínculos e salário médio mensal.</summary>
public sealed record SerieEmprego(SerieTemporal Vinculos, SerieTemporal SalarioMedio);

/// <summary>Uma linha do catálogo CBO: ocupação (6 dígitos) e a família a que pertence (4 dígitos).</summary>
public sealed record OcupacaoCatalogo(string CodigoOcupacao, string NomeOcupacao, string CboFamilia, string NomeFamilia);
