using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261215183000_OrdinaryReceiptChanges")]
public sealed class OrdinaryReceiptChanges : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE ordinary_receipt_changes (
            community uuid NOT NULL, property uuid NOT NULL, receipt uuid NOT NULL,
            version integer NOT NULL CHECK (version > 1), request_id uuid NOT NULL,
            action text NOT NULL CHECK (action IN ('Correct','Cancel','Reissue')),
            ownership uuid NOT NULL, payer_name varchar(200) NOT NULL,
            reason varchar(1000) NOT NULL CHECK (btrim(reason) <> ''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,receipt,version), UNIQUE (community,request_id),
            FOREIGN KEY (community,property,receipt) REFERENCES ordinary_receipts(community,property,id),
            FOREIGN KEY (community,property,ownership) REFERENCES "Ownerships"("CommunityId","PropertyId","Id")
        );
        CREATE TRIGGER protect_ordinary_receipt_changes BEFORE UPDATE OR DELETE ON ordinary_receipt_changes
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        ALTER TABLE payment_allocations ADD COLUMN ordinary_payer varchar(200);
        CREATE VIEW ordinary_receipt_state AS
            SELECT r.community,r.property,r.batch,r.id,coalesce(c.version,1) AS version,
                coalesce(c.action='Cancel',false) AS cancelled,
                coalesce(c.ownership,d.ownership) AS ownership,coalesce(c.payer_name,d.payer_name) AS payer_name,
                coalesce((SELECT max(v.recorded_at) FROM ordinary_receipt_changes v
                    WHERE v.community=r.community AND v.receipt=r.id AND v.action='Reissue'),r.issued_at) AS issued_at
            FROM ordinary_receipts r JOIN monthly_dues_properties d USING(community,batch,property)
            LEFT JOIN LATERAL (SELECT * FROM ordinary_receipt_changes
                WHERE community=r.community AND receipt=r.id ORDER BY version DESC LIMIT 1) c ON true;

        CREATE VIEW original_issued_receipts AS
        SELECT r.community, r.property, r.id, 1 AS version, 'Ordinary'::text AS kind,
            d.property_name, d.payer_name, m.due_date, d.ordinary + d.reserve AS amount,
            NULL::text AS reference, s.collection AS account
        FROM ordinary_receipts r JOIN monthly_dues_properties d USING (community,batch,property)
        JOIN monthly_dues m ON m.community=r.community AND m.id=r.batch
        JOIN dues_settings s ON s.community=m.community AND s.start_date=m.start_date
            AND s.version=m.version AND s.revision=m.setting_revision
        UNION ALL
        SELECT a.community, a.property, a.id, a.version, 'Assessment', p."Name", a.payer_name,
            a.due_date, a.amount, a.reference, NULL::uuid
        FROM assessment_receipts a JOIN "Properties" p ON p."CommunityId"=a.community AND p."Id"=a.property
        WHERE NOT EXISTS (SELECT 1 FROM assessment_receipts newer WHERE newer.community=a.community
            AND newer.property=a.property AND newer.id=a.id AND newer.version>a.version);
        CREATE OR REPLACE VIEW issued_receipts AS
            SELECT r.community,r.property,r.id,coalesce(s.version,r.version) AS version,r.kind,
                r.property_name,coalesce(s.payer_name,r.payer_name) AS payer_name,
                r.due_date,r.amount,r.reference,r.account
            FROM original_issued_receipts r LEFT JOIN ordinary_receipt_state s
                ON r.kind='Ordinary' AND s.community=r.community AND s.id=r.id AND s.property=r.property
            WHERE s.cancelled IS NOT TRUE;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM ordinary_receipt_changes) THEN
                RAISE EXCEPTION 'Cannot remove receipt history';
            END IF;
        END $$;

        CREATE OR REPLACE VIEW issued_receipts AS
        SELECT r.community, r.property, r.id, 1 AS version, 'Ordinary'::text AS kind,
            d.property_name, d.payer_name, m.due_date, d.ordinary + d.reserve AS amount,
            NULL::text AS reference, s.collection AS account
        FROM ordinary_receipts r JOIN monthly_dues_properties d USING (community,batch,property)
        JOIN monthly_dues m ON m.community=r.community AND m.id=r.batch
        JOIN dues_settings s ON s.community=m.community AND s.start_date=m.start_date
            AND s.version=m.version AND s.revision=m.setting_revision
        UNION ALL
        SELECT a.community, a.property, a.id, a.version, 'Assessment', p."Name", a.payer_name,
            a.due_date, a.amount, a.reference, NULL::uuid
        FROM assessment_receipts a JOIN "Properties" p ON p."CommunityId"=a.community AND p."Id"=a.property
        WHERE NOT EXISTS (SELECT 1 FROM assessment_receipts newer WHERE newer.community=a.community
            AND newer.property=a.property AND newer.id=a.id AND newer.version>a.version);
        DROP VIEW original_issued_receipts,ordinary_receipt_state;
        DROP TABLE ordinary_receipt_changes;
        ALTER TABLE payment_allocations DROP COLUMN ordinary_payer;
        """);
}
