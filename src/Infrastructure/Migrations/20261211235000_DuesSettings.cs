using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211235000_DuesSettings")]
public sealed class DuesSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE dues_settings (
            community uuid NOT NULL, start_date date NOT NULL, version integer NOT NULL,
            revision integer NOT NULL CHECK (revision > 0),
            collection uuid NOT NULL, reserve uuid CHECK (reserve <> collection),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL DEFAULT current_timestamp,
            PRIMARY KEY (community,start_date,version,revision),
            FOREIGN KEY (community,start_date,version) REFERENCES budget_entries,
            FOREIGN KEY (community,collection) REFERENCES "BankAccounts"("CommunityId","Id"),
            FOREIGN KEY (community,reserve) REFERENCES "BankAccounts"("CommunityId","Id")
        );
        CREATE TABLE dues_settings_rules (
            community uuid NOT NULL, start_date date NOT NULL, version integer NOT NULL,
            revision integer NOT NULL, category uuid NOT NULL, rule_id uuid NOT NULL,
            PRIMARY KEY (community,start_date,version,revision,category),
            FOREIGN KEY (community,start_date,version,revision) REFERENCES dues_settings,
            FOREIGN KEY (community,start_date,version,category) REFERENCES budget_lines,
            FOREIGN KEY (community,rule_id) REFERENCES "AllocationRules"("CommunityId","Id")
        );
        CREATE FUNCTION comunitapp_guard_dues_settings() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='INSERT' THEN
                IF EXISTS (SELECT 1 FROM dues_settings WHERE community=NEW.community AND start_date=NEW.start_date
                    AND version=NEW.version AND revision=NEW.revision AND xmin=pg_current_xact_id()::text::xid)
                    THEN RETURN NEW; END IF;
            END IF;
            RAISE EXCEPTION 'Dues settings history is immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER protect_dues_settings BEFORE UPDATE OR DELETE ON dues_settings
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_dues_settings();
        CREATE TRIGGER protect_dues_rules BEFORE INSERT OR UPDATE OR DELETE ON dues_settings_rules
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_dues_settings();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM dues_settings) THEN RAISE EXCEPTION 'Dues history must be preserved'; END IF; END $$;
        DROP TABLE dues_settings_rules, dues_settings;
        DROP FUNCTION comunitapp_guard_dues_settings();
        """);
}
