using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// Bank presentation terms per collection account (ADR 0053). Append-only versions; values stay a simulation
// until confirmed is set with the reference of the bank's confirmation.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261218130000_SepaBankSchedules")]
public sealed class SepaBankSchedules : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE sepa_bank_schedules (
            community uuid NOT NULL, account uuid NOT NULL,
            version integer NOT NULL CHECK (version >= 1),
            lead_days smallint NOT NULL CHECK (lead_days BETWEEN 0 AND 15),
            safety_days smallint NOT NULL CHECK (safety_days BETWEEN 0 AND 10),
            cutoff time(0) NOT NULL,
            time_zone varchar(64) NOT NULL CHECK (btrim(time_zone) <> ''),
            calendar varchar(16) NOT NULL CHECK (calendar IN ('Weekdays','Target')),
            signatures smallint NOT NULL CHECK (signatures BETWEEN 1 AND 5),
            confirmation_reference varchar(200) CHECK (confirmation_reference IS NULL OR btrim(confirmation_reference) <> ''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, account, version),
            FOREIGN KEY (community, account) REFERENCES "BankAccounts"("CommunityId", "Id")
        );
        CREATE INDEX ix_sepa_bank_schedules_actor ON sepa_bank_schedules (actor);

        CREATE FUNCTION comunitapp_guard_sepa_bank_schedule() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP <> 'INSERT' THEN
                RAISE EXCEPTION 'Bank schedule history must be preserved' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.version <> coalesce((SELECT max(version) FROM sepa_bank_schedules
                    WHERE community = NEW.community AND account = NEW.account), 0) + 1 THEN
                RAISE EXCEPTION 'Bank schedule versions must be consecutive' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER guard_sepa_bank_schedule BEFORE INSERT OR UPDATE OR DELETE ON sepa_bank_schedules
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_sepa_bank_schedule();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM sepa_bank_schedules) THEN
                RAISE EXCEPTION 'Bank schedule history must be preserved';
            END IF;
        END $$;
        DROP TABLE sepa_bank_schedules;
        DROP FUNCTION comunitapp_guard_sepa_bank_schedule();
        """);
}
