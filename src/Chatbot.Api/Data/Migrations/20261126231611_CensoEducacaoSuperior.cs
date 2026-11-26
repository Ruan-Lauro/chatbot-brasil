using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Chatbot.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CensoEducacaoSuperior : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "curso_publico",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ano = table.Column<int>(type: "integer", nullable: false),
                    codigo_municipio = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    cine = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    instituicao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    nome_curso = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    presencial = table.Column<bool>(type: "boolean", nullable: false),
                    concluintes = table.Column<int>(type: "integer", nullable: false),
                    vagas = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_curso_publico", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "formados_curso_uf",
                columns: table => new
                {
                    ano = table.Column<int>(type: "integer", nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    cine = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    nome_curso = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    concluintes = table.Column<int>(type: "integer", nullable: false),
                    ingressantes = table.Column<int>(type: "integer", nullable: false),
                    matriculas = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_formados_curso_uf", x => new { x.ano, x.uf, x.cine });
                });

            migrationBuilder.CreateIndex(
                name: "IX_curso_publico_ano_codigo_municipio",
                table: "curso_publico",
                columns: new[] { "ano", "codigo_municipio" });

            migrationBuilder.CreateIndex(
                name: "IX_curso_publico_ano_uf",
                table: "curso_publico",
                columns: new[] { "ano", "uf" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "curso_publico");

            migrationBuilder.DropTable(
                name: "formados_curso_uf");
        }
    }
}
