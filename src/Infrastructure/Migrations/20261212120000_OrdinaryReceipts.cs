using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212120000_OrdinaryReceipts")]
public sealed class OrdinaryReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE ordinary_receipts (
            community uuid NOT NULL, batch uuid NOT NULL, property uuid NOT NULL,
            id uuid NOT NULL DEFAULT gen_random_uuid(), actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            issued_at timestamptz NOT NULL DEFAULT current_timestamp,
            PRIMARY KEY (community,id),
            UNIQUE (community,batch,property),
            FOREIGN KEY (community,batch,property) REFERENCES monthly_dues_properties(community,batch,property)
        );
        CREATE FUNCTION comunitapp_guard_ordinary_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='INSERT' THEN
                IF EXISTS (SELECT 1 FROM monthly_dues_properties WHERE community=NEW.community
                    AND batch=NEW.batch AND property=NEW.property AND ordinary + reserve > 0) THEN
                    RETURN NEW;
                END IF;
                RAISE EXCEPTION 'An ordinary receipt requires a positive consolidated due' USING ERRCODE='23514';
            END IF;
            RAISE EXCEPTION 'Ordinary receipts are immutable' USING ERRCODE='23514';
        END $$;
        CREATE TRIGGER protect_ordinary_receipts BEFORE INSERT OR UPDATE OR DELETE ON ordinary_receipts
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_ordinary_receipt();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM ordinary_receipts) THEN RAISE EXCEPTION 'Ordinary receipts must be preserved'; END IF; END $$;
        DROP TABLE ordinary_receipts;
        DROP FUNCTION comunitapp_guard_ordinary_receipt();
        """);
}
