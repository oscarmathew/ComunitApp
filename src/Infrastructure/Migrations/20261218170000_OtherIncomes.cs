using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261218170000_OtherIncomes")]
public sealed class OtherIncomes : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE other_incomes (
            community uuid NOT NULL, id uuid NOT NULL, source_row uuid NOT NULL,
            amount numeric NOT NULL CHECK(amount>0 AND amount<1e26 AND scale(amount)<=2),
            reason varchar(1000) NOT NULL CHECK(btrim(reason)<>''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            request_hash bytea NOT NULL, acknowledged boolean NOT NULL,
            PRIMARY KEY(community,id), FOREIGN KEY(community,source_row) REFERENCES "StatementRows"("CommunityId","Id")
        );
        CREATE INDEX other_income_source ON other_incomes(community,source_row);
        CREATE TABLE other_income_reversals (
            community uuid NOT NULL, income uuid NOT NULL, reason varchar(1000) NOT NULL CHECK(btrim(reason)<>''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(community,income), FOREIGN KEY(community,income) REFERENCES other_incomes
        );
        CREATE TRIGGER preserve_other_income BEFORE UPDATE OR DELETE ON other_incomes
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE TRIGGER preserve_other_income_reversal BEFORE UPDATE OR DELETE ON other_income_reversals
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE FUNCTION guard_other_income_year() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE movement uuid;
        BEGIN
            INSERT INTO financial_year_fences(community) VALUES (NEW.community) ON CONFLICT DO NOTHING;
            PERFORM 1 FROM financial_year_fences WHERE community=NEW.community FOR SHARE;
            IF TG_TABLE_NAME='other_incomes' THEN movement:=NEW.source_row;
            ELSE SELECT source_row INTO movement FROM other_incomes WHERE community=NEW.community AND id=NEW.income;
            END IF;
            IF EXISTS (SELECT 1 FROM financial_year_closures f JOIN "StatementRows" s
                ON f.community=s."CommunityId" AND s."Date" BETWEEN f.start_date AND f.end_date
                WHERE f.community=NEW.community AND s."Id"=movement) THEN
                RAISE EXCEPTION 'Financial year closed' USING ERRCODE='P4701';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER guard_other_income_year BEFORE INSERT ON other_incomes
            FOR EACH ROW EXECUTE FUNCTION guard_other_income_year();
        CREATE TRIGGER guard_other_income_reversal_year BEFORE INSERT ON other_income_reversals
            FOR EACH ROW EXECUTE FUNCTION guard_other_income_year();
        CREATE VIEW active_other_incomes AS
            SELECT c.*,s."Date" AS received_on FROM other_incomes c
            JOIN "StatementRows" s ON s."CommunityId"=c.community AND s."Id"=c.source_row
            WHERE NOT EXISTS (SELECT 1 FROM other_income_reversals r WHERE r.community=c.community AND r.income=c.id);
        CREATE OR REPLACE VIEW credit_totals AS
            SELECT p.community,p.source_row, SUM(p.amount) AS paid,
                SUM(p.amount)=s."SignedAmount"::numeric AS complete
            FROM (SELECT community,source_row,amount FROM active_payments UNION ALL
                  SELECT community,source_row,amount FROM active_supplier_credits UNION ALL
                  SELECT community,source_row,amount FROM active_other_incomes) p
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            GROUP BY p.community,p.source_row,s."SignedAmount";
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM other_incomes) THEN RAISE EXCEPTION 'Income history must be preserved'; END IF; END $$;
        CREATE OR REPLACE VIEW credit_totals AS
            SELECT p.community,p.source_row, SUM(p.amount) AS paid,
                SUM(p.amount)=s."SignedAmount"::numeric AS complete
            FROM (SELECT community,source_row,amount FROM active_payments UNION ALL
                  SELECT community,source_row,amount FROM active_supplier_credits) p
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            GROUP BY p.community,p.source_row,s."SignedAmount";
        DROP VIEW active_other_incomes;
        DROP TABLE other_income_reversals,other_incomes;
        DROP FUNCTION guard_other_income_year();
        """);
}
