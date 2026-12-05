using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OwnershipHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Extension installation is shared across schemas in the same database.
            migrationBuilder.Sql("SELECT pg_advisory_xact_lock(485832410572); CREATE EXTENSION IF NOT EXISTS btree_gist SCHEMA public;");
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "Ownerships",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ownerships", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_Ownerships_Audit", "(\"ValidTo\" IS NULL AND \"EndedByUserId\" IS NULL AND \"EndedAt\" IS NULL) OR (\"ValidTo\" IS NOT NULL AND \"EndedByUserId\" IS NOT NULL AND \"EndedAt\" IS NOT NULL AND \"EndedAt\" >= \"CreatedAt\")");
                    table.CheckConstraint("CK_Ownerships_Period", "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
                    table.ForeignKey(
                        name: "FK_Ownerships_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ownerships_AspNetUsers_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ownerships_People_CommunityId_PersonId",
                        columns: x => new { x.CommunityId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ownerships_Properties_CommunityId_PropertyId",
                        columns: x => new { x.CommunityId, x.PropertyId },
                        principalTable: "Properties",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ownerships_CommunityId_PersonId",
                table: "Ownerships",
                columns: new[] { "CommunityId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_Ownerships_CommunityId_PropertyId_ValidFrom_Id",
                table: "Ownerships",
                columns: new[] { "CommunityId", "PropertyId", "ValidFrom", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Ownerships_CreatedByUserId",
                table: "Ownerships",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Ownerships_EndedByUserId",
                table: "Ownerships",
                column: "EndedByUserId");
            migrationBuilder.Sql("""
                ALTER TABLE "Ownerships" ADD CONSTRAINT "EX_Ownerships_Period"
                EXCLUDE USING gist (
                    "CommunityId" public.gist_uuid_ops WITH =,
                    "PropertyId" public.gist_uuid_ops WITH =,
                    "PersonId" public.gist_uuid_ops WITH =,
                    daterange("ValidFrom", "ValidTo", '[]') WITH &&);
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ownerships");

            // Keep the shared extension: other schemas may still use it.
        }
    }
}
