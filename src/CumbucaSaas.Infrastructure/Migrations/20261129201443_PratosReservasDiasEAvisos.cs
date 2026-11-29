using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CumbucaSaas.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PratosReservasDiasEAvisos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Itens",
                table: "Cardapios");

            migrationBuilder.CreateTable(
                name: "Alergenos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alergenos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Avisos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false),
                    AutorUsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Titulo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Mensagem = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    PublicadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiraEm = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Avisos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Avisos_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Avisos_Usuarios_AutorUsuarioId",
                        column: x => x.AutorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiasSemFuncionamento",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    TurnoId = table.Column<int>(type: "integer", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiasSemFuncionamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiasSemFuncionamento_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pratos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TipoId = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pratos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pratos_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reservas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false),
                    EstudanteId = table.Column<int>(type: "integer", nullable: false),
                    CalendarioRefeicaoId = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reservas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Reservas_CalendarioRefeicoes_CalendarioRefeicaoId",
                        column: x => x.CalendarioRefeicaoId,
                        principalTable: "CalendarioRefeicoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Reservas_Estudantes_EstudanteId",
                        column: x => x.EstudanteId,
                        principalTable: "Estudantes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Reservas_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RespostasFeedback",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FeedbackId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RespostasFeedback", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RespostasFeedback_Feedbacks_FeedbackId",
                        column: x => x.FeedbackId,
                        principalTable: "Feedbacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RespostasFeedback_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CardapiosPratos",
                columns: table => new
                {
                    PratoId = table.Column<int>(type: "integer", nullable: false),
                    CardapioId = table.Column<int>(type: "integer", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardapiosPratos", x => new { x.CardapioId, x.PratoId });
                    table.ForeignKey(
                        name: "FK_CardapiosPratos_Cardapios_CardapioId",
                        column: x => x.CardapioId,
                        principalTable: "Cardapios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CardapiosPratos_Pratos_PratoId",
                        column: x => x.PratoId,
                        principalTable: "Pratos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PratosAlergenos",
                columns: table => new
                {
                    AlergenoId = table.Column<int>(type: "integer", nullable: false),
                    PratoId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PratosAlergenos", x => new { x.PratoId, x.AlergenoId });
                    table.ForeignKey(
                        name: "FK_PratosAlergenos_Alergenos_AlergenoId",
                        column: x => x.AlergenoId,
                        principalTable: "Alergenos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PratosAlergenos_Pratos_PratoId",
                        column: x => x.PratoId,
                        principalTable: "Pratos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Alergenos",
                columns: new[] { "Id", "Nome" },
                values: new object[,]
                {
                    { 1, "Glúten" },
                    { 2, "Lactose" },
                    { 3, "Leite" },
                    { 4, "Ovo" },
                    { 5, "Soja" },
                    { 6, "Amendoim" },
                    { 7, "Castanhas" },
                    { 8, "Peixe" },
                    { 9, "Crustáceos" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alergenos_Nome",
                table: "Alergenos",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Avisos_AutorUsuarioId",
                table: "Avisos",
                column: "AutorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Avisos_TenantId",
                table: "Avisos",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_CardapiosPratos_PratoId",
                table: "CardapiosPratos",
                column: "PratoId");

            migrationBuilder.CreateIndex(
                name: "IX_DiasSemFuncionamento_TenantId_Data_TurnoId",
                table: "DiasSemFuncionamento",
                columns: new[] { "TenantId", "Data", "TurnoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pratos_TenantId_Nome",
                table: "Pratos",
                columns: new[] { "TenantId", "Nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PratosAlergenos_AlergenoId",
                table: "PratosAlergenos",
                column: "AlergenoId");

            migrationBuilder.CreateIndex(
                name: "IX_Reservas_CalendarioRefeicaoId",
                table: "Reservas",
                column: "CalendarioRefeicaoId");

            migrationBuilder.CreateIndex(
                name: "IX_Reservas_EstudanteId_CalendarioRefeicaoId",
                table: "Reservas",
                columns: new[] { "EstudanteId", "CalendarioRefeicaoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reservas_TenantId",
                table: "Reservas",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_RespostasFeedback_FeedbackId",
                table: "RespostasFeedback",
                column: "FeedbackId");

            migrationBuilder.CreateIndex(
                name: "IX_RespostasFeedback_UsuarioId",
                table: "RespostasFeedback",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Avisos");

            migrationBuilder.DropTable(
                name: "CardapiosPratos");

            migrationBuilder.DropTable(
                name: "DiasSemFuncionamento");

            migrationBuilder.DropTable(
                name: "PratosAlergenos");

            migrationBuilder.DropTable(
                name: "Reservas");

            migrationBuilder.DropTable(
                name: "RespostasFeedback");

            migrationBuilder.DropTable(
                name: "Alergenos");

            migrationBuilder.DropTable(
                name: "Pratos");

            migrationBuilder.AddColumn<string>(
                name: "Itens",
                table: "Cardapios",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");
        }
    }
}
