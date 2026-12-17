using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SepaCreditorProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SepaCreditorProfiles",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreditorName = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    CreditorIdentifier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PresenterName = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: true),
                    PresenterIdentifier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ProtectedIban = table.Column<byte[]>(type: "bytea", nullable: false),
                    IbanEnding = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SepaCreditorProfiles", x => new { x.CommunityId, x.Version });
                    table.CheckConstraint("CK_SepaCreditorProfiles_Account", "length(\"IbanEnding\") = 4 AND octet_length(\"ProtectedIban\") = 53");
                    table.CheckConstraint("CK_SepaCreditorProfiles_Parties", "length(btrim(\"CreditorName\")) > 0 AND length(\"CreditorIdentifier\") = 16 AND ((\"PresenterName\" IS NULL AND \"PresenterIdentifier\" IS NULL) OR (length(btrim(\"PresenterName\")) > 0 AND length(\"PresenterIdentifier\") = 16))");
                    table.CheckConstraint("CK_SepaCreditorProfiles_Version", "\"Version\" >= 1");
                    table.ForeignKey(
                        name: "FK_SepaCreditorProfiles_AspNetUsers_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SepaCreditorProfiles_BankAccounts_CommunityId_BankAccountId",
                        columns: x => new { x.CommunityId, x.BankAccountId },
                        principalTable: "BankAccounts",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SepaCreditorProfiles_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SepaCreditorProfiles_CommunityId_BankAccountId",
                table: "SepaCreditorProfiles",
                columns: new[] { "CommunityId", "BankAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_SepaCreditorProfiles_CreatedBy",
                table: "SepaCreditorProfiles",
                column: "CreatedBy");

            migrationBuilder.Sql("""
                CREATE TRIGGER preserve_audit_evidence BEFORE UPDATE OR DELETE ON "SepaCreditorProfiles"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "SepaCreditorProfiles") THEN
                        RAISE EXCEPTION 'SEPA creditor profile history must be preserved';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "SepaCreditorProfiles");
        }
    }
}
