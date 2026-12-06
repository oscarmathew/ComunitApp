using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CoefficientPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CoefficientPolicyRevisions",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Model = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoefficientPolicyRevisions", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_CoefficientPolicyRevisions_Model", "\"Model\" IN ('Percentage', 'RelativeWeight')");
                    table.CheckConstraint("CK_CoefficientPolicyRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_CoefficientPolicyRevisions_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_CoefficientPolicyRevisions_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CoefficientPolicyRevisions_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoefficientPolicyRevisions_ChangedByUserId",
                table: "CoefficientPolicyRevisions",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CoefficientPolicyRevisions_CommunityId_Version",
                table: "CoefficientPolicyRevisions",
                columns: new[] { "CommunityId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "CoefficientPolicyRevisions") THEN
                        RAISE EXCEPTION 'Coefficient policy history must be preserved; rollback is not supported after configuration.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "CoefficientPolicyRevisions");
        }
    }
}
