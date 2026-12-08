using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RequireCommunityPersonAndAccessAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM "CommunityMemberships" m LEFT JOIN "People" p ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId" WHERE p."Id" IS NULL) THEN
                        RAISE EXCEPTION 'Assign an explicit existing PersonId to every membership after PrepareCommunityPersonLinks before continuing';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropIndex(
                name: "IX_CommunityInvitations_CommunityId",
                table: "CommunityInvitations");

            migrationBuilder.AlterColumn<Guid>(
                name: "PersonId",
                table: "CommunityMemberships",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsEnabled",
                table: "CommunityMemberships",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "CommunityMemberships",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RevokedAt",
                table: "CommunityInvitations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "CommunityInvitations",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.CreateTable(
                name: "CommunityAccessAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: true),
                    IsAdministrator = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommunityAccessAudits", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_CommunityAccessAudits_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_CommunityAccessAudits_Source", "\"Source\" IN ('Administrator','Invitation','LocalOperator','Migration') AND (\"Source\" NOT IN ('Administrator','Invitation') OR \"ActorUserId\" IS NOT NULL)");
                    table.CheckConstraint("CK_CommunityAccessAudits_Target", "\"TargetKind\" IN ('Membership','Invitation')");
                    table.CheckConstraint("CK_CommunityAccessAudits_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_CommunityAccessAudits_AspNetUsers_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommunityAccessAudits_People_CommunityId_PersonId",
                        columns: x => new { x.CommunityId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityMemberships_CommunityId_PersonId",
                table: "CommunityMemberships",
                columns: new[] { "CommunityId", "PersonId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CommunityMemberships_Version",
                table: "CommunityMemberships",
                sql: "\"Version\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityInvitations_CommunityId_PersonId_ExpiresAt",
                table: "CommunityInvitations",
                columns: new[] { "CommunityId", "PersonId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityAccessAudits_ActorUserId",
                table: "CommunityAccessAudits",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityAccessAudits_CommunityId_PersonId_At_Id",
                table: "CommunityAccessAudits",
                columns: new[] { "CommunityId", "PersonId", "At", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CommunityAccessAudits_CommunityId_TargetKind_TargetId_Versi~",
                table: "CommunityAccessAudits",
                columns: new[] { "CommunityId", "TargetKind", "TargetId", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CommunityInvitations_People_CommunityId_PersonId",
                table: "CommunityInvitations",
                columns: new[] { "CommunityId", "PersonId" },
                principalTable: "People",
                principalColumns: new[] { "CommunityId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CommunityMemberships_People_CommunityId_PersonId",
                table: "CommunityMemberships",
                columns: new[] { "CommunityId", "PersonId" },
                principalTable: "People",
                principalColumns: new[] { "CommunityId", "Id" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                UPDATE "CommunityInvitations" SET "RevokedAt"=CURRENT_TIMESTAMP, "Version"="Version"+1
                WHERE "PersonId" IS NULL AND "AcceptedAt" IS NULL AND "RevokedAt" IS NULL;
                INSERT INTO "CommunityAccessAudits" ("Id","CommunityId","PersonId","TargetId","TargetKind","Version","Action","ActorUserId","Source","At","Reason","Enabled","IsAdministrator")
                SELECT gen_random_uuid(),"CommunityId","PersonId","UserId",'Membership',"Version",'LegacyLinked',NULL,'Migration',CURRENT_TIMESTAMP,'Vinculació explícita durant la migració',"IsEnabled","IsAdministrator"
                FROM "CommunityMemberships";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM "CommunityMemberships") OR EXISTS(SELECT 1 FROM "CommunityAccessAudits") OR EXISTS(SELECT 1 FROM "CommunityInvitations" WHERE "PersonId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Community access history must be preserved; rollback is blocked';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_CommunityInvitations_People_CommunityId_PersonId",
                table: "CommunityInvitations");

            migrationBuilder.DropForeignKey(
                name: "FK_CommunityMemberships_People_CommunityId_PersonId",
                table: "CommunityMemberships");

            migrationBuilder.DropTable(
                name: "CommunityAccessAudits");

            migrationBuilder.DropIndex(
                name: "IX_CommunityMemberships_CommunityId_PersonId",
                table: "CommunityMemberships");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CommunityMemberships_Version",
                table: "CommunityMemberships");

            migrationBuilder.DropIndex(
                name: "IX_CommunityInvitations_CommunityId_PersonId_ExpiresAt",
                table: "CommunityInvitations");

            migrationBuilder.DropColumn(
                name: "IsEnabled",
                table: "CommunityMemberships");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "CommunityMemberships");

            migrationBuilder.DropColumn(
                name: "RevokedAt",
                table: "CommunityInvitations");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "CommunityInvitations");

            migrationBuilder.AlterColumn<Guid>(
                name: "PersonId",
                table: "CommunityMemberships",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "IX_CommunityInvitations_CommunityId",
                table: "CommunityInvitations",
                column: "CommunityId");
        }
    }
}
