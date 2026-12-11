using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211170000_ReservePersonNames")]
public sealed class ReservePersonNames : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        LOCK TABLE "People" IN SHARE ROW EXCLUSIVE MODE;
        CREATE TABLE person_name_claims (
            community uuid NOT NULL,
            name text NOT NULL,
            people bigint NOT NULL CHECK (people >= 0),
            CONSTRAINT person_name_claims_pkey PRIMARY KEY (community, name)
        );
        INSERT INTO person_name_claims (community, name, people)
        SELECT "CommunityId", lower(btrim("Name")), count(*)
        FROM "People"
        GROUP BY "CommunityId", lower(btrim("Name"));

        CREATE FUNCTION comunitapp_claim_person_name() RETURNS trigger LANGUAGE plpgsql AS $$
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
                INSERT INTO person_name_claims (community, name, people)
                VALUES (NEW."CommunityId", new_name, 1);
            END IF;

            IF TG_OP <> 'INSERT' THEN
                UPDATE person_name_claims SET people = people - 1
                WHERE community = OLD."CommunityId" AND name = old_name;
                DELETE FROM person_name_claims
                WHERE community = OLD."CommunityId" AND name = old_name AND people = 0;
            END IF;
            RETURN NULL;
        END $$;

        CREATE TRIGGER claim_person_name
        AFTER INSERT OR UPDATE OF "Name", "CommunityId" OR DELETE ON "People"
        FOR EACH ROW EXECUTE FUNCTION comunitapp_claim_person_name();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TRIGGER claim_person_name ON "People";
        DROP FUNCTION comunitapp_claim_person_name();
        DROP TABLE person_name_claims;
        """);
}
