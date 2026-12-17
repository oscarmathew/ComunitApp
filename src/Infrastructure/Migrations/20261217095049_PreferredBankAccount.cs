using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreferredBankAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPreferred",
                table: "BankAccounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_PreferredPerCommunity",
                table: "BankAccounts",
                column: "CommunityId",
                unique: true,
                filter: "\"IsPreferred\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BankAccounts_PreferredPerCommunity",
                table: "BankAccounts");

            migrationBuilder.DropColumn(
                name: "IsPreferred",
                table: "BankAccounts");
        }
    }
}
