using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SepaMandates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SepaMandates",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreditorIdentifier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reference = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    SignedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ProtectedIban = table.Column<byte[]>(type: "bytea", nullable: false),
                    IbanEnding = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    EvidenceReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SepaMandates", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_SepaMandates_Account", "length(\"IbanEnding\") = 4 AND octet_length(\"ProtectedIban\") = 53");
                    table.CheckConstraint("CK_SepaMandates_Revocation", "(\"RevokedBy\" IS NULL AND \"RevokedAt\" IS NULL AND \"RevocationReason\" IS NULL) OR\n(\"RevokedBy\" IS NOT NULL AND \"RevokedAt\" IS NOT NULL AND \"RevocationReason\" IS NOT NULL AND length(btrim(\"RevocationReason\")) > 0)");
                    table.ForeignKey(
                        name: "FK_SepaMandates_AspNetUsers_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SepaMandates_AspNetUsers_RevokedBy",
                        column: x => x.RevokedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SepaMandates_People_CommunityId_PersonId",
                        columns: x => new { x.CommunityId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SepaMandates_CommunityId_CreditorIdentifier_Reference",
                table: "SepaMandates",
                columns: new[] { "CommunityId", "CreditorIdentifier", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SepaMandates_CommunityId_PersonId_CreatedAt_Id",
                table: "SepaMandates",
                columns: new[] { "CommunityId", "PersonId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SepaMandates_CreatedBy",
                table: "SepaMandates",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_SepaMandates_RevokedBy",
                table: "SepaMandates",
                column: "RevokedBy");

            migrationBuilder.Sql("""
                CREATE FUNCTION comunitapp_preserve_sepa_mandate() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' OR OLD."RevokedAt" IS NOT NULL OR NEW."RevokedAt" IS NULL
                        OR NEW."RevokedAt" < OLD."CreatedAt"
                        OR (to_jsonb(NEW) - '{RevokedBy,RevokedAt,RevocationReason}'::text[]) IS DISTINCT FROM
                           (to_jsonb(OLD) - '{RevokedBy,RevokedAt,RevocationReason}'::text[]) THEN
                        RAISE EXCEPTION 'SEPA mandate history must be preserved' USING ERRCODE = 'check_violation';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER sepa_mandate_history_guard
                    BEFORE UPDATE OR DELETE ON "SepaMandates"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_sepa_mandate();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "SepaMandates") THEN
                        RAISE EXCEPTION 'SEPA mandate history must be preserved';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(name: "SepaMandates");
            migrationBuilder.Sql("DROP FUNCTION comunitapp_preserve_sepa_mandate();");
        }
    }
}
