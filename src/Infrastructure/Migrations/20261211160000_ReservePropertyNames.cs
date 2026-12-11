using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211160000_ReservePropertyNames")]
public sealed class ReservePropertyNames : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        LOCK TABLE "Properties" IN SHARE ROW EXCLUSIVE MODE;
        CREATE TABLE property_name_claims (
            community uuid NOT NULL,
            name text NOT NULL,
            properties bigint NOT NULL CHECK (properties >= 0),
            CONSTRAINT property_name_claims_pkey PRIMARY KEY (community, name)
        );
        INSERT INTO property_name_claims (community, name, properties)
        SELECT "CommunityId", lower(btrim("Name")), count(*)
        FROM "Properties"
        GROUP BY "CommunityId", lower(btrim("Name"));

        CREATE FUNCTION comunitapp_claim_property_name() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            old_name text;
            new_name text;
        BEGIN
            IF TG_OP <> 'INSERT' THEN old_name := lower(btrim(OLD."Name")); END IF;
            IF TG_OP <> 'DELETE' THEN new_name := lower(btrim(NEW."Name")); END IF;
            IF TG_OP = 'UPDATE' AND OLD."CommunityId" = NEW."CommunityId" AND old_name = new_name THEN
                RETURN NULL;
            END IF;

            IF TG_OP <> 'DELETE' THEN
                INSERT INTO property_name_claims (community, name, properties)
                VALUES (NEW."CommunityId", new_name, 1);
            END IF;

            IF TG_OP <> 'INSERT' THEN
                UPDATE property_name_claims SET properties = properties - 1
                WHERE community = OLD."CommunityId" AND name = old_name;
                DELETE FROM property_name_claims
                WHERE community = OLD."CommunityId" AND name = old_name AND properties = 0;
            END IF;
            RETURN NULL;
        END $$;

        CREATE TRIGGER claim_property_name
        AFTER INSERT OR UPDATE OF "Name", "CommunityId" OR DELETE ON "Properties"
        FOR EACH ROW EXECUTE FUNCTION comunitapp_claim_property_name();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TRIGGER claim_property_name ON "Properties";
        DROP FUNCTION comunitapp_claim_property_name();
        DROP TABLE property_name_claims;
        """);
}
