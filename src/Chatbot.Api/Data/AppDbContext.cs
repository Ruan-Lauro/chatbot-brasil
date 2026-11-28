using Chatbot.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chatbot.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MunicipioRef> Municipios => Set<MunicipioRef>();
    public DbSet<OcupacaoRef> Ocupacoes => Set<OcupacaoRef>();
    public DbSet<SetorRef> Setores => Set<SetorRef>();
    public DbSet<CacheConsulta> CacheConsultas => Set<CacheConsulta>();
    public DbSet<FormadosCursoUf> FormadosCursos => Set<FormadosCursoUf>();
    public DbSet<CursoPublicoRef> CursosPublicos => Set<CursoPublicoRef>();
    public DbSet<CagedOcupacaoMes> CagedOcupacoes => Set<CagedOcupacaoMes>();
    public DbSet<CagedSetorMes> CagedSetores => Set<CagedSetorMes>();
    public DbSet<UsoIa> UsosIa => Set<UsoIa>();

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

        modelBuilder.Entity<SetorRef>(e =>
        {
            e.ToTable("setor_ref");
            e.HasKey(s => s.CodigoSubclasse);
            e.Property(s => s.CodigoSubclasse).HasColumnName("codigo_subclasse").HasMaxLength(7);
            e.Property(s => s.NomeSubclasse).HasColumnName("nome_subclasse").HasMaxLength(300);
            e.Property(s => s.NomeSubclasseNormalizado).HasColumnName("nome_subclasse_normalizado").HasMaxLength(300);
            e.Property(s => s.CnaeClasse).HasColumnName("cnae_classe").HasMaxLength(5);
            e.Property(s => s.NomeClasse).HasColumnName("nome_classe").HasMaxLength(300);
            e.Property(s => s.NomeClasseNormalizado).HasColumnName("nome_classe_normalizado").HasMaxLength(300);
            e.Property(s => s.Secao).HasColumnName("secao").HasMaxLength(1);
            e.HasIndex(s => s.CnaeClasse);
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

        modelBuilder.Entity<FormadosCursoUf>(e =>
        {
            e.ToTable("formados_curso_uf");
            e.HasKey(f => new { f.Ano, f.Uf, f.Cine });
            e.Property(f => f.Ano).HasColumnName("ano");
            e.Property(f => f.Uf).HasColumnName("uf").HasMaxLength(2);
            e.Property(f => f.Cine).HasColumnName("cine").HasMaxLength(7);
            e.Property(f => f.NomeCurso).HasColumnName("nome_curso").HasMaxLength(200);
            e.Property(f => f.Concluintes).HasColumnName("concluintes");
            e.Property(f => f.Ingressantes).HasColumnName("ingressantes");
            e.Property(f => f.Matriculas).HasColumnName("matriculas");
        });

        modelBuilder.Entity<CursoPublicoRef>(e =>
        {
            e.ToTable("curso_publico");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).HasColumnName("id");
            e.Property(c => c.Ano).HasColumnName("ano");
            e.Property(c => c.CodigoMunicipio).HasColumnName("codigo_municipio").HasMaxLength(7);
            e.Property(c => c.Uf).HasColumnName("uf").HasMaxLength(2);
            e.Property(c => c.Cine).HasColumnName("cine").HasMaxLength(7);
            e.Property(c => c.Instituicao).HasColumnName("instituicao").HasMaxLength(300);
            e.Property(c => c.NomeCurso).HasColumnName("nome_curso").HasMaxLength(300);
            e.Property(c => c.Presencial).HasColumnName("presencial");
            e.Property(c => c.Concluintes).HasColumnName("concluintes");
            e.Property(c => c.Vagas).HasColumnName("vagas");
            e.HasIndex(c => new { c.Ano, c.CodigoMunicipio });
            e.HasIndex(c => new { c.Ano, c.Uf });
        });

        modelBuilder.Entity<CagedOcupacaoMes>(e =>
        {
            e.ToTable("caged_ocupacao");
            e.HasKey(c => new { c.Arquivo, c.Competencia, c.Municipio, c.Familia });
            e.Property(c => c.Arquivo).HasColumnName("arquivo").HasMaxLength(20);
            e.Property(c => c.Competencia).HasColumnName("competencia");
            e.Property(c => c.Uf).HasColumnName("uf").HasMaxLength(2);
            e.Property(c => c.Municipio).HasColumnName("municipio").HasMaxLength(6);
            e.Property(c => c.Familia).HasColumnName("familia").HasMaxLength(4);
            e.Property(c => c.Admissoes).HasColumnName("admissoes");
            e.Property(c => c.Desligamentos).HasColumnName("desligamentos");
            e.HasIndex(c => new { c.Familia, c.Competencia });
        });

        modelBuilder.Entity<CagedSetorMes>(e =>
        {
            e.ToTable("caged_setor");
            e.HasKey(c => new { c.Arquivo, c.Competencia, c.Municipio, c.Classe });
            e.Property(c => c.Arquivo).HasColumnName("arquivo").HasMaxLength(20);
            e.Property(c => c.Competencia).HasColumnName("competencia");
            e.Property(c => c.Uf).HasColumnName("uf").HasMaxLength(2);
            e.Property(c => c.Municipio).HasColumnName("municipio").HasMaxLength(6);
            e.Property(c => c.Classe).HasColumnName("classe").HasMaxLength(5);
            e.Property(c => c.Admissoes).HasColumnName("admissoes");
            e.Property(c => c.Desligamentos).HasColumnName("desligamentos");
            e.HasIndex(c => new { c.Classe, c.Competencia });
        });

        modelBuilder.Entity<UsoIa>(e =>
        {
            e.ToTable("uso_ia");
            e.HasKey(u => new { u.Dia, u.Modelo });
            e.Property(u => u.Dia).HasColumnName("dia");
            e.Property(u => u.Modelo).HasColumnName("modelo").HasMaxLength(100);
            e.Property(u => u.Chamadas).HasColumnName("chamadas");
            e.Property(u => u.TokensEntrada).HasColumnName("tokens_entrada");
            e.Property(u => u.TokensSaida).HasColumnName("tokens_saida");
            e.Property(u => u.CustoUsd).HasColumnName("custo_usd").HasPrecision(12, 6);
        });
    }
}
