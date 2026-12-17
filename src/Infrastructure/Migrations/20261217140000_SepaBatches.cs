using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// A saved SEPA batch reserves each receipt it contains. Headers and lines are immutable;
// a line may only be released once, so the same receipt can be collected by a later batch.
// The batch state comes from its append-only event history.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261217140000_SepaBatches")]
public sealed class SepaBatches : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE sepa_batches (
            community uuid NOT NULL REFERENCES "Communities"("Id"), id uuid NOT NULL,
            request_id uuid NOT NULL, request_hash bytea NOT NULL CHECK (octet_length(request_hash) = 32),
            profile_version integer NOT NULL,
            period_from date NOT NULL, period_to date NOT NULL, collection_date date NOT NULL,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, id),
            UNIQUE (community, request_id),
            CHECK (period_from <= period_to),
            FOREIGN KEY (community, profile_version) REFERENCES "SepaCreditorProfiles"("CommunityId", "Version")
        );
        CREATE TABLE sepa_batch_lines (
            community uuid NOT NULL, id uuid NOT NULL, batch uuid NOT NULL, property uuid NOT NULL,
            ordinary uuid, assessment uuid, receipt_version integer NOT NULL CHECK (receipt_version >= 1),
            payer_name varchar(200) NOT NULL CHECK (length(btrim(payer_name)) > 0),
            mandate uuid NOT NULL,
            amount numeric NOT NULL CHECK (amount > 0 AND amount < 1e26 AND scale(amount) <= 2),
            released_at timestamptz,
            PRIMARY KEY (community, id),
            UNIQUE NULLS NOT DISTINCT (community, batch, property, ordinary, assessment),
            CHECK (num_nonnulls(ordinary, assessment) = 1),
            FOREIGN KEY (community, batch) REFERENCES sepa_batches(community, id),
            FOREIGN KEY (community, property, ordinary) REFERENCES ordinary_receipts(community, property, id),
            FOREIGN KEY (community, property, assessment, receipt_version) REFERENCES assessment_receipts,
            FOREIGN KEY (community, mandate) REFERENCES "SepaMandates"("CommunityId", "Id")
        );
        -- One active reservation per receipt, whatever its version.
        CREATE UNIQUE INDEX sepa_active_ordinary ON sepa_batch_lines(community, property, ordinary)
            WHERE released_at IS NULL AND ordinary IS NOT NULL;
        CREATE UNIQUE INDEX sepa_active_assessment ON sepa_batch_lines(community, property, assessment)
            WHERE released_at IS NULL AND assessment IS NOT NULL;
        CREATE INDEX sepa_batch_line_batch ON sepa_batch_lines(community, batch);
        CREATE TABLE sepa_batch_events (
            community uuid NOT NULL, batch uuid NOT NULL, version integer NOT NULL,
            kind varchar(20) NOT NULL CHECK (kind IN ('Created', 'Cancelled')),
            reason varchar(1000),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, batch, version),
            CHECK ((kind = 'Created') = (version = 1)),
            CHECK ((kind = 'Cancelled') = (reason IS NOT NULL) AND (reason IS NULL OR length(btrim(reason)) > 0)),
            FOREIGN KEY (community, batch) REFERENCES sepa_batches(community, id)
        );
        CREATE TRIGGER preserve_audit_evidence BEFORE UPDATE OR DELETE ON sepa_batches
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE TRIGGER preserve_audit_evidence BEFORE UPDATE OR DELETE ON sepa_batch_events
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE FUNCTION comunitapp_guard_sepa_batch_line() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'UPDATE' AND OLD.released_at IS NULL AND NEW.released_at IS NOT NULL
                AND to_jsonb(NEW) - 'released_at' = to_jsonb(OLD) - 'released_at' THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION 'SEPA batch lines are immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER guard_sepa_batch_line BEFORE UPDATE OR DELETE ON sepa_batch_lines
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_sepa_batch_line();
        CREATE VIEW sepa_batch_states AS
            SELECT DISTINCT ON (community, batch) community, batch, version,
                CASE kind WHEN 'Created' THEN 'Draft' ELSE kind END AS state, recorded_at AS changed_at
            FROM sepa_batch_events
            ORDER BY community, batch, version DESC;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS (SELECT 1 FROM sepa_batches) THEN
            RAISE EXCEPTION 'SEPA batches must be preserved'; END IF; END $$;
        DROP VIEW sepa_batch_states;
        DROP TABLE sepa_batch_events, sepa_batch_lines, sepa_batches;
        DROP FUNCTION comunitapp_guard_sepa_batch_line();
        """);
}
