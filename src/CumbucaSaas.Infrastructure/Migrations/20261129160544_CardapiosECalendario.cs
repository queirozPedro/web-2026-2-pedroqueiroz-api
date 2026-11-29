using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CumbucaSaas.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CardapiosECalendario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cardapios_CalendarioRefeicoes_CalendarioRefeicaoId",
                table: "Cardapios");

            migrationBuilder.DropTable(
                name: "HorariosFuncionamento");

            migrationBuilder.DropIndex(
                name: "IX_Feedbacks_EstudanteId",
                table: "Feedbacks");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Cardapios",
                table: "Cardapios");

            migrationBuilder.DropColumn(
                name: "PrecoIntegral",
                table: "Cardapios");

            migrationBuilder.DropColumn(
                name: "PrecoSubsidiado",
                table: "Cardapios");

            migrationBuilder.RenameColumn(
                name: "CalendarioRefeicaoId",
                table: "Cardapios",
                newName: "TurnoId");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "AlmocoAbertura",
                table: "Tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "AlmocoFechamento",
                table: "Tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<decimal>(
                name: "AlmocoPrecoAluno",
                table: "Tenants",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AlmocoPrecoVisitante",
                table: "Tenants",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "JantaAbertura",
                table: "Tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "JantaFechamento",
                table: "Tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<decimal>(
                name: "JantaPrecoAluno",
                table: "Tenants",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "JantaPrecoVisitante",
                table: "Tenants",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CalendarioRefeicaoId",
                table: "Feedbacks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Id",
                table: "Cardapios",
                type: "integer",
                nullable: false,
                defaultValue: 0)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<string>(
                name: "Nome",
                table: "Cardapios",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "Cardapios",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CardapioId",
                table: "CalendarioRefeicoes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_Cardapios",
                table: "Cardapios",
                column: "Id");

            migrationBuilder.UpdateData(
                table: "Tenants",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "AlmocoAbertura", "AlmocoFechamento", "AlmocoPrecoAluno", "AlmocoPrecoVisitante", "JantaAbertura", "JantaFechamento", "JantaPrecoAluno", "JantaPrecoVisitante" },
                values: new object[] { new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0), null, null, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0), null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Feedbacks_CalendarioRefeicaoId",
                table: "Feedbacks",
                column: "CalendarioRefeicaoId");

            migrationBuilder.CreateIndex(
                name: "IX_Feedbacks_EstudanteId_CalendarioRefeicaoId",
                table: "Feedbacks",
                columns: new[] { "EstudanteId", "CalendarioRefeicaoId" },
                unique: true,
                filter: "\"CalendarioRefeicaoId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Cardapios_TenantId_TurnoId_Nome",
                table: "Cardapios",
                columns: new[] { "TenantId", "TurnoId", "Nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CalendarioRefeicoes_CardapioId",
                table: "CalendarioRefeicoes",
                column: "CardapioId");

            migrationBuilder.AddForeignKey(
                name: "FK_CalendarioRefeicoes_Cardapios_CardapioId",
                table: "CalendarioRefeicoes",
                column: "CardapioId",
                principalTable: "Cardapios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cardapios_Tenants_TenantId",
                table: "Cardapios",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Feedbacks_CalendarioRefeicoes_CalendarioRefeicaoId",
                table: "Feedbacks",
                column: "CalendarioRefeicaoId",
                principalTable: "CalendarioRefeicoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CalendarioRefeicoes_Cardapios_CardapioId",
                table: "CalendarioRefeicoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Cardapios_Tenants_TenantId",
                table: "Cardapios");

            migrationBuilder.DropForeignKey(
                name: "FK_Feedbacks_CalendarioRefeicoes_CalendarioRefeicaoId",
                table: "Feedbacks");

            migrationBuilder.DropIndex(
                name: "IX_Feedbacks_CalendarioRefeicaoId",
                table: "Feedbacks");

            migrationBuilder.DropIndex(
                name: "IX_Feedbacks_EstudanteId_CalendarioRefeicaoId",
                table: "Feedbacks");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Cardapios",
                table: "Cardapios");

            migrationBuilder.DropIndex(
                name: "IX_Cardapios_TenantId_TurnoId_Nome",
                table: "Cardapios");

            migrationBuilder.DropIndex(
                name: "IX_CalendarioRefeicoes_CardapioId",
                table: "CalendarioRefeicoes");

            migrationBuilder.DropColumn(
                name: "AlmocoAbertura",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "AlmocoFechamento",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "AlmocoPrecoAluno",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "AlmocoPrecoVisitante",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "JantaAbertura",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "JantaFechamento",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "JantaPrecoAluno",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "JantaPrecoVisitante",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "CalendarioRefeicaoId",
                table: "Feedbacks");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "Cardapios");

            migrationBuilder.DropColumn(
                name: "Nome",
                table: "Cardapios");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Cardapios");

            migrationBuilder.DropColumn(
                name: "CardapioId",
                table: "CalendarioRefeicoes");

            migrationBuilder.RenameColumn(
                name: "TurnoId",
                table: "Cardapios",
                newName: "CalendarioRefeicaoId");

            migrationBuilder.AddColumn<decimal>(
                name: "PrecoIntegral",
                table: "Cardapios",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PrecoSubsidiado",
                table: "Cardapios",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddPrimaryKey(
                name: "PK_Cardapios",
                table: "Cardapios",
                column: "CalendarioRefeicaoId");

            migrationBuilder.CreateTable(
                name: "HorariosFuncionamento",
                columns: table => new
                {
                    TenantId = table.Column<int>(type: "integer", nullable: false),
                    DiaSemana = table.Column<int>(type: "integer", nullable: false),
                    TurnoId = table.Column<int>(type: "integer", nullable: false),
                    Abertura = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Fechamento = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HorariosFuncionamento", x => new { x.TenantId, x.DiaSemana, x.TurnoId });
                    table.ForeignKey(
                        name: "FK_HorariosFuncionamento_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "HorariosFuncionamento",
                columns: new[] { "DiaSemana", "TenantId", "TurnoId", "Abertura", "Fechamento" },
                values: new object[,]
                {
                    { 1, 1, 1, new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0) },
                    { 1, 1, 2, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0) },
                    { 2, 1, 1, new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0) },
                    { 2, 1, 2, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0) },
                    { 3, 1, 1, new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0) },
                    { 3, 1, 2, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0) },
                    { 4, 1, 1, new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0) },
                    { 4, 1, 2, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0) },
                    { 5, 1, 1, new TimeOnly(11, 0, 0), new TimeOnly(13, 30, 0) },
                    { 5, 1, 2, new TimeOnly(17, 0, 0), new TimeOnly(19, 0, 0) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Feedbacks_EstudanteId",
                table: "Feedbacks",
                column: "EstudanteId");

            migrationBuilder.AddForeignKey(
                name: "FK_Cardapios_CalendarioRefeicoes_CalendarioRefeicaoId",
                table: "Cardapios",
                column: "CalendarioRefeicaoId",
                principalTable: "CalendarioRefeicoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
