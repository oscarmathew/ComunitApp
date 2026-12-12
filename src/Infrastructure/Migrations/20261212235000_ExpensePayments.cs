using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212235000_ExpensePayments")]
public sealed class ExpensePayments : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE expense_payments (
            community uuid NOT NULL, id uuid NOT NULL DEFAULT gen_random_uuid(), debit uuid NOT NULL,
            expense uuid NOT NULL, request_id uuid NOT NULL, request_hash bytea NOT NULL,
            amount numeric NOT NULL CHECK (amount > 0 AND amount < 1e26 AND scale(amount) <= 2),
            acknowledged boolean NOT NULL, actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,id), UNIQUE (community,request_id,expense),
            FOREIGN KEY (community,debit) REFERENCES "StatementRows"("CommunityId","Id"),
            FOREIGN KEY (community,expense) REFERENCES "Expenses"("CommunityId","Id")
        );
        CREATE INDEX expense_payment_source ON expense_payments(community,debit);
        CREATE INDEX expense_payment_target ON expense_payments(community,expense);
        CREATE TABLE expense_payment_reversals (
            community uuid NOT NULL, payment uuid NOT NULL, reason varchar(1000) NOT NULL CHECK(length(trim(reason))>0),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,payment), FOREIGN KEY (community,payment) REFERENCES expense_payments
        );
        CREATE TRIGGER preserve_expense_payments BEFORE UPDATE OR DELETE ON expense_payments
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        CREATE TRIGGER preserve_expense_reversals BEFORE UPDATE OR DELETE ON expense_payment_reversals
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        CREATE VIEW active_expense_payments AS
            SELECT p.* FROM expense_payments p WHERE NOT EXISTS (
                SELECT 1 FROM expense_payment_reversals v WHERE v.community=p.community AND v.payment=p.id);
        CREATE VIEW expense_balances AS
            SELECT e."CommunityId" AS community,e."Id" AS expense,e."Amount" - COALESCE((
                SELECT SUM(p.amount) FROM active_expense_payments p
                WHERE p.community=e."CommunityId" AND p.expense=e."Id"
            ),0) AS remaining FROM "Expenses" e;
        CREATE VIEW debit_totals AS
            SELECT p.community,p.debit,SUM(p.amount) AS paid,
                SUM(p.amount)=-s."SignedAmount"::numeric AS complete
            FROM active_expense_payments p JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.debit
            GROUP BY p.community,p.debit,s."SignedAmount";
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM expense_payments) THEN RAISE EXCEPTION 'Payments must be preserved'; END IF; END $$;
        DROP VIEW debit_totals,expense_balances,active_expense_payments;
        DROP TABLE expense_payment_reversals,expense_payments;
        """);
}
