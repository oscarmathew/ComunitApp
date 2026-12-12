using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212163000_ReceiptCollections")]
public sealed class ReceiptCollections : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE VIEW issued_receipts AS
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
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP VIEW issued_receipts;
        """);
}
