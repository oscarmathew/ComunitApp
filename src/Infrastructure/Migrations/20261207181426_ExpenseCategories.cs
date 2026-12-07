using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExpenseCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExpenseCategories",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseCategories", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_ExpenseCategories_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_ExpenseCategories_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_ExpenseCategories_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseCategoryRevisions",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseCategoryRevisions", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_ExpenseCategoryRevisions_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_ExpenseCategoryRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_ExpenseCategoryRevisions_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_ExpenseCategoryRevisions_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseCategoryRevisions_ExpenseCategories_CommunityId_Cate~",
                        columns: x => new { x.CommunityId, x.CategoryId },
                        principalTable: "ExpenseCategories",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_CommunityId_Name_Id",
                table: "ExpenseCategories",
                columns: new[] { "CommunityId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_CommunityId_NormalizedName",
                table: "ExpenseCategories",
                columns: new[] { "CommunityId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategoryRevisions_ChangedByUserId",
                table: "ExpenseCategoryRevisions",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategoryRevisions_CommunityId_CategoryId_Version",
                table: "ExpenseCategoryRevisions",
                columns: new[] { "CommunityId", "CategoryId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ExpenseCategoryRevisions") THEN
                        RAISE EXCEPTION 'Expense category history must be preserved; rollback is not supported after categories are recorded.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "ExpenseCategoryRevisions");

            migrationBuilder.DropTable(
                name: "ExpenseCategories");
        }
    }
}
