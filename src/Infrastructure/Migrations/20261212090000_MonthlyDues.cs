using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212090000_MonthlyDues")]
public sealed class MonthlyDuesMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE monthly_dues (
            community uuid NOT NULL, id uuid NOT NULL, start_date date NOT NULL,
            version integer NOT NULL, setting_revision integer NOT NULL,
            period integer NOT NULL CHECK (period BETWEEN 0 AND 11),
            due_date date NOT NULL, request_hash varchar(64) NOT NULL,
            collection_name varchar(100) NOT NULL, reserve_name varchar(100),
            recorded_at timestamptz NOT NULL DEFAULT current_timestamp,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            PRIMARY KEY (community,id), UNIQUE (community,start_date,period),
            FOREIGN KEY (community,start_date,version,setting_revision) REFERENCES dues_settings,
            CHECK (due_date >= (start_date + make_interval(months => period))::date AND
                due_date < LEAST((start_date + make_interval(months => period+1))::date,
                    (start_date + interval '1 year')::date))
        );
        CREATE UNIQUE INDEX monthly_dues_calendar_month ON monthly_dues
            (community, (EXTRACT(YEAR FROM due_date)), (EXTRACT(MONTH FROM due_date)));
        CREATE TABLE monthly_dues_properties (
            community uuid NOT NULL, batch uuid NOT NULL, property uuid NOT NULL, property_name varchar(100) NOT NULL,
            ordinary numeric(14,2) NOT NULL CHECK (ordinary >= 0),
            reserve numeric(14,2) NOT NULL CHECK (reserve >= 0),
            ownership uuid, payer_name varchar(200),
            PRIMARY KEY (community,batch,property),
            FOREIGN KEY (community,batch) REFERENCES monthly_dues,
            FOREIGN KEY (community,property) REFERENCES "Properties"("CommunityId","Id"),
            FOREIGN KEY (community,property,ownership) REFERENCES "Ownerships"("CommunityId","PropertyId","Id"),
            CHECK ((ordinary + reserve > 0 AND ownership IS NOT NULL AND payer_name IS NOT NULL)
                OR (ordinary + reserve = 0 AND ownership IS NULL AND payer_name IS NULL))
        );
        CREATE FUNCTION comunitapp_guard_monthly_due() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='INSERT' THEN
                IF EXISTS (SELECT 1 FROM monthly_dues WHERE community=NEW.community AND id=NEW.batch
                    AND xmin=pg_current_xact_id()::text::xid) THEN RETURN NEW; END IF;
            END IF;
            RAISE EXCEPTION 'Consolidated monthly dues are immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER protect_monthly_dues BEFORE UPDATE OR DELETE ON monthly_dues
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_monthly_due();
        CREATE TRIGGER protect_monthly_due_properties BEFORE INSERT OR UPDATE OR DELETE ON monthly_dues_properties
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_monthly_due();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM monthly_dues) THEN RAISE EXCEPTION 'Monthly dues must be preserved'; END IF; END $$;
        DROP TABLE monthly_dues_properties, monthly_dues;
        DROP FUNCTION comunitapp_guard_monthly_due();
        """);
}
