using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreserveArchiveHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION comunitapp_preserve_archive_audit() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Archive audit is immutable' USING ERRCODE='23514'; END $$;
                CREATE TRIGGER preserve_archive_audits BEFORE UPDATE OR DELETE ON "ArchiveAudits"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_archive_audit();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS(SELECT 1 FROM "ArchiveAudits") OR EXISTS(SELECT 1 FROM "People" WHERE "IsArchived")
                    OR EXISTS(SELECT 1 FROM "Properties" WHERE "IsArchived") THEN
                    RAISE EXCEPTION 'Archive history must be preserved; rollback is blocked'; END IF; END $$;
                DROP TRIGGER preserve_archive_audits ON "ArchiveAudits";
                DROP FUNCTION comunitapp_preserve_archive_audit();
                """);
        }
    }
}
