using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211100000_AssessmentReceipts")]
public sealed class AssessmentReceipts : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE assessment_receipts (
            community uuid NOT NULL, property uuid NOT NULL, id uuid NOT NULL, version integer NOT NULL CHECK(version>0),
            reference varchar(200) NOT NULL CHECK(length(trim(reference))>0), due_date date NOT NULL,
            amount numeric(28,2) NOT NULL CHECK(amount>0), ownership uuid NOT NULL, payer_name varchar(200) NOT NULL,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT current_timestamp,
            reason varchar(1000), CHECK ((version=1 AND reason IS NULL) OR (version>1 AND reason IS NOT NULL AND length(trim(reason))>0)),
            PRIMARY KEY (community,property,id,version),
            FOREIGN KEY (community,property,ownership) REFERENCES "Ownerships"("CommunityId","PropertyId","Id")
        );
        CREATE UNIQUE INDEX assessment_receipt_installment ON assessment_receipts
            (community,property,lower(trim(reference)),due_date) WHERE version=1;
        CREATE FUNCTION comunitapp_preserve_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Receipt history is immutable' USING ERRCODE='23514'; END $$;
        CREATE TRIGGER protect_receipts BEFORE UPDATE OR DELETE ON assessment_receipts
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        """);
    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM assessment_receipts) THEN RAISE EXCEPTION 'Receipt history must be preserved'; END IF; END $$;
        DROP TABLE assessment_receipts;
        DROP FUNCTION comunitapp_preserve_receipt();
        """);
}
