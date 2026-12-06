using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PropertyCoefficients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PropertyCoefficientRevisions",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertyCoefficientRevisions", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_PropertyCoefficientRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_PropertyCoefficientRevisions_Value", "\"Value\" >= 0");
                    table.CheckConstraint("CK_PropertyCoefficientRevisions_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_PropertyCoefficientRevisions_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyCoefficientRevisions_CoefficientPolicyRevisions_Com~",
                        columns: x => new { x.CommunityId, x.PolicyRevisionId },
                        principalTable: "CoefficientPolicyRevisions",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyCoefficientRevisions_Properties_CommunityId_Propert~",
                        columns: x => new { x.CommunityId, x.PropertyId },
                        principalTable: "Properties",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyCoefficientRevisions_ChangedByUserId",
                table: "PropertyCoefficientRevisions",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyCoefficientRevisions_CommunityId_PolicyRevisionId",
                table: "PropertyCoefficientRevisions",
                columns: new[] { "CommunityId", "PolicyRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyCoefficientRevisions_CommunityId_PropertyId_Version",
                table: "PropertyCoefficientRevisions",
                columns: new[] { "CommunityId", "PropertyId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "PropertyCoefficientRevisions") THEN
                        RAISE EXCEPTION 'Property coefficient history must be preserved; rollback is not supported after values are recorded.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "PropertyCoefficientRevisions");
        }
    }
}
