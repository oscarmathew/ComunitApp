using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261211120000_AssessmentAgreements")]
public sealed class AssessmentAgreements : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE assessment_agreements (
            community uuid NOT NULL, id uuid NOT NULL, rule uuid NOT NULL,
            meeting_date date NOT NULL, reference varchar(200) NOT NULL CHECK(length(trim(reference))>0),
            concept varchar(200) NOT NULL CHECK(length(trim(concept))>0), amount numeric(14,2) NOT NULL CHECK(amount>0),
            snapshot jsonb NOT NULL CHECK(jsonb_typeof(snapshot)='object'),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"), recorded_at timestamptz NOT NULL,
            PRIMARY KEY(community,id), FOREIGN KEY(community,rule) REFERENCES "AllocationRules"("CommunityId","Id")
        );
        CREATE INDEX assessment_agreements_by_date ON assessment_agreements(community,meeting_date DESC,id);
        CREATE FUNCTION comunitapp_preserve_assessment_agreement() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Assessment agreements are immutable' USING ERRCODE='23514'; END $$;
        CREATE TRIGGER protect_agreements BEFORE UPDATE OR DELETE ON assessment_agreements
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_assessment_agreement();
        """);
    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT 1 FROM assessment_agreements) THEN RAISE EXCEPTION 'Assessment agreements must be preserved'; END IF; END $$;
        DROP TABLE assessment_agreements;
        DROP FUNCTION comunitapp_preserve_assessment_agreement();
        """);
}
