using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chatbot.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CatalogoSetores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "setor_ref",
                columns: table => new
                {
                    codigo_subclasse = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    nome_subclasse = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    nome_subclasse_normalizado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    cnae_classe = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    nome_classe = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    nome_classe_normalizado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    secao = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_setor_ref", x => x.codigo_subclasse);
                });

            migrationBuilder.CreateIndex(
                name: "IX_setor_ref_cnae_classe",
                table: "setor_ref",
                column: "cnae_classe");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "setor_ref");
        }
    }
}
