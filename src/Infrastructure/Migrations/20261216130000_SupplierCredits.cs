using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261216130000_SupplierCredits")]
public sealed class SupplierCredits : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE supplier_credits (
            community uuid NOT NULL, id uuid NOT NULL, source_row uuid NOT NULL, expense uuid NOT NULL,
            amount numeric NOT NULL CHECK(amount>0 AND amount<1e26 AND scale(amount)<=2),
            prior_year boolean NOT NULL, reason varchar(1000) NOT NULL CHECK(btrim(reason)<>''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            request_hash bytea NOT NULL, acknowledged boolean NOT NULL,
            PRIMARY KEY(community,id),
            FOREIGN KEY(community,source_row) REFERENCES "StatementRows"("CommunityId","Id"),
            FOREIGN KEY(community,expense) REFERENCES "Expenses"("CommunityId","Id")
        );
        CREATE INDEX supplier_credits_source ON supplier_credits(community,source_row);
        CREATE INDEX supplier_credits_target ON supplier_credits(community,expense);
        CREATE TABLE supplier_credit_reversals (
            community uuid NOT NULL, credit uuid NOT NULL, reason varchar(1000) NOT NULL CHECK(btrim(reason)<>''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(community,credit), FOREIGN KEY(community,credit) REFERENCES supplier_credits
        );
        CREATE TRIGGER preserve_supplier_credits BEFORE UPDATE OR DELETE ON supplier_credits
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE TRIGGER preserve_supplier_reversals BEFORE UPDATE OR DELETE ON supplier_credit_reversals
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE FUNCTION guard_supplier_credit_year() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE movement uuid;
        BEGIN
            PERFORM 1 FROM financial_year_fences WHERE community=NEW.community FOR SHARE;
            IF TG_TABLE_NAME='supplier_credits' THEN movement:=NEW.source_row;
            ELSE SELECT source_row INTO movement FROM supplier_credits WHERE community=NEW.community AND id=NEW.credit;
            END IF;
            IF EXISTS (SELECT 1 FROM financial_year_closures f JOIN "StatementRows" s
                ON f.community=s."CommunityId" AND s."Date" BETWEEN f.start_date AND f.end_date
                WHERE f.community=NEW.community AND s."Id"=movement) THEN
                RAISE EXCEPTION 'Financial year closed' USING ERRCODE='P4701';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER guard_credit_year BEFORE INSERT ON supplier_credits FOR EACH ROW EXECUTE FUNCTION guard_supplier_credit_year();
        CREATE TRIGGER guard_reversal_year BEFORE INSERT ON supplier_credit_reversals FOR EACH ROW EXECUTE FUNCTION guard_supplier_credit_year();
        CREATE VIEW active_supplier_credits AS
            SELECT c.*,s."Date" AS credited_on FROM supplier_credits c
            JOIN "StatementRows" s ON s."CommunityId"=c.community AND s."Id"=c.source_row
            WHERE NOT EXISTS (SELECT 1 FROM supplier_credit_reversals r WHERE r.community=c.community AND r.credit=c.id);
        CREATE OR REPLACE VIEW credit_totals AS
            SELECT p.community,p.source_row, SUM(p.amount) AS paid,
                SUM(p.amount)=s."SignedAmount"::numeric AS complete
            FROM (SELECT community,source_row,amount FROM active_payments UNION ALL
                  SELECT community,source_row,amount FROM active_supplier_credits) p
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            GROUP BY p.community,p.source_row,s."SignedAmount";
        CREATE VIEW expense_report_entries AS
            SELECT "CommunityId","Id","CategoryId","Date","Description","Amount","Currency","Origin","CreatedByUserId","CreatedAt"
                FROM current_expenses
            UNION ALL
            SELECT c.community,c.id,e."CategoryId",c.credited_on,e."Description",-c.amount,e."Currency",
                CASE WHEN c.prior_year THEN 'PriorAdjustment' ELSE 'SupplierCredit' END,c.actor,c.recorded_at
            FROM active_supplier_credits c JOIN current_expenses e ON e."CommunityId"=c.community AND e."Id"=c.expense;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM supplier_credits) THEN RAISE EXCEPTION 'Supplier credits must be preserved'; END IF; END $$;
        DROP VIEW expense_report_entries;
        CREATE OR REPLACE VIEW credit_totals AS
            SELECT p.community,p.source_row,SUM(p.amount) AS paid,SUM(p.amount)=s."SignedAmount"::numeric AS complete
            FROM active_payments p JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            GROUP BY p.community,p.source_row,s."SignedAmount";
        DROP VIEW active_supplier_credits;
        DROP TABLE supplier_credit_reversals,supplier_credits;
        DROP FUNCTION guard_supplier_credit_year();
        """);
}
