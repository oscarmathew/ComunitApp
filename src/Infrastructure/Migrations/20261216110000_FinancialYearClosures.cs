using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261216110000_FinancialYearClosures")]
public sealed class FinancialYearClosures : Migration
{
    private static readonly string[] Tables =
    [
        "Expenses", "StatementRows", "BankAccounts", "expense_classifications", "expense_corrections",
        "budget_entries", "budget_lines", "dues_settings", "dues_settings_rules", "monthly_dues",
        "monthly_dues_properties", "ordinary_receipts", "ordinary_receipt_changes", "assessment_receipts",
        "assessment_property_installments", "treasury_closings", "payment_allocations", "payment_reversals",
        "expense_payments", "expense_payment_reversals", "bank_returns"
    ];

    protected override void Up(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE TABLE financial_year_fences (
                community uuid PRIMARY KEY REFERENCES "Communities"("Id"), revision bigint NOT NULL DEFAULT 0
            );
            CREATE TABLE financial_year_closures (
                community uuid NOT NULL, start_date date NOT NULL, end_date date NOT NULL, version int NOT NULL,
                request_id uuid NOT NULL, fingerprint varchar(64) NOT NULL, agreement varchar(500) NOT NULL CHECK (btrim(agreement)<>''),
                actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
                review jsonb NOT NULL, ledger jsonb NOT NULL,
                PRIMARY KEY (community,start_date), UNIQUE (community,request_id),
                FOREIGN KEY (community,start_date,version) REFERENCES budget_entries(community,start_date,version),
                CHECK (end_date=(start_date + interval '1 year' - interval '1 day')::date)
            );
            CREATE TRIGGER preserve_year_closure BEFORE UPDATE OR DELETE ON financial_year_closures
                FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();

            CREATE FUNCTION comunitapp_guard_financial_year() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE tenant uuid; effective date; previous_date date; movement uuid;
            BEGIN
                IF TG_TABLE_NAME IN ('Expenses','StatementRows','BankAccounts') THEN
                    tenant := NEW."CommunityId";
                ELSE
                    tenant := NEW.community;
                END IF;
                -- Writers hold a shared row lock. Closing updates this row so stale serializable
                -- transactions cannot continue with a snapshot taken before the close.
                INSERT INTO financial_year_fences(community) VALUES (tenant) ON CONFLICT DO NOTHING;
                PERFORM 1 FROM financial_year_fences WHERE community=tenant FOR SHARE;
                IF NOT EXISTS (SELECT 1 FROM financial_year_closures WHERE community=tenant) THEN RETURN NEW; END IF;
                CASE
                    WHEN TG_TABLE_NAME='BankAccounts' THEN RETURN NEW;
                    WHEN TG_TABLE_NAME IN ('Expenses','StatementRows') THEN effective := NEW."Date";
                    WHEN TG_TABLE_NAME='expense_classifications' THEN
                        SELECT "Date" INTO effective FROM "Expenses" WHERE "CommunityId"=tenant AND "Id"=NEW.expense;
                    WHEN TG_TABLE_NAME='expense_corrections' THEN
                        SELECT "Date" INTO effective FROM "Expenses" WHERE "CommunityId"=tenant AND "Id"=NEW.original;
                    WHEN TG_TABLE_NAME IN ('budget_entries','budget_lines','dues_settings','dues_settings_rules') THEN
                        effective := NEW.start_date;
                    WHEN TG_TABLE_NAME='monthly_dues' THEN effective := NEW.due_date; previous_date := NEW.start_date;
                    WHEN TG_TABLE_NAME IN ('ordinary_receipts','monthly_dues_properties') THEN
                        SELECT due_date INTO effective FROM monthly_dues WHERE community=tenant AND id=NEW.batch;
                    WHEN TG_TABLE_NAME='ordinary_receipt_changes' THEN
                        SELECT m.due_date INTO effective FROM ordinary_receipts o JOIN monthly_dues m
                            ON m.community=o.community AND m.id=o.batch WHERE o.community=tenant AND o.id=NEW.receipt;
                    WHEN TG_TABLE_NAME='assessment_property_installments' THEN effective := NEW.due_date;
                    WHEN TG_TABLE_NAME='assessment_receipts' THEN
                        effective := NEW.due_date;
                        SELECT due_date INTO previous_date FROM assessment_receipts
                            WHERE community=tenant AND property=NEW.property AND id=NEW.id ORDER BY version DESC LIMIT 1;
                    WHEN TG_TABLE_NAME='treasury_closings' THEN effective := NEW.closing_date;
                    WHEN TG_TABLE_NAME='payment_allocations' THEN movement := NEW.source_row;
                    WHEN TG_TABLE_NAME IN ('expense_payments','bank_returns') THEN movement := NEW.debit;
                    WHEN TG_TABLE_NAME='payment_reversals' THEN
                        SELECT source_row INTO movement FROM payment_allocations WHERE community=tenant AND id=NEW.allocation;
                    WHEN TG_TABLE_NAME='expense_payment_reversals' THEN
                        SELECT debit INTO movement FROM expense_payments WHERE community=tenant AND id=NEW.payment;
                END CASE;
                IF movement IS NOT NULL THEN
                    SELECT "Date" INTO effective FROM "StatementRows" WHERE "CommunityId"=tenant AND "Id"=movement;
                END IF;
                IF EXISTS (SELECT 1 FROM financial_year_closures WHERE community=tenant
                    AND (effective BETWEEN start_date AND end_date OR previous_date BETWEEN start_date AND end_date)) THEN
                    RAISE EXCEPTION 'Financial year closed' USING ERRCODE='P4701';
                END IF;
                RETURN NEW;
            END $$;
            """);
        foreach (var table in Tables)
        {
            var events = table is "StatementRows" or "bank_returns" ? "INSERT OR UPDATE" : "INSERT";
            migration.Sql($"""
                CREATE TRIGGER guard_financial_year BEFORE {events} ON "{table}"
                    FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_financial_year();
                """);
        }
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM financial_year_closures) THEN
                    RAISE EXCEPTION 'Financial year history must be preserved';
                END IF;
            END $$;
            """);
        foreach (var table in Tables)
            migration.Sql($"DROP TRIGGER guard_financial_year ON \"{table}\";");
        migration.Sql("""
            DROP FUNCTION comunitapp_guard_financial_year();
            DROP TABLE financial_year_closures, financial_year_fences;
            """);
    }
}
