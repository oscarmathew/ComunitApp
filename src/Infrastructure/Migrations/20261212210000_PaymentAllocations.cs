using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212210000_PaymentAllocations")]
public sealed class PaymentAllocations : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE ordinary_receipts ADD UNIQUE (community,property,id);
        CREATE TABLE payment_allocations (
            community uuid NOT NULL, id uuid NOT NULL DEFAULT gen_random_uuid(), source_row uuid NOT NULL,
            request_id uuid NOT NULL, request_hash bytea NOT NULL, property uuid NOT NULL,
            ordinary uuid, assessment uuid, assessment_version integer,
            amount numeric NOT NULL CHECK (amount > 0 AND amount < 1e26 AND scale(amount) <= 2),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            duplicate_acknowledged boolean NOT NULL,
            PRIMARY KEY (community,id),
            UNIQUE NULLS NOT DISTINCT (community,request_id,property,ordinary,assessment),
            CHECK (num_nonnulls(ordinary,assessment)=1 AND (assessment IS NULL)=(assessment_version IS NULL)),
            FOREIGN KEY (community,source_row) REFERENCES "StatementRows"("CommunityId","Id"),
            FOREIGN KEY (community,property,ordinary) REFERENCES ordinary_receipts(community,property,id),
            FOREIGN KEY (community,property,assessment,assessment_version) REFERENCES assessment_receipts
        );
        CREATE INDEX payment_source ON payment_allocations(community,source_row);
        CREATE INDEX payment_target ON payment_allocations(community,property,COALESCE(ordinary,assessment));
        CREATE TABLE payment_reversals (
            community uuid NOT NULL, allocation uuid NOT NULL, reason varchar(1000) NOT NULL CHECK(length(trim(reason))>0),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,allocation), FOREIGN KEY (community,allocation) REFERENCES payment_allocations
        );
        CREATE TRIGGER preserve_payments BEFORE UPDATE OR DELETE ON payment_allocations
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        CREATE TRIGGER preserve_reversals BEFORE UPDATE OR DELETE ON payment_reversals
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        CREATE VIEW active_payments AS
            SELECT p.* FROM payment_allocations p WHERE NOT EXISTS
                (SELECT 1 FROM payment_reversals v WHERE v.community=p.community AND v.allocation=p.id);
        CREATE VIEW receipt_balances AS
            SELECT r.*, r.amount - COALESCE((
                SELECT SUM(p.amount) FROM active_payments p WHERE p.community=r.community AND p.property=r.property
                AND COALESCE(p.ordinary,p.assessment)=r.id AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')
            ),0) AS remaining FROM issued_receipts r;
        CREATE VIEW credit_totals AS
            SELECT p.community,p.source_row, SUM(p.amount) AS paid,
                SUM(p.amount)=s."SignedAmount"::numeric AS complete
            FROM active_payments p JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            GROUP BY p.community,p.source_row,s."SignedAmount";
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM payment_allocations) THEN RAISE EXCEPTION 'Payments must be preserved'; END IF; END $$;
        DROP VIEW credit_totals,receipt_balances,active_payments;
        DROP TABLE payment_reversals,payment_allocations;
        ALTER TABLE ordinary_receipts DROP CONSTRAINT ordinary_receipts_community_property_id_key;
        """);
}
