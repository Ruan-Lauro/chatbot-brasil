using Chatbot.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MunicipioRef> Municipios => Set<MunicipioRef>();
    public DbSet<OcupacaoRef> Ocupacoes => Set<OcupacaoRef>();
    public DbSet<CacheConsulta> CacheConsultas => Set<CacheConsulta>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MunicipioRef>(e =>
        {
            e.ToTable("municipio_ref");
            e.HasKey(m => m.CodigoIbge);
            e.Property(m => m.CodigoIbge).HasColumnName("codigo_ibge").HasMaxLength(7);
            e.Property(m => m.Nome).HasColumnName("nome").HasMaxLength(100);
            e.Property(m => m.Uf).HasColumnName("uf").HasMaxLength(2);
            e.Property(m => m.NomeNormalizado).HasColumnName("nome_normalizado").HasMaxLength(100);
            e.HasIndex(m => m.NomeNormalizado);
        });

        modelBuilder.Entity<OcupacaoRef>(e =>
        {
            e.ToTable("ocupacao_ref");
            e.HasKey(o => o.CodigoOcupacao);
            e.Property(o => o.CodigoOcupacao).HasColumnName("codigo_ocupacao").HasMaxLength(6);
            e.Property(o => o.NomeOcupacao).HasColumnName("nome_ocupacao").HasMaxLength(200);
            e.Property(o => o.NomeOcupacaoNormalizado).HasColumnName("nome_ocupacao_normalizado").HasMaxLength(200);
            e.Property(o => o.CboFamilia).HasColumnName("cbo_familia").HasMaxLength(4);
            e.Property(o => o.NomeFamilia).HasColumnName("nome_familia").HasMaxLength(200);
            e.Property(o => o.NomeFamiliaNormalizado).HasColumnName("nome_familia_normalizado").HasMaxLength(200);
            e.HasIndex(o => o.CboFamilia);
        });

        modelBuilder.Entity<CacheConsulta>(e =>
        {
            e.ToTable("cache_consulta");
            e.HasKey(c => c.Chave);
            e.Property(c => c.Chave).HasColumnName("chave").HasMaxLength(300);
            e.Property(c => c.Fonte).HasColumnName("fonte").HasMaxLength(200);
            e.Property(c => c.Payload).HasColumnName("payload").HasColumnType("jsonb");
            e.Property(c => c.CriadoEm).HasColumnName("criado_em");
            e.Property(c => c.ExpiraEm).HasColumnName("expira_em");
        });
    }
}
