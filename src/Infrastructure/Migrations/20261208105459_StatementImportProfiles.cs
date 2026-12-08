using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StatementImportProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StatementImportProfiles",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Layout = table.Column<string>(type: "jsonb", nullable: false),
                    FormatVersion = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementImportProfiles", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_StatementImportProfiles_Format", "\"FormatVersion\" = 1 AND \"Currency\" = 'EUR'");
                    table.CheckConstraint("CK_StatementImportProfiles_Layout", "jsonb_typeof(\"Layout\") = 'object' AND octet_length(\"Layout\"::text) <= 4096");
                    table.CheckConstraint("CK_StatementImportProfiles_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                    table.ForeignKey(
                        name: "FK_StatementImportProfiles_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StatementImportProfiles_BankAccounts_CommunityId_AccountId",
                        columns: x => new { x.CommunityId, x.AccountId },
                        principalTable: "BankAccounts",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StatementImportProfiles_CommunityId_AccountId_Name_Id",
                table: "StatementImportProfiles",
                columns: new[] { "CommunityId", "AccountId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementImportProfiles_CommunityId_AccountId_NormalizedName",
                table: "StatementImportProfiles",
                columns: new[] { "CommunityId", "AccountId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StatementImportProfiles_CreatedByUserId",
                table: "StatementImportProfiles",
                column: "CreatedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM "StatementImportProfiles") THEN
                        RAISE EXCEPTION 'Saved statement profiles prevent rollback';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "StatementImportProfiles");
        }
    }
}
