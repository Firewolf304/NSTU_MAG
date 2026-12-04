using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobProvider.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQualifierFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BlacklistReason",
                table: "Vacancies",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "IsBlacklist",
                table: "Vacancies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Vacancies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "QualityScore",
                table: "Vacancies",
                type: "numeric(5,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SalaryNormalized",
                table: "Vacancies",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TrustScore",
                table: "Vacancies",
                type: "numeric(5,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_IsBlacklist",
                table: "Vacancies",
                column: "IsBlacklist");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_IsDeleted",
                table: "Vacancies",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_QualityScore",
                table: "Vacancies",
                column: "QualityScore");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vacancies_IsBlacklist",
                table: "Vacancies");

            migrationBuilder.DropIndex(
                name: "IX_Vacancies_IsDeleted",
                table: "Vacancies");

            migrationBuilder.DropIndex(
                name: "IX_Vacancies_QualityScore",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "BlacklistReason",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "IsBlacklist",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "QualityScore",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "SalaryNormalized",
                table: "Vacancies");

            migrationBuilder.DropColumn(
                name: "TrustScore",
                table: "Vacancies");
        }
    }
}
