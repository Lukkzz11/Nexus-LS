using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusLS.Core.Migrations
{
    /// <inheritdoc />
    public partial class FuncionarioPagamentoLancamentosEArquivos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FuncionarioArquivos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FuncionarioId = table.Column<int>(type: "INTEGER", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Data = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Tamanho = table.Column<long>(type: "INTEGER", nullable: false),
                    Conteudo = table.Column<byte[]>(type: "BLOB", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioArquivos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FuncionarioLancamentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FuncionarioId = table.Column<int>(type: "INTEGER", nullable: false),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Motivo = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Periodo = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioLancamentos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FuncionarioPagamentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FuncionarioId = table.Column<int>(type: "INTEGER", nullable: false),
                    Frequencia = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    DiaPagamento = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    ValeTransporteCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    ValeAlimentacaoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    MetaMensalCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    BonusMetaCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    FormaRecebimento = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ChavePix = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioPagamentos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioArquivos_FuncionarioId",
                table: "FuncionarioArquivos",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioLancamentos_FuncionarioId_Data",
                table: "FuncionarioLancamentos",
                columns: new[] { "FuncionarioId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioPagamentos_FuncionarioId",
                table: "FuncionarioPagamentos",
                column: "FuncionarioId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FuncionarioArquivos");

            migrationBuilder.DropTable(
                name: "FuncionarioLancamentos");

            migrationBuilder.DropTable(
                name: "FuncionarioPagamentos");
        }
    }
}
