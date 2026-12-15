using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261216090000_PreserveAuditEvidence")]
public sealed class PreserveAuditEvidence : Migration
{
    private static readonly string[] HistoryTables =
    [
        "CommunityAccessAudits", "OwnershipCorrections", "CoefficientPolicyRevisions",
        "PropertyCoefficientRevisions", "ExpenseCategoryRevisions", "StatementImportProfiles"
    ];

    protected override void Up(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE FUNCTION comunitapp_preserve_audit_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Audit evidence is immutable' USING ERRCODE='23514';
            END $$;
            """);
        foreach (var table in HistoryTables)
            migration.Sql($"""
                CREATE TRIGGER preserve_audit_evidence BEFORE UPDATE OR DELETE ON "{table}"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
                """);

        migration.Sql("""
            CREATE FUNCTION comunitapp_guard_statement_row() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF OLD."Status" = 'Pending' THEN
                    IF TG_OP = 'DELETE' THEN
                        IF EXISTS (SELECT 1 FROM statement_batch_deletions
                            WHERE community=OLD."CommunityId" AND batch=OLD."BatchId") THEN
                            RETURN OLD;
                        END IF;
                    ELSIF NEW."Status" IN ('Ignored','Created','Linked') AND
                        (OLD."CommunityId", OLD."BatchId", OLD."Id", OLD."RowNumber", OLD."Date", OLD."ValueDate",
                         OLD."SignedAmount", OLD."Description", OLD."Emitter", OLD."Reference", OLD."ErrorCodes")
                        IS NOT DISTINCT FROM
                        (NEW."CommunityId", NEW."BatchId", NEW."Id", NEW."RowNumber", NEW."Date", NEW."ValueDate",
                         NEW."SignedAmount", NEW."Description", NEW."Emitter", NEW."Reference", NEW."ErrorCodes") THEN
                        RETURN NEW;
                    END IF;
                END IF;
                RAISE EXCEPTION 'Statement evidence is immutable' USING ERRCODE='23514';
            END $$;
            CREATE TRIGGER preserve_statement_row BEFORE UPDATE OR DELETE ON "StatementRows"
                FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_statement_row();

            CREATE FUNCTION comunitapp_guard_statement_batch() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP='DELETE' AND EXISTS (
                    SELECT 1 FROM statement_batch_deletions
                    WHERE community=OLD."CommunityId" AND batch=OLD."Id" AND account=OLD."AccountId"
                      AND file_hash=OLD."FileHash" AND imported_by=OLD."CreatedByUserId" AND imported_at=OLD."CreatedAt"
                ) THEN RETURN OLD; END IF;
                RAISE EXCEPTION 'Statement import evidence is immutable' USING ERRCODE='23514';
            END $$;
            CREATE TRIGGER preserve_statement_batch BEFORE UPDATE OR DELETE ON "StatementBatches"
                FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_statement_batch();
            """);
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.Sql("""
            DROP TRIGGER preserve_statement_batch ON "StatementBatches";
            DROP FUNCTION comunitapp_guard_statement_batch();
            DROP TRIGGER preserve_statement_row ON "StatementRows";
            DROP FUNCTION comunitapp_guard_statement_row();
            """);
        foreach (var table in HistoryTables)
            migration.Sql($"DROP TRIGGER preserve_audit_evidence ON \"{table}\";");
        migration.Sql("DROP FUNCTION comunitapp_preserve_audit_evidence();");
    }
}
