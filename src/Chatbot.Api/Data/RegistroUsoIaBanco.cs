using Chatbot.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

/// <summary>Quanto já foi gasto com a IA no dia, e o registro de cada chamada (tabela <c>uso_ia</c>).</summary>
public interface IRegistroUsoIa
{
    Task<decimal> GastoDoDiaAsync(DateOnly dia, CancellationToken ct = default);
    Task RegistrarAsync(DateOnly dia, string modelo, int tokensEntrada, int tokensSaida, decimal custoUsd, CancellationToken ct = default);
}

public sealed class RegistroUsoIaBanco(AppDbContext db) : IRegistroUsoIa
{
    public async Task<decimal> GastoDoDiaAsync(DateOnly dia, CancellationToken ct = default) =>
        (await db.UsosIa.AsNoTracking().Where(u => u.Dia == dia).Select(u => u.CustoUsd).ToListAsync(ct)).Sum();

    public async Task RegistrarAsync(DateOnly dia, string modelo, int tokensEntrada, int tokensSaida, decimal custoUsd,
        CancellationToken ct = default)
    {
        var uso = await db.UsosIa.FirstOrDefaultAsync(u => u.Dia == dia && u.Modelo == modelo, ct);
        if (uso is null)
        {
            uso = new UsoIa { Dia = dia, Modelo = modelo };
            db.UsosIa.Add(uso);
        }

        uso.Chamadas++;
        uso.TokensEntrada += tokensEntrada;
        uso.TokensSaida += tokensSaida;
        uso.CustoUsd += custoUsd;
        await db.SaveChangesAsync(ct);
    }
}
