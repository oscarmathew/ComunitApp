using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Contacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveAudits_Target",
                table: "ArchiveAudits");

            migrationBuilder.CreateTable(
                name: "Contacts",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Trade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contacts", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_Contacts_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_Contacts_Trade", "length(btrim(\"Trade\")) BETWEEN 1 AND 100");
                    table.ForeignKey(
                        name: "FK_Contacts_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveAudits_Target",
                table: "ArchiveAudits",
                sql: "\"TargetKind\" IN ('Property','Person','Contact')");

            migrationBuilder.CreateIndex(
                name: "IX_Contacts_CommunityId_Trade_Name_Id",
                table: "Contacts",
                columns: new[] { "CommunityId", "Trade", "Name", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Contacts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveAudits_Target",
                table: "ArchiveAudits");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveAudits_Target",
                table: "ArchiveAudits",
                sql: "\"TargetKind\" IN ('Property','Person')");
        }
    }
}
