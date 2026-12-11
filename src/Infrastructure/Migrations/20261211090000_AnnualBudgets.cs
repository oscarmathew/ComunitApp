using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211090000_AnnualBudgets")]
public sealed class AnnualBudgets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE budget_entries (
            community uuid NOT NULL REFERENCES "Communities"("Id"), start_date date NOT NULL, end_date date NOT NULL,
            version integer NOT NULL CHECK (version > 0), approved boolean NOT NULL,
            reserve_rate numeric(9,6) CHECK (reserve_rate BETWEEN 0 AND 100),
            meeting_date date, effective_from date CHECK (effective_from BETWEEN start_date AND end_date), agreement varchar(500), reason varchar(1000),
            recorded_at timestamptz NOT NULL DEFAULT current_timestamp, actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            PRIMARY KEY (community,start_date,version),
            CHECK (end_date = (start_date + interval '1 year' - interval '1 day')::date),
            CHECK ((approved AND meeting_date IS NOT NULL AND effective_from IS NOT NULL AND agreement IS NOT NULL AND length(trim(agreement)) > 0)
                OR (NOT approved AND meeting_date IS NULL AND effective_from IS NULL AND agreement IS NULL AND reason IS NULL))
        );
        CREATE TABLE budget_lines (
            community uuid NOT NULL, start_date date NOT NULL, version integer NOT NULL,
            category uuid NOT NULL, name varchar(100) NOT NULL, amount numeric(28,2) NOT NULL CHECK (amount >= 0),
            PRIMARY KEY (community,start_date,version,category),
            FOREIGN KEY (community,start_date,version) REFERENCES budget_entries,
            FOREIGN KEY (community,category) REFERENCES "ExpenseCategories"("CommunityId","Id")
        );
        CREATE FUNCTION comunitapp_guard_budget_history() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='INSERT' THEN
                IF EXISTS (SELECT 1 FROM budget_entries WHERE community=NEW.community AND start_date=NEW.start_date
                    AND version=NEW.version AND xmin=pg_current_xact_id()::text::xid) THEN RETURN NEW; END IF;
            END IF;
            RAISE EXCEPTION 'Budget history is immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER protect_budget_entries BEFORE UPDATE OR DELETE ON budget_entries FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_budget_history();
        CREATE TRIGGER protect_budget_lines BEFORE INSERT OR UPDATE OR DELETE ON budget_lines FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_budget_history();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM budget_entries) THEN RAISE EXCEPTION 'Budget history must be preserved'; END IF; END $$;
        DROP TABLE budget_lines, budget_entries;
        DROP FUNCTION comunitapp_guard_budget_history();
        """);
}
