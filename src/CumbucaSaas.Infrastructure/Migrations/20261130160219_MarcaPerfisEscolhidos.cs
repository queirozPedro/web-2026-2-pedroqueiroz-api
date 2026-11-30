using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CumbucaSaas.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MarcaPerfisEscolhidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Contas anteriores à escolha de perfil (estudantes do Google e funcionários):
            // ficam como já escolhidas, para não passarem de novo pela tela de escolha.
            migrationBuilder.Sql(
                "UPDATE \"Usuarios\" SET \"PerfilEscolhidoEm\" = \"CriadoEm\" WHERE \"PerfilEscolhidoEm\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
