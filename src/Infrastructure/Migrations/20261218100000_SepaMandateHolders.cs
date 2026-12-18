using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// The debtor named in the mandate can differ from the owner and the payer. Each verified name is appended
// with its evidence; the latest version is the one written to SEPA files. Mandates registered before this
// migration have no holder and stay blocked until an administrator verifies one.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261218100000_SepaMandateHolders")]
public sealed class SepaMandateHolders : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE sepa_mandate_holders (
            community uuid NOT NULL, mandate uuid NOT NULL, version integer NOT NULL CHECK (version >= 1),
            request_id uuid NOT NULL,
            name varchar(70) NOT NULL CHECK (length(btrim(name)) > 0 AND name = btrim(name)),
            evidence varchar(200) NOT NULL CHECK (length(btrim(evidence)) > 0),
            reason varchar(200) CHECK (reason IS NULL OR length(btrim(reason)) > 0),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, mandate, version),
            UNIQUE (community, request_id),
            FOREIGN KEY (community, mandate) REFERENCES "SepaMandates"("CommunityId", "Id")
        );
        CREATE INDEX ix_sepa_mandate_holders_actor ON sepa_mandate_holders (actor);

        CREATE FUNCTION comunitapp_sepa_mandate_holder_guard() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP <> 'INSERT' THEN
                RAISE EXCEPTION 'SEPA mandate holder history must be preserved' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.version <> coalesce((SELECT max(version) FROM sepa_mandate_holders
                    WHERE community = NEW.community AND mandate = NEW.mandate), 0) + 1 THEN
                RAISE EXCEPTION 'SEPA mandate holder versions must be consecutive' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.version > 1 AND NEW.reason IS NULL THEN
                RAISE EXCEPTION 'A holder change needs a reason' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (SELECT 1 FROM "SepaMandates" WHERE "CommunityId" = NEW.community AND "Id" = NEW.mandate
                    AND "RevokedAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'A revoked mandate cannot change holder' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER sepa_mandate_holder_guard
            BEFORE INSERT OR UPDATE OR DELETE ON sepa_mandate_holders
            FOR EACH ROW EXECUTE FUNCTION comunitapp_sepa_mandate_holder_guard();

        CREATE VIEW sepa_mandate_current_holders AS
            SELECT DISTINCT ON (community, mandate) community, mandate, version, name
            FROM sepa_mandate_holders ORDER BY community, mandate, version DESC;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM sepa_mandate_holders) THEN
                RAISE EXCEPTION 'SEPA mandate holder history must be preserved';
            END IF;
        END $$;
        DROP VIEW sepa_mandate_current_holders;
        DROP TABLE sepa_mandate_holders;
        DROP FUNCTION comunitapp_sepa_mandate_holder_guard();
        """);
}
