using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ComunitApp.Infrastructure.Migrations;

// A1 regularisation: an ordinary quota keeps the collection account of the dues settings it was issued with.
// An administrator can move a still unpaid quota to another account with a reason. The original account stays in
// original_issued_receipts and every move is appended here; issued_receipts exposes the latest one.
[DbContext(typeof(CommunityDbContext))]
[Migration("20261218120000_OrdinaryReceiptAccounts")]
public sealed class OrdinaryReceiptAccounts : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE ordinary_receipt_accounts (
            community uuid NOT NULL, property uuid NOT NULL, receipt uuid NOT NULL,
            version integer NOT NULL CHECK (version >= 1), request_id uuid NOT NULL,
            account uuid NOT NULL, previous_account uuid NOT NULL CHECK (previous_account <> account),
            reason varchar(1000) NOT NULL CHECK (btrim(reason) <> ''),
            actor uuid NOT NULL REFERENCES "AspNetUsers"("Id"),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (community, receipt, version),
            UNIQUE (community, request_id),
            FOREIGN KEY (community, property, receipt) REFERENCES ordinary_receipts(community, property, id),
            FOREIGN KEY (community, account) REFERENCES "BankAccounts"("CommunityId", "Id"),
            FOREIGN KEY (community, previous_account) REFERENCES "BankAccounts"("CommunityId", "Id")
        );
        CREATE INDEX ix_ordinary_receipt_accounts_actor ON ordinary_receipt_accounts (actor);

        CREATE VIEW ordinary_receipt_current_accounts AS
            SELECT DISTINCT ON (community, receipt) community, property, receipt, version, account
            FROM ordinary_receipt_accounts ORDER BY community, receipt, version DESC;

        -- A correlated lookup on the primary key keeps the plans of the receipt_balances consumers unchanged.
        CREATE OR REPLACE VIEW issued_receipts AS
            SELECT r.community,r.property,r.id,coalesce(s.version,r.version) AS version,r.kind,
                r.property_name,coalesce(s.payer_name,r.payer_name) AS payer_name,
                r.due_date,r.amount,r.reference,
                CASE WHEN r.kind='Ordinary' THEN coalesce((SELECT a.account FROM ordinary_receipt_accounts a
                    WHERE a.community=r.community AND a.receipt=r.id ORDER BY a.version DESC LIMIT 1), r.account)
                ELSE r.account END AS account
            FROM original_issued_receipts r LEFT JOIN ordinary_receipt_state s
                ON r.kind='Ordinary' AND s.community=r.community AND s.id=r.id AND s.property=r.property
            WHERE s.cancelled IS NOT TRUE;

        -- The service checks the same rules under the community locks; this guard keeps them for any other writer.
        CREATE FUNCTION comunitapp_guard_receipt_account() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP <> 'INSERT' THEN
                RAISE EXCEPTION 'Receipt account history must be preserved' USING ERRCODE = 'check_violation';
            END IF;
            INSERT INTO financial_year_fences(community) VALUES (NEW.community) ON CONFLICT DO NOTHING;
            PERFORM 1 FROM financial_year_fences WHERE community = NEW.community FOR SHARE;
            IF EXISTS (SELECT 1 FROM financial_year_closures f JOIN ordinary_receipts o ON o.community = f.community
                    JOIN monthly_dues m ON m.community = o.community AND m.id = o.batch
                    WHERE f.community = NEW.community AND o.id = NEW.receipt
                        AND m.due_date BETWEEN f.start_date AND f.end_date) THEN
                RAISE EXCEPTION 'Financial year closed' USING ERRCODE = 'P4701';
            END IF;
            IF NEW.version <> coalesce((SELECT max(version) FROM ordinary_receipt_accounts
                    WHERE community = NEW.community AND receipt = NEW.receipt), 0) + 1 THEN
                RAISE EXCEPTION 'Receipt account versions must be consecutive' USING ERRCODE = 'check_violation';
            END IF;
            -- Cancelled receipts are not in issued_receipts, so they cannot be moved either.
            IF NEW.previous_account IS DISTINCT FROM (SELECT account FROM issued_receipts
                    WHERE community = NEW.community AND kind = 'Ordinary' AND property = NEW.property AND id = NEW.receipt) THEN
                RAISE EXCEPTION 'The previous account must be the current one' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (SELECT 1 FROM sepa_batch_lines WHERE community = NEW.community AND ordinary = NEW.receipt
                    AND released_at IS NULL) THEN
                RAISE EXCEPTION 'The receipt is reserved by a SEPA batch' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (SELECT 1 FROM active_payments WHERE community = NEW.community AND ordinary = NEW.receipt) THEN
                RAISE EXCEPTION 'The receipt has payments' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER guard_receipt_account BEFORE INSERT OR UPDATE OR DELETE ON ordinary_receipt_accounts
            FOR EACH ROW EXECUTE FUNCTION comunitapp_guard_receipt_account();
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM ordinary_receipt_accounts) THEN
                RAISE EXCEPTION 'Receipt account history must be preserved';
            END IF;
        END $$;
        CREATE OR REPLACE VIEW issued_receipts AS
            SELECT r.community,r.property,r.id,coalesce(s.version,r.version) AS version,r.kind,
                r.property_name,coalesce(s.payer_name,r.payer_name) AS payer_name,
                r.due_date,r.amount,r.reference,r.account
            FROM original_issued_receipts r LEFT JOIN ordinary_receipt_state s
                ON r.kind='Ordinary' AND s.community=r.community AND s.id=r.id AND s.property=r.property
            WHERE s.cancelled IS NOT TRUE;
        DROP VIEW ordinary_receipt_current_accounts;
        DROP TABLE ordinary_receipt_accounts;
        DROP FUNCTION comunitapp_guard_receipt_account();
        """);
}
