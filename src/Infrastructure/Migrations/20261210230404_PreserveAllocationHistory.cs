using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ComunitApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreserveAllocationHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION comunitapp_preserve_allocation_history() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Allocation rule history is immutable' USING ERRCODE='23514'; END $$;
                CREATE TRIGGER preserve_allocation_revisions BEFORE UPDATE OR DELETE ON "AllocationRuleRevisions"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_allocation_history();
                CREATE TRIGGER preserve_allocation_participants BEFORE UPDATE OR DELETE ON "AllocationRuleParticipants"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_allocation_history();
                CREATE FUNCTION comunitapp_check_allocation_participant_insert() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    -- Participants belong to the transaction that creates their immutable revision.
                    IF NOT EXISTS (SELECT 1 FROM "AllocationRuleRevisions" WHERE "CommunityId"=NEW."CommunityId"
                        AND "Id"=NEW."RevisionId" AND pg_xact_status(xmin::text::xid8) = 'in progress') THEN
                        RAISE EXCEPTION 'Allocation rule history is immutable' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER check_allocation_participant_insert BEFORE INSERT ON "AllocationRuleParticipants"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_check_allocation_participant_insert();
                CREATE FUNCTION comunitapp_check_allocation_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE participants integer;
                BEGIN
                    SELECT count(*) INTO participants FROM "AllocationRuleParticipants"
                        WHERE "CommunityId"=NEW."CommunityId" AND "RevisionId"=NEW."Id";
                    IF participants NOT BETWEEN 1 AND 2000 THEN
                        RAISE EXCEPTION 'Allocation snapshots require 1 to 2000 participants' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE CONSTRAINT TRIGGER check_allocation_snapshot AFTER INSERT ON "AllocationRuleRevisions"
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION comunitapp_check_allocation_snapshot();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS(SELECT 1 FROM "AllocationRuleRevisions") THEN
                    RAISE EXCEPTION 'Allocation rule history must be preserved; rollback is blocked'; END IF; END $$;
                DROP TRIGGER check_allocation_snapshot ON "AllocationRuleRevisions";
                DROP TRIGGER check_allocation_participant_insert ON "AllocationRuleParticipants";
                DROP TRIGGER preserve_allocation_revisions ON "AllocationRuleRevisions";
                DROP TRIGGER preserve_allocation_participants ON "AllocationRuleParticipants";
                DROP FUNCTION comunitapp_check_allocation_snapshot();
                DROP FUNCTION comunitapp_check_allocation_participant_insert();
                DROP FUNCTION comunitapp_preserve_allocation_history();
                """);
        }
    }
}
