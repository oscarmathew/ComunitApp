using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261215090000_StatementBatchDeletions")]
public sealed class StatementBatchDeletions : Migration
{
    // Only traceability metadata is kept: no rows, descriptions, amounts or references of the deleted statement.
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE statement_batch_deletions (
            community uuid NOT NULL, batch uuid NOT NULL, account uuid NOT NULL,
            file_hash varchar(64) NOT NULL, row_count integer NOT NULL CHECK (row_count > 0),
            imported_by uuid NOT NULL REFERENCES "AspNetUsers"("Id"), imported_at timestamptz NOT NULL,
            deleted_by uuid NOT NULL REFERENCES "AspNetUsers"("Id"), deleted_at timestamptz NOT NULL,
            PRIMARY KEY (community,batch),
            FOREIGN KEY (community,account) REFERENCES "BankAccounts"("CommunityId","Id")
        );
        CREATE FUNCTION comunitapp_preserve_statement_batch_deletions() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Statement batch deletion history is immutable' USING ERRCODE='23514'; END $$;
        CREATE TRIGGER protect_statement_batch_deletions BEFORE UPDATE OR DELETE ON statement_batch_deletions
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_statement_batch_deletions();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM statement_batch_deletions) THEN RAISE EXCEPTION 'Statement batch deletion history must be preserved'; END IF;
        END $$;
        DROP TABLE statement_batch_deletions;
        DROP FUNCTION comunitapp_preserve_statement_batch_deletions();
        """);
}
