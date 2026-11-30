using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CumbucaSaas.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TiposDePratoERegistroDiario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PessoasAtendidas",
                table: "Producoes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuilosProduzidos",
                table: "Producoes",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuilosSobra",
                table: "Producoes",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            // O tipo "principal" (Id 1) saiu: os pratos dele viram "outros" (Id 8).
            migrationBuilder.Sql("UPDATE \"Pratos\" SET \"TipoId\" = 8 WHERE \"TipoId\" = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PessoasAtendidas",
                table: "Producoes");

            migrationBuilder.DropColumn(
                name: "QuilosProduzidos",
                table: "Producoes");

            migrationBuilder.DropColumn(
                name: "QuilosSobra",
                table: "Producoes");
        }
    }
}
