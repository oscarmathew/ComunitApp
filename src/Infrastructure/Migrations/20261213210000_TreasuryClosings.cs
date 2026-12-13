using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261213210000_TreasuryClosings")]
public sealed class TreasuryClosings : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE treasury_closings (
            community uuid NOT NULL, account uuid NOT NULL,
            revision integer NOT NULL CHECK (revision > 0),
            closing_date date NOT NULL CHECK (isfinite(closing_date)),
            amount numeric NOT NULL CHECK (abs(amount) < 1e26 AND scale(amount) <= 2),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,account,revision),
            FOREIGN KEY (community,account) REFERENCES "BankAccounts"("CommunityId","Id")
        );
        CREATE TRIGGER preserve_treasury_closings BEFORE UPDATE OR DELETE ON treasury_closings
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_receipt();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM treasury_closings) THEN RAISE EXCEPTION 'Closings must be preserved'; END IF; END $$;
        DROP TABLE treasury_closings;
        """);
}
