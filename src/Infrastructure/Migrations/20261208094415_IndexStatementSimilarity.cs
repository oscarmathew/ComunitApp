using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IndexStatementSimilarity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_StatementRows_CommunityId_Date_SignedAmount",
                table: "StatementRows",
                columns: new[] { "CommunityId", "Date", "SignedAmount" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StatementRows_CommunityId_Date_SignedAmount",
                table: "StatementRows");
        }
    }
}
