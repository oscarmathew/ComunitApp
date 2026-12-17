using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261217190000_SepaBankEvents")]
public sealed class SepaBankEvents : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE sepa_batch_events DROP CONSTRAINT sepa_batch_events_kind_check,
            ADD CONSTRAINT sepa_batch_events_kind_check CHECK (kind IN
                ('Created','Cancelled','Generated','Downloaded','Uploaded','PendingApproval','Submitted')),
            ADD COLUMN bank_date date,
            ADD COLUMN bank_reference varchar(140),
            ADD COLUMN evidence_reference varchar(250),
            ADD CONSTRAINT sepa_bank_details CHECK (
                CASE WHEN kind IN ('Uploaded','PendingApproval','Submitted') THEN
                    bank_date IS NOT NULL AND COALESCE(btrim(bank_reference),'') <> ''
                    AND COALESCE(btrim(evidence_reference),'') <> ''
                ELSE bank_date IS NULL AND bank_reference IS NULL AND evidence_reference IS NULL END);
        CREATE UNIQUE INDEX sepa_bank_step ON sepa_batch_events(community,batch,kind)
            WHERE bank_date IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE sepa_batch_events DROP CONSTRAINT sepa_batch_events_kind_check,
            ADD CONSTRAINT sepa_batch_events_kind_check CHECK (kind IN ('Created','Cancelled','Generated','Downloaded'));
        ALTER TABLE sepa_batch_events DROP COLUMN bank_date, DROP COLUMN bank_reference, DROP COLUMN evidence_reference;
        """);
}
