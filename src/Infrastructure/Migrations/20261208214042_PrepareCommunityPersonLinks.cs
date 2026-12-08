using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrepareCommunityPersonLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PersonId",
                table: "CommunityMemberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PersonId",
                table: "CommunityInvitations",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "PersonId" IS NOT NULL) OR EXISTS(SELECT 1 FROM "CommunityInvitations" WHERE "PersonId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Prepared person links prevent rollback';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "PersonId",
                table: "CommunityMemberships");

            migrationBuilder.DropColumn(
                name: "PersonId",
                table: "CommunityInvitations");
        }
    }
}
