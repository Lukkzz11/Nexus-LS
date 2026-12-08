using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusLS.Core.Migrations
{
    /// <inheritdoc />
    public partial class LojaContatoETroca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HorarioFuncionamento",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Instagram",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrazoTrocaDias",
                table: "ConfiguracoesLoja",
                type: "INTEGER",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "WhatsApp",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HorarioFuncionamento",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "Instagram",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "PrazoTrocaDias",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "WhatsApp",
                table: "ConfiguracoesLoja");
        }
    }
}
