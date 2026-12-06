using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OwnershipCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE \"Ownerships\" DROP CONSTRAINT \"EX_Ownerships_Period\"");

            migrationBuilder.AddColumn<bool>(
                name: "IsSuperseded",
                table: "Ownerships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Ownerships_CommunityId_PropertyId_Id",
                table: "Ownerships",
                columns: new[] { "CommunityId", "PropertyId", "Id" });

            migrationBuilder.CreateTable(
                name: "OwnershipCorrections",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalPersonName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReplacementPersonName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReplacementValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalOwnershipId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReplacementOwnershipId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalVersion = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CorrectedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CorrectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OwnershipCorrections", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_OwnershipCorrections_Original", "\"OriginalOwnershipId\" <> \"ReplacementOwnershipId\" AND \"OriginalVersion\" > 0");
                    table.CheckConstraint("CK_OwnershipCorrections_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.ForeignKey(
                        name: "FK_OwnershipCorrections_AspNetUsers_CorrectedByUserId",
                        column: x => x.CorrectedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OwnershipCorrections_Ownerships_CommunityId_PropertyId_Orig~",
                        columns: x => new { x.CommunityId, x.PropertyId, x.OriginalOwnershipId },
                        principalTable: "Ownerships",
                        principalColumns: new[] { "CommunityId", "PropertyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OwnershipCorrections_Ownerships_CommunityId_PropertyId_Repl~",
                        columns: x => new { x.CommunityId, x.PropertyId, x.ReplacementOwnershipId },
                        principalTable: "Ownerships",
                        principalColumns: new[] { "CommunityId", "PropertyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CommunityId_OriginalOwnershipId",
                table: "OwnershipCorrections",
                columns: new[] { "CommunityId", "OriginalOwnershipId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CommunityId_PropertyId_CorrectedAt_Id",
                table: "OwnershipCorrections",
                columns: new[] { "CommunityId", "PropertyId", "CorrectedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CommunityId_PropertyId_OriginalOwnersh~",
                table: "OwnershipCorrections",
                columns: new[] { "CommunityId", "PropertyId", "OriginalOwnershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CommunityId_PropertyId_ReplacementOwne~",
                table: "OwnershipCorrections",
                columns: new[] { "CommunityId", "PropertyId", "ReplacementOwnershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CommunityId_ReplacementOwnershipId",
                table: "OwnershipCorrections",
                columns: new[] { "CommunityId", "ReplacementOwnershipId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OwnershipCorrections_CorrectedByUserId",
                table: "OwnershipCorrections",
                column: "CorrectedByUserId");
            migrationBuilder.Sql("""
                ALTER TABLE "Ownerships" ADD CONSTRAINT "EX_Ownerships_Period"
                EXCLUDE USING gist (
                    "CommunityId" public.gist_uuid_ops WITH =,
                    "PropertyId" public.gist_uuid_ops WITH =,
                    "PersonId" public.gist_uuid_ops WITH =,
                    daterange("ValidFrom", "ValidTo", '[]') WITH &&)
                WHERE (NOT "IsSuperseded");
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "OwnershipCorrections") OR EXISTS (SELECT 1 FROM "Ownerships" WHERE "IsSuperseded") THEN
                        RAISE EXCEPTION 'Ownership correction history must be preserved; rollback is not supported after corrections.';
                    END IF;
                END $$;
                ALTER TABLE "Ownerships" DROP CONSTRAINT "EX_Ownerships_Period";
                """);

            migrationBuilder.DropTable(
                name: "OwnershipCorrections");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Ownerships_CommunityId_PropertyId_Id",
                table: "Ownerships");

            migrationBuilder.DropColumn(
                name: "IsSuperseded",
                table: "Ownerships");
            migrationBuilder.Sql("""
                ALTER TABLE "Ownerships" ADD CONSTRAINT "EX_Ownerships_Period"
                EXCLUDE USING gist (
                    "CommunityId" public.gist_uuid_ops WITH =,
                    "PropertyId" public.gist_uuid_ops WITH =,
                    "PersonId" public.gist_uuid_ops WITH =,
                    daterange("ValidFrom", "ValidTo", '[]') WITH &&);
                """);

        }
    }
}
