using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chatbot.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cache_consulta",
                columns: table => new
                {
                    chave = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    fonte = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cache_consulta", x => x.chave);
                });

            migrationBuilder.CreateTable(
                name: "municipio_ref",
                columns: table => new
                {
                    codigo_ibge = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    nome_normalizado = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_municipio_ref", x => x.codigo_ibge);
                });

            migrationBuilder.CreateTable(
                name: "ocupacao_ref",
                columns: table => new
                {
                    codigo_ocupacao = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    nome_ocupacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nome_ocupacao_normalizado = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cbo_familia = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    nome_familia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nome_familia_normalizado = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocupacao_ref", x => x.codigo_ocupacao);
                });

            migrationBuilder.CreateIndex(
                name: "IX_municipio_ref_nome_normalizado",
                table: "municipio_ref",
                column: "nome_normalizado");

            migrationBuilder.CreateIndex(
                name: "IX_ocupacao_ref_cbo_familia",
                table: "ocupacao_ref",
                column: "cbo_familia");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cache_consulta");

            migrationBuilder.DropTable(
                name: "municipio_ref");

            migrationBuilder.DropTable(
                name: "ocupacao_ref");
        }
    }
}
