using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExpenseLedgerAndStatementReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BankAccounts",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankAccounts", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_BankAccounts_Currency", "\"Currency\" = 'EUR'");
                    table.ForeignKey(
                        name: "FK_BankAccounts_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccounts_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(28,2)", precision: 28, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_Expenses_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_Expenses_Currency", "\"Currency\" = 'EUR'");
                    table.CheckConstraint("CK_Expenses_Origin", "\"Origin\" IN ('Manual','Statement')");
                    table.ForeignKey(
                        name: "FK_Expenses_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expenses_ExpenseCategories_CommunityId_CategoryId",
                        columns: x => new { x.CommunityId, x.CategoryId },
                        principalTable: "ExpenseCategories",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StatementBatches",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MappingHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementBatches", x => new { x.CommunityId, x.Id });
                    table.ForeignKey(
                        name: "FK_StatementBatches_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StatementBatches_BankAccounts_CommunityId_AccountId",
                        columns: x => new { x.CommunityId, x.AccountId },
                        principalTable: "BankAccounts",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StatementRows",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RowNumber = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: true),
                    ValueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SignedAmount = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Reference = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ErrorCodes = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpenseId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementRows", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_StatementRows_Review", "(\"Status\" = 'Pending' AND \"ExpenseId\" IS NULL AND \"ReviewedByUserId\" IS NULL AND \"ReviewedAt\" IS NULL AND \"Version\"=1) OR (\"Status\" = 'Ignored' AND \"ExpenseId\" IS NULL AND \"ReviewedByUserId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND \"Version\"=2) OR (\"Status\" IN ('Created','Linked') AND \"ExpenseId\" IS NOT NULL AND \"ReviewedByUserId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND \"Version\"=2)");
                    table.ForeignKey(
                        name: "FK_StatementRows_AspNetUsers_ReviewedByUserId",
                        column: x => x.ReviewedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StatementRows_Expenses_CommunityId_ExpenseId",
                        columns: x => new { x.CommunityId, x.ExpenseId },
                        principalTable: "Expenses",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StatementRows_StatementBatches_CommunityId_BatchId",
                        columns: x => new { x.CommunityId, x.BatchId },
                        principalTable: "StatementBatches",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_CommunityId_NormalizedName",
                table: "BankAccounts",
                columns: new[] { "CommunityId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_CreatedByUserId",
                table: "BankAccounts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CommunityId_Amount_Date_Id",
                table: "Expenses",
                columns: new[] { "CommunityId", "Amount", "Date", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CommunityId_CategoryId",
                table: "Expenses",
                columns: new[] { "CommunityId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CommunityId_Date_Id",
                table: "Expenses",
                columns: new[] { "CommunityId", "Date", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CreatedByUserId",
                table: "Expenses",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StatementBatches_CommunityId_AccountId_FileHash_MappingHash",
                table: "StatementBatches",
                columns: new[] { "CommunityId", "AccountId", "FileHash", "MappingHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StatementBatches_CommunityId_CreatedAt_Id",
                table: "StatementBatches",
                columns: new[] { "CommunityId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementBatches_CreatedByUserId",
                table: "StatementBatches",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StatementRows_CommunityId_BatchId_RowNumber",
                table: "StatementRows",
                columns: new[] { "CommunityId", "BatchId", "RowNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StatementRows_CommunityId_ExpenseId",
                table: "StatementRows",
                columns: new[] { "CommunityId", "ExpenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementRows_ReviewedByUserId",
                table: "StatementRows",
                column: "ReviewedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM "Expenses") OR EXISTS(SELECT 1 FROM "BankAccounts") OR EXISTS(SELECT 1 FROM "StatementBatches") THEN
                        RAISE EXCEPTION 'Financial history prevents rollback';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "StatementRows");

            migrationBuilder.DropTable(
                name: "Expenses");

            migrationBuilder.DropTable(
                name: "StatementBatches");

            migrationBuilder.DropTable(
                name: "BankAccounts");
        }
    }
}
