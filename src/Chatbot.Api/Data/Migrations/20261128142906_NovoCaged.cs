using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chatbot.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NovoCaged : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "caged_ocupacao",
                columns: table => new
                {
                    arquivo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    competencia = table.Column<int>(type: "integer", nullable: false),
                    municipio = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    familia = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    admissoes = table.Column<int>(type: "integer", nullable: false),
                    desligamentos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caged_ocupacao", x => new { x.arquivo, x.competencia, x.municipio, x.familia });
                });

            migrationBuilder.CreateTable(
                name: "caged_setor",
                columns: table => new
                {
                    arquivo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    competencia = table.Column<int>(type: "integer", nullable: false),
                    municipio = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    classe = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    admissoes = table.Column<int>(type: "integer", nullable: false),
                    desligamentos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caged_setor", x => new { x.arquivo, x.competencia, x.municipio, x.classe });
                });

            migrationBuilder.CreateIndex(
                name: "IX_caged_ocupacao_familia_competencia",
                table: "caged_ocupacao",
                columns: new[] { "familia", "competencia" });

            migrationBuilder.CreateIndex(
                name: "IX_caged_setor_classe_competencia",
                table: "caged_setor",
                columns: new[] { "classe", "competencia" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "caged_ocupacao");

            migrationBuilder.DropTable(
                name: "caged_setor");
        }
    }
}
