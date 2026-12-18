using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// Each order keeps the holder version and the exact debtor name written to its XML, so the batch detail
// still matches the original file after the mandate holder changes. Files generated before this migration
// are reconstructed from the immutable holder history (the version in force when the file was generated)
// or, for files older than holders, from the payer name the generator used then; their name is not exact text.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261218150000_SepaFileDebtors")]
public sealed class SepaFileDebtors : Migration
{
    public const string Backfill = """
        INSERT INTO sepa_file_debtors (community,batch,line,mandate,holder_version,debtor_name,reconstructed)
        SELECT c.community, c.batch, c.line, l.mandate,
            (SELECT max(h.version) FROM sepa_mandate_holders h
             WHERE h.community=l.community AND h.mandate=l.mandate AND h.recorded_at<=f.verified_at),
            NULL, true
        FROM sepa_file_concepts c
        JOIN sepa_files f ON f.community=c.community AND f.batch=c.batch
        JOIN sepa_batch_lines l ON l.community=c.community AND l.id=c.line
        WHERE NOT EXISTS (SELECT FROM sepa_file_debtors d
            WHERE d.community=c.community AND d.batch=c.batch AND d.line=c.line);
        """;

    protected override void Up(MigrationBuilder migration) => migration.Sql($"""
        CREATE TABLE sepa_file_debtors (
            community uuid NOT NULL, batch uuid NOT NULL, line uuid NOT NULL, mandate uuid NOT NULL,
            holder_version integer,
            debtor_name varchar(70) CHECK (debtor_name IS NULL OR length(btrim(debtor_name)) > 0),
            reconstructed boolean NOT NULL DEFAULT false,
            PRIMARY KEY (community,batch,line),
            FOREIGN KEY (community,batch) REFERENCES sepa_files,
            FOREIGN KEY (community,line) REFERENCES sepa_batch_lines(community,id),
            FOREIGN KEY (community,mandate,holder_version) REFERENCES sepa_mandate_holders(community,mandate,version),
            CHECK (reconstructed OR (holder_version IS NOT NULL AND debtor_name IS NOT NULL))
        );
        CREATE TRIGGER preserve_debtor BEFORE UPDATE OR DELETE ON sepa_file_debtors
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        {Backfill}
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS (SELECT FROM sepa_file_debtors WHERE NOT reconstructed) THEN
            RAISE EXCEPTION 'SEPA file debtors must be preserved'; END IF; END $$;
        DROP TABLE sepa_file_debtors;
        """);
}
