using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212130000_StatementCategoryRules")]
public sealed class StatementCategoryRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION comunitapp_statement_concept_key(description text) RETURNS bytea
            LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
            SELECT sha256(convert_to(upper(btrim(regexp_replace(description, '[[:space:]]+', ' ', 'g'))), 'UTF8'))
            $$;

        CREATE TABLE statement_category_rules (
            community uuid NOT NULL, source_row uuid NOT NULL, concept_key bytea NOT NULL,
            sequence bigint GENERATED ALWAYS AS IDENTITY, category uuid NOT NULL,
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL,
            PRIMARY KEY (community,source_row),
            FOREIGN KEY (community,source_row) REFERENCES "StatementRows"("CommunityId","Id"),
            FOREIGN KEY (community,category) REFERENCES "ExpenseCategories"("CommunityId","Id")
        );
        CREATE INDEX statement_category_rule_lookup ON statement_category_rules (community,concept_key,sequence DESC);
        CREATE INDEX statement_category_history_lookup ON "StatementRows"
            ("CommunityId", comunitapp_statement_concept_key("Description")) WHERE "Status" IN ('Created','Linked');

        CREATE FUNCTION comunitapp_preserve_statement_category_rules() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Statement category rule history is immutable' USING ERRCODE='23514'; END $$;
        CREATE TRIGGER protect_statement_category_rules BEFORE UPDATE OR DELETE ON statement_category_rules
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_statement_category_rules();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM statement_category_rules) THEN RAISE EXCEPTION 'Statement category rules must be preserved'; END IF; END $$;
        DROP INDEX statement_category_history_lookup;
        DROP TABLE statement_category_rules;
        DROP FUNCTION comunitapp_preserve_statement_category_rules();
        DROP FUNCTION comunitapp_statement_concept_key(text);
        """);
}
