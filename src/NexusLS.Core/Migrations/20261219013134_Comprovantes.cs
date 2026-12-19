using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusLS.Core.Migrations
{
    /// <inheritdoc />
    public partial class Comprovantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ComprovantePastas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprovantePastas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Comprovantes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Categoria = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Data = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: true),
                    LigadoTipo = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    LigadoTexto = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Observacao = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    ArquivoNome = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    Tamanho = table.Column<long>(type: "INTEGER", nullable: false),
                    Conteudo = table.Column<byte[]>(type: "BLOB", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Comprovantes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ComprovantePastas_Nome",
                table: "ComprovantePastas",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Comprovantes_Categoria",
                table: "Comprovantes",
                column: "Categoria");

            migrationBuilder.CreateIndex(
                name: "IX_Comprovantes_Data",
                table: "Comprovantes",
                column: "Data");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ComprovantePastas");

            migrationBuilder.DropTable(
                name: "Comprovantes");
        }
    }
}
