using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SauceNAO.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchHistoryUserUpdatedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "ix_search_records_user_id", table: "search_records");

            migrationBuilder.CreateIndex(
                name: "ix_search_records_user_id_updated_at",
                table: "search_records",
                columns: new[] { "user_id", "updated_at" },
                descending: new[] { false, true }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_search_records_user_id_updated_at",
                table: "search_records"
            );

            migrationBuilder.CreateIndex(
                name: "ix_search_records_user_id",
                table: "search_records",
                column: "user_id"
            );
        }
    }
}
