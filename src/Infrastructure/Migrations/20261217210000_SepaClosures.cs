using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

[DbContext(typeof(CommunityDbContext))]
[Migration("20261217210000_SepaClosures")]
public sealed class SepaClosures : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE sepa_closures (
            community uuid NOT NULL, batch uuid NOT NULL, revision text NOT NULL CHECK(length(revision)=64),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community,batch,revision),
            FOREIGN KEY (community,batch) REFERENCES sepa_batches(community,id)
        );
        CREATE TRIGGER preserve_closures BEFORE UPDATE OR DELETE ON sepa_closures
            FOR EACH ROW EXECUTE FUNCTION comunitapp_preserve_audit_evidence();

        CREATE INDEX sepa_return_history ON bank_returns(community,allocation) INCLUDE (cancelled_at);
        -- Count cancelled returns too: undoing a return cannot silently restore a prior closure.
        CREATE VIEW sepa_closure_reviews AS
        WITH outcomes AS (
            SELECT l.community,l.batch,l.id,s.version AS bank_version,e.version AS order_version,
                v.allocation IS NOT NULL AS reversed, t.total,t.cancelled,
                CASE WHEN e.kind='Matched' THEN v.allocation IS NULL AND t.total=t.cancelled
                    WHEN e.kind IN ('Rejected','Cancelled') THEN l.released_at IS NOT NULL
                    WHEN e.kind='Returned' THEN l.released_at IS NOT NULL AND EXISTS (
                        SELECT FROM current_returns r JOIN return_recollections a
                        ON a.community=r.community AND a.bank_return=r.id
                        WHERE r.community=e.community AND r.id=e.bank_return)
                    ELSE false END AS resolved
            FROM sepa_batch_lines l
            JOIN sepa_batch_states s ON s.community=l.community AND s.batch=l.batch
            LEFT JOIN sepa_order_latest e ON e.community=l.community AND e.line=l.id
            LEFT JOIN payment_reversals v ON v.community=e.community AND v.allocation=e.allocation
            CROSS JOIN LATERAL (
                SELECT count(*) AS total,count(r.cancelled_at) AS cancelled FROM bank_returns r
                WHERE r.community=e.community AND r.allocation=e.allocation
            ) t
            WHERE s.state IN ('Uploaded','PendingApproval','Submitted')
        ), reviews AS (
            SELECT community,batch,bool_and(resolved) AS resolved,
                encode(sha256(convert_to(string_agg(concat_ws(':',id,bank_version,coalesce(order_version,0),
                    reversed,total,cancelled),',' ORDER BY id),'UTF8')),'hex') AS revision
            FROM outcomes GROUP BY community,batch
        )
        SELECT r.*,CASE
            WHEN r.resolved AND EXISTS (SELECT FROM sepa_closures c WHERE c.community=r.community AND c.batch=r.batch
                AND c.revision=r.revision) THEN 'Closed'
            WHEN EXISTS (SELECT FROM sepa_closures c WHERE c.community=r.community AND c.batch=r.batch) THEN 'Review'
            WHEN r.resolved THEN 'Ready' ELSE 'Open' END AS status
        FROM reviews r;
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN IF EXISTS(SELECT FROM sepa_closures) THEN
            RAISE EXCEPTION 'SEPA closure history must be preserved'; END IF; END $$;
        DROP VIEW sepa_closure_reviews;
        DROP INDEX sepa_return_history;
        DROP TABLE sepa_closures;
        """);
}
