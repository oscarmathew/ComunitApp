using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261217200000_SepaOrderEvents")]
public sealed class SepaOrderEvents : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE sepa_order_events (
            community uuid NOT NULL, line uuid NOT NULL, version integer NOT NULL CHECK(version>0),
            kind text NOT NULL CHECK(kind IN ('Matched','Rejected','Cancelled','Returned','Corrected')),
            allocation uuid, bank_return uuid,
            evidence varchar(250) NOT NULL CHECK(btrim(evidence)<>''),
            reason varchar(1000) NOT NULL CHECK(btrim(reason)<>''),
            confirmed boolean NOT NULL CHECK(confirmed),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY(community,line,version),
            FOREIGN KEY(community,line) REFERENCES sepa_batch_lines(community,id),
            FOREIGN KEY(community,allocation) REFERENCES payment_allocations(community,id),
            FOREIGN KEY(community,bank_return) REFERENCES bank_returns(community,id),
            CHECK ((kind='Matched')=(allocation IS NOT NULL)),
            CHECK ((kind='Returned')=(bank_return IS NOT NULL))
        );
        CREATE INDEX sepa_order_payment ON sepa_order_events(community,allocation) WHERE allocation IS NOT NULL;
        CREATE TRIGGER preserve_order_events BEFORE UPDATE OR DELETE ON sepa_order_events
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();
        CREATE VIEW sepa_order_latest AS
            SELECT DISTINCT ON (community,line) * FROM sepa_order_events ORDER BY community,line,version DESC;

        CREATE OR REPLACE FUNCTION comunitapp_guard_sepa_batch_line() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='UPDATE' AND to_jsonb(NEW)-'released_at'=to_jsonb(OLD)-'released_at' THEN
                IF OLD.released_at IS NULL AND NEW.released_at IS NOT NULL THEN RETURN NEW; END IF;
                IF OLD.released_at IS NOT NULL AND NEW.released_at IS NULL AND EXISTS (
                    SELECT 1 FROM sepa_order_latest e JOIN sepa_order_events prev
                      ON prev.community=e.community AND prev.line=e.line AND prev.version=e.version-1
                    WHERE e.community=OLD.community AND e.line=OLD.id AND e.kind='Corrected'
                      AND prev.kind IN ('Rejected','Cancelled','Returned') AND prev.recorded_at=OLD.released_at
                ) THEN RETURN NEW; END IF;
            END IF;
            RAISE EXCEPTION 'SEPA batch lines are immutable' USING ERRCODE='23514';
        END $$;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT FROM sepa_order_events) THEN
            RAISE EXCEPTION 'SEPA order history must be preserved'; END IF; END $$;
        CREATE OR REPLACE FUNCTION comunitapp_guard_sepa_batch_line() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='UPDATE' AND OLD.released_at IS NULL AND NEW.released_at IS NOT NULL AND
                to_jsonb(NEW)-'released_at'=to_jsonb(OLD)-'released_at' THEN RETURN NEW; END IF;
            RAISE EXCEPTION 'SEPA batch lines are immutable' USING ERRCODE='23514';
        END $$;
        DROP VIEW sepa_order_latest;
        DROP TABLE sepa_order_events;
        """);
}
