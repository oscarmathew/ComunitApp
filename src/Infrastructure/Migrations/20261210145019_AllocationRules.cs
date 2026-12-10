using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AllocationRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AllocationRules",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllocationRules", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_AllocationRules_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_AllocationRules_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_AllocationRules_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AllocationRuleRevisions",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpenseCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllocationRuleRevisions", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_AllocationRuleRevisions_Method", "\"Method\" IN ('Coefficient', 'Equal')");
                    table.CheckConstraint("CK_AllocationRuleRevisions_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_AllocationRuleRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_AllocationRuleRevisions_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_AllocationRuleRevisions_AllocationRules_CommunityId_RuleId",
                        columns: x => new { x.CommunityId, x.RuleId },
                        principalTable: "AllocationRules",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AllocationRuleRevisions_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AllocationRuleRevisions_ExpenseCategories_CommunityId_Expen~",
                        columns: x => new { x.CommunityId, x.ExpenseCategoryId },
                        principalTable: "ExpenseCategories",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AllocationRuleParticipants",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllocationRuleParticipants", x => new { x.CommunityId, x.RevisionId, x.PropertyId });
                    table.ForeignKey(
                        name: "FK_AllocationRuleParticipants_AllocationRuleRevisions_Communit~",
                        columns: x => new { x.CommunityId, x.RevisionId },
                        principalTable: "AllocationRuleRevisions",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AllocationRuleParticipants_Properties_CommunityId_PropertyId",
                        columns: x => new { x.CommunityId, x.PropertyId },
                        principalTable: "Properties",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRuleParticipants_CommunityId_PropertyId",
                table: "AllocationRuleParticipants",
                columns: new[] { "CommunityId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRuleRevisions_ChangedByUserId",
                table: "AllocationRuleRevisions",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRuleRevisions_CommunityId_ExpenseCategoryId",
                table: "AllocationRuleRevisions",
                columns: new[] { "CommunityId", "ExpenseCategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRuleRevisions_CommunityId_RuleId_Version",
                table: "AllocationRuleRevisions",
                columns: new[] { "CommunityId", "RuleId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRules_CommunityId_Name_Id",
                table: "AllocationRules",
                columns: new[] { "CommunityId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AllocationRules_CommunityId_NormalizedName",
                table: "AllocationRules",
                columns: new[] { "CommunityId", "NormalizedName" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "AllocationRules") THEN
                        RAISE EXCEPTION 'Allocation rule history must be preserved; rollback is not supported after configuration.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "AllocationRuleParticipants");

            migrationBuilder.DropTable(
                name: "AllocationRuleRevisions");

            migrationBuilder.DropTable(
                name: "AllocationRules");
        }
    }
}
