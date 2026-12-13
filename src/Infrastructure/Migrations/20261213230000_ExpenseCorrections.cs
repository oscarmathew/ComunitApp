using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261213230000_ExpenseCorrections")]
public sealed class ExpenseCorrections : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE expense_corrections (
            community uuid NOT NULL, original uuid NOT NULL, replacement uuid,
            request_id uuid NOT NULL, request_hash bytea NOT NULL,
            reason varchar(1000) NOT NULL CHECK (btrim(reason) <> ''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,original), UNIQUE (community,replacement), UNIQUE (community,request_id),
            CHECK (original <> replacement),
            FOREIGN KEY (community,original) REFERENCES "Expenses"("CommunityId","Id"),
            FOREIGN KEY (community,replacement) REFERENCES "Expenses"("CommunityId","Id")
        );
        CREATE INDEX ix_expense_corrections_history ON expense_corrections (community,recorded_at DESC,original);
        CREATE TRIGGER preserve_expense_corrections BEFORE UPDATE OR DELETE ON expense_corrections
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_expense();

        CREATE VIEW current_expenses AS
            SELECT e.* FROM "Expenses" e WHERE NOT EXISTS (
                SELECT 1 FROM expense_corrections c WHERE c.community=e."CommunityId" AND c.original=e."Id");
        CREATE VIEW correctable_expenses AS
            SELECT e.* FROM current_expenses e WHERE e."Origin"='Manual'
            AND NOT EXISTS (SELECT 1 FROM active_expense_payments p
                WHERE p.community=e."CommunityId" AND p.expense=e."Id")
            AND NOT EXISTS (SELECT 1 FROM "StatementRows" s
                WHERE s."CommunityId"=e."CommunityId" AND s."ExpenseId"=e."Id");
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM expense_corrections) THEN
                RAISE EXCEPTION 'Cannot remove recorded expense corrections';
            END IF;
        END $$;
        DROP VIEW correctable_expenses, current_expenses;
        DROP TABLE expense_corrections;
        """);
}
