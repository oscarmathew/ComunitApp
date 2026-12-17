using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// A bank return blocks the receipt from new SEPA batches until an administrator
// records, with a note, that it may be collected again. Each approval belongs to one return.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261217110000_ReturnRecollections")]
public sealed class ReturnRecollections : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE return_recollections (
            community uuid NOT NULL, bank_return uuid NOT NULL,
            note varchar(1000) NOT NULL CHECK (length(btrim(note)) > 0),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, bank_return),
            FOREIGN KEY (community, bank_return) REFERENCES bank_returns(community, id)
        );
        CREATE TRIGGER preserve_audit_evidence BEFORE UPDATE OR DELETE ON return_recollections
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS (SELECT 1 FROM return_recollections) THEN
            RAISE EXCEPTION 'Return recollections must be preserved'; END IF; END $$;
        DROP TABLE return_recollections;
        """);
}
