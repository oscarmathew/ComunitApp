using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CommunityBoardHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BoardRevisions",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoardRevisions", x => new { x.CommunityId, x.Id });
                    table.CheckConstraint("CK_BoardRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_BoardRevisions_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_BoardRevisions_AspNetUsers_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BoardRevisions_Communities_CommunityId",
                        column: x => x.CommunityId,
                        principalTable: "Communities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BoardSeats",
                columns: table => new
                {
                    CommunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsPresident = table.Column<bool>(type: "boolean", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoardSeats", x => new { x.CommunityId, x.RevisionId, x.RoleId });
                    table.CheckConstraint("CK_BoardSeats_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_BoardSeats_President", "\"IsPresident\" = (\"RoleId\" = 'b0a00000-0000-4000-8000-000000000001'::uuid)");
                    table.ForeignKey(
                        name: "FK_BoardSeats_BoardRevisions_CommunityId_RevisionId",
                        columns: x => new { x.CommunityId, x.RevisionId },
                        principalTable: "BoardRevisions",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BoardSeats_People_CommunityId_PersonId",
                        columns: x => new { x.CommunityId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CommunityId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BoardRevisions_ActorUserId",
                table: "BoardRevisions",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_BoardRevisions_CommunityId_Version",
                table: "BoardRevisions",
                columns: new[] { "CommunityId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BoardSeats_CommunityId_PersonId",
                table: "BoardSeats",
                columns: new[] { "CommunityId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_BoardSeats_CommunityId_RevisionId_IsPresident",
                table: "BoardSeats",
                columns: new[] { "CommunityId", "RevisionId", "IsPresident" },
                unique: true,
                filter: "\"IsPresident\"");

            migrationBuilder.CreateIndex(
                name: "IX_BoardSeats_CommunityId_RevisionId_NormalizedName",
                table: "BoardSeats",
                columns: new[] { "CommunityId", "RevisionId", "NormalizedName" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION comunitapp_check_board_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE community uuid; revision uuid; confirmed boolean; presidents integer; assigned integer; seats integer;
                BEGIN
                    community := NEW."CommunityId";
                    IF TG_TABLE_NAME = 'BoardRevisions' THEN revision := NEW."Id"; ELSE revision := NEW."RevisionId"; END IF;
                    SELECT "Confirmed" INTO confirmed FROM "BoardRevisions" WHERE "CommunityId"=community AND "Id"=revision;
                    SELECT count(*), count(*) FILTER (WHERE "IsPresident"), count(*) FILTER (WHERE "IsPresident" AND "PersonId" IS NOT NULL)
                    INTO seats, presidents, assigned FROM "BoardSeats" WHERE "CommunityId"=community AND "RevisionId"=revision;
                    IF seats NOT BETWEEN 1 AND 100 OR presidents <> 1 OR (confirmed AND assigned <> 1) THEN
                        RAISE EXCEPTION 'Board snapshots require exactly one president role and confirmed boards require its holder' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE CONSTRAINT TRIGGER check_board_revision_snapshot AFTER INSERT ON "BoardRevisions"
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION comunitapp_check_board_snapshot();
                CREATE CONSTRAINT TRIGGER check_board_seat_snapshot AFTER INSERT ON "BoardSeats"
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION comunitapp_check_board_snapshot();
                CREATE FUNCTION comunitapp_preserve_board_history() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Board history is immutable' USING ERRCODE='23514'; END $$;
                CREATE TRIGGER preserve_board_revisions BEFORE UPDATE OR DELETE ON "BoardRevisions" FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_board_history();
                CREATE TRIGGER preserve_board_seats BEFORE UPDATE OR DELETE ON "BoardSeats" FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_board_history();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS(SELECT 1 FROM "BoardRevisions") OR EXISTS(SELECT 1 FROM "BoardSeats") THEN
                    RAISE EXCEPTION 'Board history must be preserved; rollback is blocked'; END IF; END $$;
                DROP TRIGGER check_board_revision_snapshot ON "BoardRevisions";
                DROP TRIGGER check_board_seat_snapshot ON "BoardSeats";
                DROP TRIGGER preserve_board_revisions ON "BoardRevisions";
                DROP TRIGGER preserve_board_seats ON "BoardSeats";
                DROP FUNCTION comunitapp_check_board_snapshot();
                DROP FUNCTION comunitapp_preserve_board_history();
                """);
            migrationBuilder.DropTable(
                name: "BoardSeats");

            migrationBuilder.DropTable(
                name: "BoardRevisions");
        }
    }
}
