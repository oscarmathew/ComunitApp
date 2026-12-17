using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261217170000_SepaFiles")]
public sealed class SepaFiles : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE sepa_batch_events DROP CONSTRAINT sepa_batch_events_kind_check,
            ADD CONSTRAINT sepa_batch_events_kind_check CHECK (kind IN ('Created','Cancelled','Generated','Downloaded'));
        ALTER TABLE sepa_batch_events ADD COLUMN confirmed_not_uploaded boolean NOT NULL DEFAULT false;
        CREATE TABLE sepa_files (
            community uuid NOT NULL, batch uuid NOT NULL,
            format text NOT NULL, protected_xml bytea NOT NULL,
            sha256 bytea NOT NULL CHECK (octet_length(sha256)=32),
            verified_by uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            verified_at timestamptz NOT NULL,
            PRIMARY KEY (community,batch),
            FOREIGN KEY (community,batch) REFERENCES sepa_batches
        );
        CREATE TABLE sepa_file_concepts (
            community uuid NOT NULL, batch uuid NOT NULL, line uuid NOT NULL,
            concept varchar(140) NOT NULL,
            PRIMARY KEY (community,batch,line),
            FOREIGN KEY (community,batch) REFERENCES sepa_files,
            FOREIGN KEY (community,line) REFERENCES sepa_batch_lines(community,id)
        );
        CREATE TRIGGER preserve_file BEFORE UPDATE OR DELETE ON sepa_files
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE TRIGGER preserve_concept BEFORE UPDATE OR DELETE ON sepa_file_concepts
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS (SELECT FROM sepa_files) THEN
            RAISE EXCEPTION 'SEPA files must be preserved'; END IF; END $$;
        ALTER TABLE sepa_batch_events DROP COLUMN confirmed_not_uploaded;
        DROP TABLE sepa_file_concepts, sepa_files;
        ALTER TABLE sepa_batch_events DROP CONSTRAINT sepa_batch_events_kind_check,
            ADD CONSTRAINT sepa_batch_events_kind_check CHECK (kind IN ('Created','Cancelled'));
        """);
}
