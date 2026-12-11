using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211150000_LinkInstallmentReceipts")]
public sealed class LinkInstallmentReceipts : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE assessment_receipts
            ADD COLUMN agreement uuid, ADD COLUMN installment_number integer,
            ADD CHECK ((agreement IS NULL) = (installment_number IS NULL)),
            ADD CHECK (agreement IS NULL OR version=1),
            ADD FOREIGN KEY (community,agreement,installment_number,property)
                REFERENCES assessment_property_installments(community,agreement,number,property);
        CREATE UNIQUE INDEX receipt_per_property_installment
            ON assessment_receipts(community,agreement,installment_number,property) WHERE agreement IS NOT NULL;
        DROP INDEX assessment_receipt_installment;
        CREATE UNIQUE INDEX assessment_receipt_installment ON assessment_receipts
            (community,property,lower(trim(reference)),due_date) WHERE version=1 AND agreement IS NULL;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM assessment_receipts WHERE agreement IS NOT NULL) THEN
            RAISE EXCEPTION 'Installment receipt links must be preserved'; END IF; END $$;
        DROP INDEX assessment_receipt_installment;
        ALTER TABLE assessment_receipts DROP COLUMN agreement, DROP COLUMN installment_number;
        CREATE UNIQUE INDEX assessment_receipt_installment ON assessment_receipts
            (community,property,lower(trim(reference)),due_date) WHERE version=1;
        """);
}
