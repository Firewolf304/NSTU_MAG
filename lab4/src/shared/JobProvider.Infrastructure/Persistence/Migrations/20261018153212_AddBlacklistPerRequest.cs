using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobProvider.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBlacklistPerRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SearchQueryBlacklistPhrases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SearchQueryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Phrase = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchQueryBlacklistPhrases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SearchQueryBlacklistPhrases_SearchQueries_SearchQueryId",
                        column: x => x.SearchQueryId,
                        principalTable: "SearchQueries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SearchQueryBlacklistPhrases_SearchQueryId_Phrase",
                table: "SearchQueryBlacklistPhrases",
                columns: new[] { "SearchQueryId", "Phrase" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SearchQueryBlacklistPhrases");
        }
    }
}
