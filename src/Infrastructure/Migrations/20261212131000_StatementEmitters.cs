using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261212131000_StatementEmitters")]
public sealed class StatementEmitters : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "StatementRows" ADD COLUMN "Emitter" varchar(200);
        ALTER TABLE statement_category_rules ADD COLUMN by_emitter bool NOT NULL DEFAULT false;
        DROP INDEX statement_category_rule_lookup;
        DROP INDEX statement_category_history_lookup;
        CREATE INDEX statement_category_rule_lookup ON statement_category_rules (community,by_emitter,concept_key,sequence DESC);
        CREATE INDEX statement_category_history_lookup ON "StatementRows"
            ("CommunityId", ("Emitter" IS NOT NULL), comunitapp_statement_concept_key(COALESCE("Emitter","Description")))
            WHERE "Status" IN ('Created','Linked');
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM "StatementRows" WHERE "Emitter" IS NOT NULL)
            THEN RAISE EXCEPTION 'Imported emitters must be preserved'; END IF; END $$;
        DROP INDEX statement_category_rule_lookup;
        DROP INDEX statement_category_history_lookup;
        ALTER TABLE "StatementRows" DROP COLUMN "Emitter";
        ALTER TABLE statement_category_rules DROP COLUMN by_emitter;
        CREATE INDEX statement_category_rule_lookup ON statement_category_rules (community,concept_key,sequence DESC);
        CREATE INDEX statement_category_history_lookup ON "StatementRows"
            ("CommunityId", comunitapp_statement_concept_key("Description")) WHERE "Status" IN ('Created','Linked');
        """);
}
