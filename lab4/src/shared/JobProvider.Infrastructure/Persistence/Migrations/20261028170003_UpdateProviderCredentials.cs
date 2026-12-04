using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobProvider.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateProviderCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Password",
                table: "ProviderApiKeys",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RedirectURI",
                table: "ProviderApiKeys",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "ProviderApiKeys",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Password",
                table: "ProviderApiKeys");

            migrationBuilder.DropColumn(
                name: "RedirectURI",
                table: "ProviderApiKeys");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "ProviderApiKeys");
        }
    }
}
