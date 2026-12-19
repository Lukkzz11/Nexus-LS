using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusLS.Core.Migrations
{
    /// <inheritdoc />
    public partial class Carteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Cor",
                table: "ContasFinanceiras",
                type: "TEXT",
                maxLength: 9,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Final",
                table: "ContasFinanceiras",
                type: "TEXT",
                maxLength: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarteiraMetas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Escopo = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    MetaCentavos = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarteiraMetas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CartoesCredito",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Bandeira = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    Final = table.Column<string>(type: "TEXT", maxLength: 4, nullable: true),
                    Cor = table.Column<string>(type: "TEXT", maxLength: 9, nullable: false),
                    LimiteCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    DiaFechamento = table.Column<int>(type: "INTEGER", nullable: false),
                    DiaVencimento = table.Column<int>(type: "INTEGER", nullable: false),
                    Ativo = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CartoesCredito", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ComprasCartao",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CartaoId = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Descricao = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PagaEm = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprasCartao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DespesasFixas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Dia = table.Column<int>(type: "INTEGER", nullable: false),
                    Categoria = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Ativa = table.Column<bool>(type: "INTEGER", nullable: false),
                    LancarSozinho = table.Column<bool>(type: "INTEGER", nullable: false),
                    UltimoMes = table.Column<string>(type: "TEXT", maxLength: 7, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DespesasFixas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarteiraMetas_Escopo",
                table: "CarteiraMetas",
                column: "Escopo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprasCartao_CartaoId_Data",
                table: "ComprasCartao",
                columns: new[] { "CartaoId", "Data" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarteiraMetas");

            migrationBuilder.DropTable(
                name: "CartoesCredito");

            migrationBuilder.DropTable(
                name: "ComprasCartao");

            migrationBuilder.DropTable(
                name: "DespesasFixas");

            migrationBuilder.DropColumn(
                name: "Cor",
                table: "ContasFinanceiras");

            migrationBuilder.DropColumn(
                name: "Final",
                table: "ContasFinanceiras");
        }
    }
}
