using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212233000_BankReturns")]
public sealed class BankReturns : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE bank_returns (
            community uuid NOT NULL, id uuid NOT NULL, debit uuid NOT NULL, allocation uuid NOT NULL, fee uuid,
            reason varchar(1000) NOT NULL CHECK(length(trim(reason))>0), acknowledged boolean NOT NULL,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            cancelled_by uuid REFERENCES "AspNetUsers"("Id"), cancelled_at timestamptz, cancellation varchar(1000),
            CHECK (num_nonnulls(cancelled_by,cancelled_at,cancellation)=0 OR
                (num_nonnulls(cancelled_by,cancelled_at,cancellation)=3 AND length(trim(cancellation))>0)),
            PRIMARY KEY (community,id),
            FOREIGN KEY (community,debit) REFERENCES "StatementRows"("CommunityId","Id"),
            FOREIGN KEY (community,allocation) REFERENCES payment_allocations,
            FOREIGN KEY (community,fee) REFERENCES "Expenses"("CommunityId","Id")
        );
        CREATE UNIQUE INDEX bank_return_debit ON bank_returns(community,debit) WHERE cancelled_at IS NULL;
        CREATE UNIQUE INDEX bank_return_payment ON bank_returns(community,allocation) WHERE cancelled_at IS NULL;
        CREATE UNIQUE INDEX bank_return_fee ON bank_returns(community,fee) WHERE cancelled_at IS NULL;
        CREATE FUNCTION protect_bank_return() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='UPDATE' AND OLD.cancelled_at IS NULL AND NEW.cancelled_at IS NOT NULL AND
                (NEW.community,NEW.id,NEW.debit,NEW.allocation,NEW.fee,NEW.reason,NEW.acknowledged,NEW.actor,NEW.recorded_at)
                IS NOT DISTINCT FROM
                (OLD.community,OLD.id,OLD.debit,OLD.allocation,OLD.fee,OLD.reason,OLD.acknowledged,OLD.actor,OLD.recorded_at)
                THEN RETURN NEW;
            END IF;
            RAISE EXCEPTION 'Bank return history must be preserved' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER protect_bank_returns BEFORE UPDATE OR DELETE ON bank_returns
            FOR EACH ROW EXECUTE FUNCTION protect_bank_return();
        CREATE VIEW current_returns AS SELECT * FROM bank_returns WHERE cancelled_at IS NULL;
        CREATE OR REPLACE VIEW receipt_balances AS
            SELECT r.*, r.amount - COALESCE((
                SELECT SUM(p.amount) FROM active_payments p WHERE p.community=r.community AND p.property=r.property
                AND COALESCE(p.ordinary,p.assessment)=r.id AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')
                AND NOT EXISTS (SELECT 1 FROM current_returns t WHERE t.community=p.community AND t.allocation=p.id)
            ),0) AS remaining FROM issued_receipts r;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM bank_returns) THEN RAISE EXCEPTION 'Bank returns must be preserved'; END IF; END $$;
        CREATE OR REPLACE VIEW receipt_balances AS
            SELECT r.*, r.amount - COALESCE((
                SELECT SUM(p.amount) FROM active_payments p WHERE p.community=r.community AND p.property=r.property
                AND COALESCE(p.ordinary,p.assessment)=r.id AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')
            ),0) AS remaining FROM issued_receipts r;
        DROP VIEW current_returns;
        DROP TABLE bank_returns;
        DROP FUNCTION protect_bank_return();
        """);
}
