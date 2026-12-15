using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CommunitySetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommunitySetups",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CurrentStep = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Skipped = table.Column<string[]>(type: "text[]", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsLegacy = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunitySetups", x => x.CommunityId);
                    table.CheckConstraint("CK_CommunitySetups_Skipped", "\"Skipped\" <@ ARRAY['people','board','accounts','categories','rules','budget','dues','invitations']::text[]");
                    table.CheckConstraint("CK_CommunitySetups_Status", "(\"Status\" = 'Configuring' AND \"ActivatedAt\" IS NULL AND \"ActivatedByUserId\" IS NULL AND NOT \"IsLegacy\") OR (\"Status\" = 'Active' AND \"ActivatedAt\" IS NOT NULL AND (\"IsLegacy\" OR \"ActivatedByUserId\" IS NOT NULL))");
                    table.CheckConstraint("CK_CommunitySetups_Step", "\"CurrentStep\" IN ('general','properties','people','coefficients','board','accounts','categories','rules','budget','dues','invitations','summary')");
                    table.CheckConstraint("CK_CommunitySetups_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_CommunitySetups_AspNetUsers_ActivatedByUserId",
                        column: x => x.ActivatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommunitySetups_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommunitySetups_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommunitySetups_ActivatedByUserId",
                table: "CommunitySetups",
                column: "ActivatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CommunitySetups_UpdatedByUserId",
                table: "CommunitySetups",
                column: "UpdatedByUserId");

            // Data seed and trigger cannot be expressed with the EF migration builder.
            migrationBuilder.Sql("""
                INSERT INTO "CommunitySetups" ("CommunityId", "Status", "CurrentStep", "Skipped", "Version", "ActivatedAt", "IsLegacy")
                SELECT "Id", 'Active', 'summary', ARRAY[]::text[], 1, now(), true FROM "Communities";

                CREATE FUNCTION comunitapp_protect_community_setup() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD."Status" = 'Active' THEN
                        RAISE EXCEPTION 'community setup % is already active', OLD."CommunityId" USING ERRCODE = 'check_violation';
                    END IF;
                    IF NEW."CommunityId" <> OLD."CommunityId" OR NEW."IsLegacy" <> OLD."IsLegacy" THEN
                        RAISE EXCEPTION 'community setup identity is immutable' USING ERRCODE = 'check_violation';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER community_setup_protect BEFORE UPDATE ON "CommunitySetups"
                FOR EACH ROW EXECUTE FUNCTION comunitapp_protect_community_setup();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommunitySetups");

            migrationBuilder.Sql("DROP FUNCTION comunitapp_protect_community_setup();");
        }
    }
}
