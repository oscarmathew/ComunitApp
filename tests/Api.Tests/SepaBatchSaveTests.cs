using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Json;
using System.Numerics;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static ComunitApp.Api.Tests.SepaBatchSchemaTests;

namespace ComunitApp.Api.Tests;

public sealed class SepaBatchSaveTests
{
    private const string Creditor = "ES37000A00000000";
    private static readonly DateTimeOffset Today = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly SepaBatchQuery Query = new(Creditor, Start, new(2027, 2, 28), new(2027, 3, 10));

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<SepaBatchPreview> PreviewAsync(ContractDatabase fixture, Scope scope)
    {
        await using var db = fixture.Context();
        var outcome = await new SepaBatchPreviewRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, Query, default);
        Assert.Null(outcome.Error);
        return outcome.Value!;
    }

    private static SepaBatchInput Input(SepaBatchPreview preview, Guid? request = null, params SepaBatchRow[] rows) =>
        new(request ?? Guid.NewGuid(), Creditor, Query.From, Query.To, Query.CollectionDate, preview.ProfileVersion ?? 0,
            (rows.Length == 0 ? preview.Items : rows).Select(r =>
                new SepaBatchItemInput(r.Id, r.Property, r.Kind, r.Version, r.MandateId ?? Guid.Empty, r.Amount, r.PayerName)).ToArray());

    private static async Task<Outcome<SepaBatchDetail>> SaveAsync(ContractDatabase fixture, Scope scope, SepaBatchInput input,
        DateTimeOffset? now = null)
    {
        await using var db = fixture.Context();
        return await new SepaBatchRepository(db, new At(now ?? Today)).SaveAsync(scope.Community, scope.Admin, input, default);
    }

    private static async Task<Outcome<SepaBatchDetail>> CancelAsync(ContractDatabase fixture, Scope scope, Guid batch,
        int version, string reason)
    {
        await using var db = fixture.Context();
        return await new SepaBatchRepository(db, new At(Today)).CancelAsync(scope.Community, scope.Admin, batch, version, reason, default);
    }

    private static Task<long> CountAsync(NpgsqlConnection connection, string table, Guid community) =>
        ScalarAsync<long>(connection, $"SELECT count(*) FROM {table} WHERE community=$1", community);

    private static async Task<(long Batches, long Events, long Lines, long Released)> CountAllAsync(
        NpgsqlConnection connection, Guid community) =>
        (await CountAsync(connection, "sepa_batches", community), await CountAsync(connection, "sepa_batch_events", community),
            await CountAsync(connection, "sepa_batch_lines", community), await ScalarAsync<long>(connection,
                "SELECT count(*) FROM sepa_batch_lines WHERE community=$1 AND released_at IS NOT NULL", community));

    private static async Task<SepaBatchDetail> DetailAsync(ContractDatabase fixture, Scope scope, Guid batch)
    {
        await using var db = fixture.Context();
        return (await new SepaBatchRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, batch, default)).Value!;
    }

    internal static Task SetAdministratorAsync(NpgsqlConnection connection, Scope scope, bool value) =>
        ExecuteAsync(connection, """
            UPDATE "CommunityMemberships" SET "IsAdministrator"=$3 WHERE "CommunityId"=$1 AND "UserId"=$2
            """, scope.Community, scope.Admin, value);

    // Holds a revocation under the community access lock, as the permission repositories do,
    // and commits it only once the SEPA write is waiting behind that lock (or has already finished).
    internal static async Task<T> RevokeWhileWritingAsync<T>(ContractDatabase fixture, Scope scope, Func<Task<T>> write)
    {
        await using var revoker = await OpenAsync(fixture);
        await using var observer = await OpenAsync(fixture);
        await using var tx = await revoker.BeginTransactionAsync();
        await ExecuteAsync(revoker, "SELECT pg_advisory_xact_lock(hashtext($1))", "community-access:" + scope.Community);
        await SetAdministratorAsync(revoker, scope, false);
        var pending = write();
        for (var attempt = 0; attempt < 200 && !pending.IsCompleted; attempt++)
        {
            if (await ScalarAsync<long>(observer, """
                SELECT count(*) FROM pg_locks l JOIN pg_database d ON d.oid=l.database
                WHERE l.locktype='advisory' AND NOT l.granted AND d.datname=current_database()
                """) > 0) break;
            await Task.Delay(50);
        }
        await tx.CommitAsync();
        return await pending;
    }

    // A1: an ordinary quota issued for account A can only be reconciled against A, so a profile on B must not collect it.
    [PostgresFact]
    public async Task QuotasIssuedForAnotherAccountAreBlockedPerLineWhileAssessmentsWithoutAccountStayReady()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var same = await PreviewAsync(fixture, scope);
        Assert.All(same.Items, r => Assert.Null(r.Blocker));

        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT p."CommunityId",2,a."Id",p."CreditorName",p."CreditorIdentifier",p."ProtectedIban",p."IbanEnding",p."CreatedBy",now()
            FROM "SepaCreditorProfiles" p JOIN "BankAccounts" a ON a."CommunityId"=p."CommunityId" AND a."Name"='Reserva'
            WHERE p."CommunityId"=$1 AND p."Version"=1
            """, scope.Community);
        var moved = await PreviewAsync(fixture, scope);
        Assert.Equal(2, moved.ProfileVersion);
        var quota = moved.Items.Single(r => r.Id == scope.Ordinary);
        var assessment = moved.Items.Single(r => r.Id == scope.Assessment);
        Assert.Equal("account", quota.Blocker);
        Assert.Null(assessment.Blocker);
        Assert.Equal((1, 1), (moved.ReadyCount, moved.BlockedCount));

        var before = await CountAllAsync(connection, scope.Community);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(moved, null, quota, assessment))).Error);
        Assert.Equal(before, await CountAllAsync(connection, scope.Community));
        var saved = await SaveAsync(fixture, scope, Input(moved, null, assessment));
        Assert.Null(saved.Error);
        var line = Assert.Single(saved.Value!.Items);
        Assert.Null(line.Issue);
        Assert.False(line.Changed);

        // A batch saved before this rule existed keeps its history, but the mismatched line blocks generation and download.
        var legacy = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ($1,$2,$3,$4,2,$5,$6,$7,$8)
            """, scope.Community, legacy, Guid.NewGuid(), new byte[32], Query.From, Query.To, Query.CollectionDate, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor) VALUES ($1,$2,1,'Created',$3)
            """, scope.Community, legacy, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_lines (community,id,batch,property,ordinary,receipt_version,payer_name,mandate,amount)
            VALUES ($1,gen_random_uuid(),$2,$3,$4,1,$5,$6,$7)
            """, scope.Community, legacy, scope.Property, scope.Ordinary, quota.PayerName, scope.Mandate,
            decimal.Parse(quota.Amount, CultureInfo.InvariantCulture));
        var flagged = Assert.Single((await DetailAsync(fixture, scope, legacy)).Items);
        Assert.Equal("account", flagged.Issue);
        Assert.True(flagged.Changed);
        Assert.False(flagged.Released);
    }

    [PostgresFact]
    public async Task SavedDraftReservesTheReviewedReceiptsUntilItIsCancelled()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        Assert.Equal((2, 0, 1), (review.ReadyCount, review.BlockedCount, review.ProfileVersion));

        var input = Input(review);
        var saved = await SaveAsync(fixture, scope, input);
        Assert.Null(saved.Error);
        var batch = saved.Value!;
        Assert.Equal(("Draft", 1, 1, 2, review.Total), (batch.State, batch.Version, batch.ProfileVersion, batch.ItemCount, batch.Total));
        Assert.Equal(("Comunitat fictícia", Creditor, "Cobrament", "•••• 9033"),
            (batch.CreditorName, batch.CreditorIdentifier, batch.BankAccountName, batch.MaskedIban));
        Assert.Equal(review.Items.Select(r => (r.Id, r.Kind, r.Amount, r.PayerName)).OrderBy(r => r.Id),
            batch.Items.Select(l => (l.Id, l.Kind, l.Amount, l.PayerName)).OrderBy(l => l.Id));
        Assert.All(batch.Items, line => Assert.False(line.Released || line.Changed));

        // A lost response is recovered with the same key and content, even once the collection day has passed.
        var retry = await SaveAsync(fixture, scope, input, now: Today.AddDays(30));
        Assert.Equal(batch.Id, retry.Value!.Id);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, input with { Items = input.Items!.Take(1).ToArray() })).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, input with { RequestId = Guid.NewGuid() })).Error);

        // Saving only reserves: the pending balance stays as it was.
        var reserved = await PreviewAsync(fixture, scope);
        Assert.Equal((0, 2), (reserved.ReadyCount, reserved.BlockedCount));
        Assert.All(reserved.Items, row => Assert.Equal(("reserved", batch.Id), (row.Blocker, row.ReservedBatch)));
        Assert.Equal(review.Items.Select(r => r.Amount), reserved.Items.Select(r => r.Amount));

        await using (var db = fixture.Context())
        {
            var list = (await new SepaBatchRepository(db, new At(Today)).ListAsync(scope.Community, scope.Admin, default)).Value!;
            Assert.Equal((batch.Id, "Draft", 2, review.Total), (list.Single().Id, list.Single().State, list.Single().ItemCount, list.Single().Total));
            var other = await SeedAsync(fixture);
            var repository = new SepaBatchRepository(db, new At(Today));
            Assert.Equal(Failure.NotFound, (await repository.ReadAsync(other.Community, other.Admin, batch.Id, default)).Error);
            Assert.Equal(Failure.NotFound, (await repository.ReadAsync(scope.Community, other.Admin, batch.Id, default)).Error);
            Assert.Empty((await repository.ListAsync(scope.Community, other.Admin, default)).Value!);
            Assert.Equal(Failure.NotFound,
                (await repository.CancelAsync(other.Community, other.Admin, batch.Id, 1, "Aliè", default)).Error);
        }

        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 2, "Versió inventada")).Error);
        var cancelled = (await CancelAsync(fixture, scope, batch.Id, 1, "Dates equivocades")).Value!;
        Assert.Equal(("Cancelled", 2, "Dates equivocades"), (cancelled.State, cancelled.Version, cancelled.CancellationReason));
        Assert.All(cancelled.Items, line => Assert.Equal((true, false), (line.Released, line.Changed)));
        Assert.Equal(cancelled.CancelledAt, (await CancelAsync(fixture, scope, batch.Id, 1, "Dates equivocades")).Value!.CancelledAt);
        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 1, "Un altre motiu")).Error);
        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 2, "Dates equivocades")).Error);

        // Released receipts are ready again; an unticked receipt simply stays out of the next draft.
        var again = await PreviewAsync(fixture, scope);
        Assert.Equal((2, 0), (again.ReadyCount, again.BlockedCount));
        var stale = again.Items[0] with { Amount = "1.00" };
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, stale))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { Version = 2 }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { PayerName = "Una altra persona" }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { MandateId = Guid.NewGuid() }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { Id = Guid.NewGuid() }))).Error);
        var partial = (await SaveAsync(fixture, scope, Input(again, null, again.Items[0]))).Value!;
        Assert.Equal(again.Items[0].Id, Assert.Single(partial.Items).Id);
        var remaining = await PreviewAsync(fixture, scope);
        Assert.Equal(("reserved", partial.Id), (remaining.Items[0].Blocker, remaining.Items[0].ReservedBatch));
        Assert.Equal((null, null), (remaining.Items[1].Blocker, remaining.Items[1].ReservedBatch));

        // A newer creditor profile makes the earlier review stale.
        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT "CommunityId",2,"BankAccountId",'Nom nou',"CreditorIdentifier","ProtectedIban","IbanEnding","CreatedBy",now()
            FROM "SepaCreditorProfiles" WHERE "CommunityId"=$1 AND "Version"=1
            """, scope.Community);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(remaining, null, remaining.Items[1]))).Error);
        var renewed = await PreviewAsync(fixture, scope);
        var second = (await SaveAsync(fixture, scope, Input(renewed, null, renewed.Items[1]))).Value!;
        Assert.Equal((2, "Nom nou"), (second.ProfileVersion, second.CreditorName));
        Assert.Equal("Comunitat fictícia", (await CancelAsync(fixture, scope, partial.Id, 1, "Revisió")).Value!.CreditorName);
    }

    [PostgresFact]
    public async Task ConcurrentSavesOfTheSameReceiptsKeepASingleDraft()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);

        var results = await Task.WhenAll(SaveAsync(fixture, scope, Input(review)), SaveAsync(fixture, scope, Input(review)));
        Assert.Single(results, result => result.Error is null);
        Assert.Single(results, result => result.Error == Failure.Conflict);
        await using var connection = await OpenAsync(fixture);
        Assert.Equal((1L, 1L, 2L), (await CountAsync(connection, "sepa_batches", scope.Community),
            await CountAsync(connection, "sepa_batch_events", scope.Community),
            await CountAsync(connection, "sepa_batch_lines", scope.Community)));
    }

    [PostgresFact]
    public async Task AFailedSaveLeavesNothingAndARevokedMandateInvalidatesTheReview()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        await using var connection = await OpenAsync(fixture);

        await ExecuteAsync(connection, """
            CREATE FUNCTION fail_sepa_lines() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Simulated failure'; END $$;
            CREATE TRIGGER fail_sepa_lines BEFORE INSERT ON sepa_batch_lines FOR EACH ROW EXECUTE FUNCTION fail_sepa_lines();
            """);
        await Assert.ThrowsAsync<PostgresException>(() => SaveAsync(fixture, scope, Input(review)));
        Assert.Equal((0L, 0L, 0L), (await CountAsync(connection, "sepa_batches", scope.Community),
            await CountAsync(connection, "sepa_batch_events", scope.Community),
            await CountAsync(connection, "sepa_batch_lines", scope.Community)));
        await ExecuteAsync(connection, "DROP TRIGGER fail_sepa_lines ON sepa_batch_lines; DROP FUNCTION fail_sepa_lines();");

        var ordinary = review.Items.Single(r => r.Kind == SepaBatchService.Ordinary);
        var assessment = review.Items.Single(r => r.Kind == SepaBatchService.Assessment);
        var saved = (await SaveAsync(fixture, scope, Input(review, null, ordinary))).Value!;
        await ExecuteAsync(connection, """
            UPDATE "SepaMandates" SET "RevokedBy"=$2, "RevokedAt"=now(), "RevocationReason"='Baixa fictícia'
            WHERE "CommunityId"=$1 AND "Id"=$3
            """, scope.Community, scope.Admin, scope.Mandate);

        // The draft keeps its line but flags it, and the earlier review can no longer be saved.
        await using (var db = fixture.Context())
        {
            var detail = (await new SepaBatchRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, saved.Id, default)).Value!;
            Assert.Equal((false, true), (Assert.Single(detail.Items).Released, detail.Items[0].Changed));
        }
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(review, null, assessment))).Error);
        Assert.Equal("missing", (await PreviewAsync(fixture, scope)).Items.Single(r => r.Kind == SepaBatchService.Assessment).Blocker);
    }

    [PostgresFact]
    public async Task ARevocationHoldingTheAccessLockStopsAPendingSaveOrCancellation()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        var ordinary = review.Items.Single(r => r.Kind == SepaBatchService.Ordinary);
        var assessment = review.Items.Single(r => r.Kind == SepaBatchService.Assessment);
        var saved = (await SaveAsync(fixture, scope, Input(review, null, ordinary))).Value!;
        await using var connection = await OpenAsync(fixture);

        Assert.Equal(Failure.NotFound, (await RevokeWhileWritingAsync(fixture, scope,
            () => CancelAsync(fixture, scope, saved.Id, 1, "Sense permís"))).Error);
        Assert.Equal((1L, 1L, 1L, 0L), await CountAllAsync(connection, scope.Community));

        await SetAdministratorAsync(connection, scope, true);
        Assert.Equal(Failure.NotFound, (await RevokeWhileWritingAsync(fixture, scope,
            () => SaveAsync(fixture, scope, Input(review, null, assessment)))).Error);
        Assert.Equal((1L, 1L, 1L, 0L), await CountAllAsync(connection, scope.Community));
    }

    [PostgresFact]
    public async Task AWriteThatEndsWithoutPermissionIsRolledBack()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        await using var connection = await OpenAsync(fixture);

        // Losing the permission inside the same transaction stands for any final check that fails after the inserts.
        await ExecuteAsync(connection, $$"""
            CREATE FUNCTION revoke_sepa_admin() RETURNS trigger LANGUAGE plpgsql AS $f$
            BEGIN UPDATE "CommunityMemberships" SET "IsAdministrator"=false WHERE "UserId"='{{scope.Admin}}'; RETURN NULL; END $f$;
            CREATE TRIGGER revoke_sepa_admin AFTER INSERT ON sepa_batch_lines
                FOR EACH STATEMENT EXECUTE FUNCTION revoke_sepa_admin();
            """);
        Assert.Equal(Failure.NotFound, (await SaveAsync(fixture, scope, Input(review))).Error);
        Assert.Equal((0L, 0L, 0L, 0L), await CountAllAsync(connection, scope.Community));
        Assert.True(await ScalarAsync<bool>(connection, "SELECT comunitapp_can_administer($1,$2)", scope.Community, scope.Admin));

        await ExecuteAsync(connection, "DROP TRIGGER revoke_sepa_admin ON sepa_batch_lines");
        var saved = (await SaveAsync(fixture, scope, Input(review))).Value!;
        await ExecuteAsync(connection, """
            CREATE TRIGGER revoke_sepa_admin AFTER INSERT ON sepa_batch_events
                FOR EACH STATEMENT EXECUTE FUNCTION revoke_sepa_admin();
            """);
        Assert.Equal(Failure.NotFound, (await CancelAsync(fixture, scope, saved.Id, 1, "Sense permís")).Error);
        Assert.Equal((1L, 1L, 2L, 0L), await CountAllAsync(connection, scope.Community));
        Assert.True(await ScalarAsync<bool>(connection, "SELECT comunitapp_can_administer($1,$2)", scope.Community, scope.Admin));
    }

    [PostgresFact]
    public async Task DraftDetailFlagsASecondMandateAPendingReturnAndANewCreditorProfile()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var saved = (await SaveAsync(fixture, scope, Input(await PreviewAsync(fixture, scope)))).Value!;
        await using var connection = await OpenAsync(fixture);
        bool[] Changed(SepaBatchDetail detail) =>
            detail.Items.OrderBy(l => l.Kind).Select(l => l.Changed).ToArray(); // Assessment, Ordinary
        var detail = await DetailAsync(fixture, scope, saved.Id);
        Assert.Equal(new[] {false, false}, Changed(detail));
        Assert.False(detail.ProfileChanged);

        // A second active mandate for the payer makes the reserved one ambiguous until it is revoked.
        var second = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO "SepaMandates" ("CommunityId","Id","PersonId","CreditorIdentifier","Reference","SignedOn",
                "ProtectedIban","IbanEnding","EvidenceReference","CreatedBy","CreatedAt")
            SELECT "CommunityId",$3,"PersonId","CreditorIdentifier",'M-SEGON',"SignedOn","ProtectedIban",'9044',
                "EvidenceReference","CreatedBy",now()
            FROM "SepaMandates" WHERE "CommunityId"=$1 AND "Id"=$2
            """, scope.Community, scope.Mandate, second);
        Assert.Equal(new[] {true, true}, Changed(await DetailAsync(fixture, scope, saved.Id)));
        await ExecuteAsync(connection, """
            UPDATE "SepaMandates" SET "RevokedBy"=$2, "RevokedAt"=now(), "RevocationReason"='Duplicat fictici'
            WHERE "CommunityId"=$1 AND "Id"=$3
            """, scope.Community, scope.Admin, second);
        Assert.Equal(new[] {false, false}, Changed(await DetailAsync(fixture, scope, saved.Id)));

        // A return awaiting review keeps the line flagged even once the balance is back to the reserved amount.
        await using (var db = fixture.Context())
        {
            var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
            var collections = new CollectionRepository(db);
            var credit = await CollectionFixtures.ImportAsync(db, bank, "100.00", "Cobrament derrama");
            Assert.Null((await collections.AllocateAsync(credit, scope.Admin, new(Guid.NewGuid(), 0,
                [new(scope.Assessment, scope.Property, SepaBatchService.Assessment, 1, "100.00", "100.00")]), default)).Error);
            Assert.Equal(new[] {true, false}, Changed(await DetailAsync(fixture, scope, saved.Id)));

            var settlement = Assert.Single((await collections.CandidatesAsync(credit, scope.Admin, new(), default)).Value!.History).Id;
            var debit = await CollectionFixtures.ImportAsync(db, bank, "-100.00", "Retorn");
            Assert.Null((await new BankReturnRepository(db, new At(Today)).RegisterAsync(
                new DebitKey(scope.Community, debit.Batch, debit.Row), scope.Admin,
                new ReturnInput(Guid.NewGuid(), settlement, "Rebut retornat", null, false), default)).Error);
            Assert.Equal("100.00", await ScalarAsync<string>(connection,
                "SELECT remaining::text FROM receipt_balances WHERE community=$1 AND id=$2", scope.Community, scope.Assessment));
            Assert.Equal(new[] {true, false}, Changed(await DetailAsync(fixture, scope, saved.Id)));

            var bankReturn = await db.Database.SqlQuery<Guid>(
                $"SELECT id AS \"Value\" FROM current_returns WHERE community={scope.Community}").SingleAsync();
            Assert.Null((await new ReturnRecollectionRepository(db).RecordAsync(
                scope.Community, scope.Admin, bankReturn, "El banc confirma el compte", default)).Error);
            Assert.Equal(new[] {false, false}, Changed(await DetailAsync(fixture, scope, saved.Id)));
        }

        // A newer creditor profile invalidates the reviewed account and creditor data, but not the lines.
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT "CommunityId",2,"BankAccountId",'Nom nou',"CreditorIdentifier","ProtectedIban","IbanEnding","CreatedBy",now()
            FROM "SepaCreditorProfiles" WHERE "CommunityId"=$1 AND "Version"=1
            """, scope.Community);
        detail = await DetailAsync(fixture, scope, saved.Id);
        Assert.Equal(new[] {false, false}, Changed(detail));
        Assert.Equal((true, "Comunitat fictícia"), (detail.ProfileChanged, detail.CreditorName));
        var cancelled = (await CancelAsync(fixture, scope, saved.Id, 1, "Perfil nou")).Value!;
        Assert.Equal(new[] {false, false}, Changed(cancelled));
        Assert.False(cancelled.ProfileChanged);
    }

    [PostgresFact]
    public async Task OrdersAreLimitedToTheSepaMaximumWhileTotalsStayExactBeyondTheDecimalRange()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var before = await PreviewAsync(fixture, scope);
        await using var connection = await OpenAsync(fixture);

        // The generator accepts at most 999,999,999.99 per order, so a cent more is blocked before reserving.
        // A thousand legacy lines at the largest stored amount add up to about 1e29, beyond decimal.MaxValue.
        const string maximum = "999999999.99", overMaximum = "1000000000.00", largest = "99999999999999999999999999.99";
        foreach (var (amount, count, label) in new[] { (maximum, 1000, "A"), (overMaximum, 1, "B"), (largest, 1000, "C") })
            await ExecuteAsync(connection, """
                INSERT INTO assessment_receipts (community,property,id,version,reference,due_date,amount,ownership,payer_name,actor)
                SELECT a.community,a.property,gen_random_uuid(),1,'Derrama '||$5||g,a.due_date,$3::numeric,a.ownership,a.payer_name,a.actor
                FROM assessment_receipts a CROSS JOIN generate_series(1,$4) g WHERE a.community=$1 AND a.id=$2
                """, scope.Community, scope.Assessment, amount, count, label);
        static BigInteger Cents(string text) => BigInteger.Parse(text.Replace(".", ""), CultureInfo.InvariantCulture);
        static string Text(BigInteger cents) => (cents / 100).ToString(CultureInfo.InvariantCulture) + "." +
            (cents % 100).ToString("00", CultureInfo.InvariantCulture);
        var expected = Text(Cents(maximum) * 1000 + Cents(before.Total));

        var review = await PreviewAsync(fixture, scope);
        Assert.Equal((1002, 1001, expected), (review.ReadyCount, review.BlockedCount, review.Total));
        Assert.All(review.Items.Where(r => r.Blocker is not null), r => Assert.Equal("amount", r.Blocker));
        var ready = review.Items.Where(r => r.Blocker is null).ToArray();
        var over = review.Items.Where(r => r.Blocker is not null).OrderBy(r => r.Amount.Length).First();
        Assert.Equal(Cents(overMaximum), Cents(over.Amount));

        var counts = await CountAllAsync(connection, scope.Community);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(review, null, [.. ready, over]))).Error);
        Assert.Equal(counts, await CountAllAsync(connection, scope.Community));
        var saved = (await SaveAsync(fixture, scope, Input(review, null, ready))).Value!;
        Assert.Equal((1002, expected), (saved.ItemCount, saved.Total));
        Assert.Equal(expected, (await DetailAsync(fixture, scope, saved.Id)).Total);

        var legacy = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ($1,$2,$3,$4,1,$5,$6,$7,$8)
            """, scope.Community, legacy, Guid.NewGuid(), new byte[32], Query.From, Query.To, Query.CollectionDate, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor) VALUES ($1,$2,1,'Created',$3)
            """, scope.Community, legacy, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_lines (community,id,batch,property,assessment,receipt_version,payer_name,mandate,amount)
            SELECT a.community,gen_random_uuid(),$2,a.property,a.id,a.version,a.payer_name,$3,a.amount
            FROM assessment_receipts a WHERE a.community=$1 AND a.amount=$4::numeric
            """, scope.Community, legacy, scope.Mandate, largest);
        var huge = Text(Cents(largest) * 1000);
        var flagged = await DetailAsync(fixture, scope, legacy);
        Assert.Equal((1000, huge), (flagged.ItemCount, flagged.Total));
        Assert.All(flagged.Items, l => Assert.Equal(("amount", true), (l.Issue, l.Changed)));
        await using var db = fixture.Context();
        var list = (await new SepaBatchRepository(db, new At(Today)).ListAsync(scope.Community, scope.Admin, default)).Value!;
        Assert.Equal((expected, huge), (list.Single(b => b.Id == saved.Id).Total, list.Single(b => b.Id == legacy).Total));
    }

    [PostgresFact]
    public Task BankConfirmsImmediately() => RecordPresentationAsync(true);

    [PostgresFact]
    public Task BankRequiresApprovals() => RecordPresentationAsync(false);

    internal static async Task CreateUsersAsync(WebApplicationFactory<Program> factory, Scope scope, string password)
    {
        await using (var services = factory.Services.CreateAsyncScope())
        {
            var users = services.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await users.FindByIdAsync(scope.Admin.ToString()))!;
            admin.Email = admin.UserName = "batch-admin@example.test";
            admin.EmailConfirmed = true;
            admin.SecurityStamp = Guid.NewGuid().ToString("N");
            Assert.True((await users.UpdateAsync(admin)).Succeeded);
            Assert.True((await users.AddPasswordAsync(admin, password)).Succeeded);
            var resident = new ApplicationUser
            {
                Id = Guid.NewGuid(), Email = "batch-resident@example.test", UserName = "batch-resident@example.test",
                EmailConfirmed = true,
            };
            Assert.True((await users.CreateAsync(resident, password)).Succeeded);
            var db = services.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.CommunityMemberships.Add(MembershipFixtures.Create(db, scope.Community, resident.Id));
            await db.SaveChangesAsync();
        }
    }

    private static async Task RecordPresentationAsync(bool immediate)
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var scope = await SeedAsync(fixture, new SepaIbanProtection(new ConfigurationManager
            { [SepaIbanProtection.KeySetting] = key }), immediate ? "ES8421000000661234567890" : "ES7301823013579090909011");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(SepaIbanProtection.KeySetting, key)
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new At(Today))));
        await CreateUsersAsync(factory, scope, password);
        using var adminClient = await LoginAsync(factory, "batch-admin@example.test", password);
        using var residentClient = await LoginAsync(factory, "batch-resident@example.test", password);
        var root = $"/api/communities/{scope.Community}/sepa-batches";
        var review = await PreviewAsync(fixture, scope);
        var input = Input(review);

        using var created = await SendAsync(adminClient, root, input);
        var draft = await created.Content.ReadFromJsonAsync<JsonElement>();
        var path = $"{root}/{draft.GetProperty("id").GetGuid()}";
        var events = path + "/bank-events";
        var date = DateOnly.FromDateTime(Today.DateTime);
        var step = new SepaBankInput(3, immediate ? "Submitted" : "Uploaded", date, "BANK-01", "Arxiu 23");
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, events, step with { Version = 1 })).StatusCode);
        var concepts = draft.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("concept").GetString()!).ToArray();
        var reviewedHolders = draft.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("holderVersion").GetInt32()).ToArray();
        (await SendAsync(adminClient, path + "/generation", new GenerateSepaFile(1, true, concepts, reviewedHolders))).EnsureSuccessStatusCode();
        // The generated XML already carries the debtor name, so the holder stays frozen until upload or cancellation.
        var holders = $"/api/communities/{scope.Community}/sepa-mandates/{scope.Mandate}/holders";
        var holder = new ChangeSepaMandateHolder(Guid.NewGuid(), 1, "Cònjuge fictici", "Arxiu fictici 2", "Compte del cònjuge", true);
        await AssertInvalidAsync(adminClient, holders, holder, "mandate", "sepa.mandate.holder.inFile");
        (await SendAsync(adminClient, path + "/downloads", new { })).EnsureSuccessStatusCode();
        await AssertInvalidAsync(adminClient, holders, holder, "mandate", "sepa.mandate.holder.inFile");
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(events, step)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, events, step)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, events, step with { Evidence = " " })).StatusCode);
        foreach (var day in new[] { -1, 1 })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, events, step with { BankDate = date.AddDays(day) })).StatusCode);
        int? beforeSubmission = null;
        // A manual report concerns the profile on the downloaded file, even after a profile change.
        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT "CommunityId",2,"BankAccountId",'Nom nou',"CreditorIdentifier","ProtectedIban","IbanEnding","CreatedBy",now()
            FROM "SepaCreditorProfiles" WHERE "CommunityId"=$1 AND "Version"=1
            """, scope.Community);
        foreach (var state in immediate ? new[] { "Submitted" } : new[] { "Uploaded", "PendingApproval", "Submitted" })
        {
            step = step with { State = state };
            if (state == "Submitted") beforeSubmission = step.Version;
            using var saved = await SendAsync(adminClient, events, step);
            saved.EnsureSuccessStatusCode();
            var detail = await saved.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(state, detail.GetProperty("state").GetString());
            Assert.Equal(step.Version + 1, detail.GetProperty("version").GetInt32());
            Assert.True(detail.GetProperty("profileChanged").GetBoolean());
            Assert.Equal("Comunitat fictícia", detail.GetProperty("creditorName").GetString());
            Assert.Equal(immediate ? "•••• 7890" : "•••• 9011", detail.GetProperty("maskedIban").GetString());
            var history = detail.GetProperty("bankEvents");
            Assert.Equal(step.Version - 2, history.GetArrayLength());
            Assert.Equal(scope.Admin, history[history.GetArrayLength() - 1].GetProperty("actor").GetGuid());
            Assert.Equal(detail.GetRawText(), await (await SendAsync(adminClient, events, step)).Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, events, step with { Reference = "other" })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, path + "/downloads", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, path + "/cancellations",
                new { version = step.Version + 1, reason = "Cancel", confirmedNotUploaded = true })).StatusCode);
            Assert.All(detail.GetProperty("items").EnumerateArray(), l => Assert.False(l.GetProperty("released").GetBoolean()));
            step = step with { Version = step.Version + 1 };
        }
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, events, step with { State = "Uploaded" })).StatusCode);
        (await SendAsync(adminClient, holders, holder)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await PreviewAsync(fixture, scope)).ReadyCount);
        var submitted = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!;
        // A4: the submitted orders keep the debtor written to their XML, not the new holder.
        Assert.All(submitted.Items, i => Assert.Equal(("Marcel.li Fictici i Fills", 1), (i.DebtorName, i.HolderVersion)));
        var line = submitted.Items.Single(i => i.Id == scope.Assessment);
        var order = $"{path}/orders/{line.Order!.EndToEndId}/events";
        var reject = new SepaOrderInput(0, "Rejected", null, null, "Ref. banc 17", "Rebuig definitiu", true, submitted.Version);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(order, reject)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, order, reject)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, order, reject with { Confirmed = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, order, reject with { Evidence = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, order, reject with { BatchVersion = 0 })).StatusCode);
        // A decision prepared before the last bank report is stale: no event, no release.
        foreach (var kind in new[] { "Cancelled", "Rejected" })
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, order,
                reject with { Kind = kind, BatchVersion = beforeSubmission!.Value })).StatusCode);
        var untouched = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.Equal(submitted.Version, untouched.Version);
        Assert.All(untouched.Items, i => Assert.Empty(i.Order!.History));
        Assert.All(untouched.Items, i => Assert.False(i.Released));
        Assert.Equal(0, (await PreviewAsync(fixture, scope)).ReadyCount);

        async Task<SepaBatchLine> Record(SepaOrderInput change)
        {
            using var response = await SendAsync(adminClient, order, change);
            response.EnsureSuccessStatusCode();
            var updated = (await response.Content.ReadFromJsonAsync<SepaBatchDetail>())!;
            Assert.Equal("Submitted", updated.State);
            Assert.False(updated.Items.Single(i => i.Id == scope.Ordinary).Released);
            return updated.Items.Single(i => i.Id == scope.Assessment);
        }
        var correct = new SepaOrderInput(1, "Corrected", null, null, "Ref. 18", "Correcció del registre", true, submitted.Version);
        if (!immediate)
        {
            Assert.True((await Record(reject)).Released);
            Assert.Single((await Record(reject)).Order!.History);
            Assert.Equal(1, (await PreviewAsync(fixture, scope)).ReadyCount);
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, order, reject with { Kind = "Cancelled" })).StatusCode);
            Assert.False((await Record(correct)).Released);
            Assert.Equal(0, (await PreviewAsync(fixture, scope)).ReadyCount);
            Assert.True((await Record(reject with { Version = 2, Kind = "Cancelled" })).Released);
            var otherLine = submitted.Items.Single(i => i.Id == scope.Ordinary).Order!;
            var otherPath = $"{path}/orders/{otherLine.EndToEndId}/events";
            (await SendAsync(adminClient, otherPath, reject)).EnsureSuccessStatusCode();
            var declined = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
            Assert.True(declined.CanClose);
            (await SendAsync(adminClient, path + "/closures", new SepaCloseInput(declined.Revision, true))).EnsureSuccessStatusCode();
            (await SendAsync(adminClient, otherPath, correct)).EnsureSuccessStatusCode();
            var corrected = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
            Assert.Equal("Review", corrected.Status);
            Assert.False(corrected.CanClose);
            Assert.Single(corrected.History);
            var next = await PreviewAsync(fixture, scope);
            Assert.Null((await SaveAsync(fixture, scope, Input(next, null, next.Items.Single(i => i.Id == scope.Assessment)))).Error);
            Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, order, correct with { Version = 3 })).StatusCode);
            return;
        }

        await using var db = fixture.Context();
        var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
        var collections = new CollectionRepository(db);
        var split = await CollectionFixtures.ImportAsync(db, bank, "25.00", "Parcial");
        Assert.Null((await collections.AllocateAsync(split, scope.Admin, new(Guid.NewGuid(), 0,
            [new(scope.Assessment, scope.Property, "Assessment", 1, "25.00", "100.00")]), default)).Error);
        var partial = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Items.Single(i => i.Id == scope.Assessment).Order!;
        Assert.Empty(partial.Payments);
        Assert.Equal("75.00", partial.Remaining);
        var allocation = (await collections.CandidatesAsync(split, scope.Admin, new(), default)).Value!.History.Single().Id;
        Assert.Null((await collections.ReverseAsync(split, scope.Admin, allocation, "Error", default)).Error);

        var credit = await CollectionFixtures.ImportAsync(db, bank, "210.00", "Remesa");
        Assert.Null((await collections.AllocateAsync(credit, scope.Admin, new(Guid.NewGuid(), 0,
            [new(scope.Assessment, scope.Property, "Assessment", 1, "100.00", "100.00"),
             new(scope.Ordinary, scope.Property, "Ordinary", 1, "110.00", "110.00")]), default)).Error);
        var grouped = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.All(grouped.Items, i => Assert.Equal(credit.Row, Assert.Single(i.Order!.Payments).SourceRow));
        // A grouped credit shows the bank row and the part imputed to each order, not only the whole credit.
        var groupedPayment = grouped.Items.Single(i => i.Id == scope.Assessment).Order!.Payments.Single();
        Assert.Equal(("210.00", "100.00", "Remesa", 2), (groupedPayment.CreditAmount, groupedPayment.AllocatedAmount,
            groupedPayment.BankReference, groupedPayment.RowNumber));
        Assert.Equal("110.00", grouped.Items.Single(i => i.Id == scope.Ordinary).Order!.Payments.Single().AllocatedAmount);
        var match = reject with { Kind = "Matched", Allocation = grouped.Items.Single(i => i.Id == scope.Assessment).Order!.Payments.Single().Allocation };
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, order, match with { Allocation = allocation })).StatusCode);
        var matched = await Record(match);
        Assert.Equal("Account fixture " + scope.Admin, Assert.Single(matched.Order!.History).ActorName);
        Assert.False(matched.Released);
        Assert.False(matched.Changed);
        Assert.Single((await Record(match)).Order!.History);
        var closures = path + "/closures";
        var incomplete = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
        Assert.False(incomplete.CanClose);
        var stale = new SepaCloseInput(incomplete.Revision, true);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, closures, stale)).StatusCode);
        var ordinary = grouped.Items.Single(i => i.Id == scope.Ordinary).Order!;
        var ordinaryPayment = ordinary.Payments.Single().Allocation;
        (await SendAsync(adminClient, $"{path}/orders/{ordinary.EndToEndId}/events",
            match with { Allocation = ordinaryPayment })).EnsureSuccessStatusCode();
        var ready = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
        Assert.True(ready.CanClose);
        Assert.Equal("Ready", ready.Status);
        var close = new SepaCloseInput(ready.Revision, true);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, closures, stale)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(closures, close)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, closures, close with { Confirmed = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, closures, close)).StatusCode);
        (await SendAsync(adminClient, closures, close)).EnsureSuccessStatusCode();
        var closed = (await (await SendAsync(adminClient, closures, close)).Content.ReadFromJsonAsync<SepaBatchDetail>())!;
        Assert.Equal("Submitted", closed.State);
        Assert.Equal("Closed", closed.Closure!.Status);
        Assert.Equal(scope.Admin, Assert.Single(closed.Closure.History).Actor);
        Assert.All(closed.Items, i => Assert.False(i.Released));
        Assert.Equal("Closed", (await adminClient.GetFromJsonAsync<SepaBatchSummary[]>(root))!.Single(b => b.Id == closed.Id).ClosureStatus);

        var debit = await CollectionFixtures.ImportAsync(db, bank, "-100.00", "Retorn");
        var keyDebit = new DebitKey(scope.Community, debit.Batch, debit.Row);
        var returns = new BankReturnRepository(db, new At(Today));
        var returned = Guid.NewGuid();
        var release = reject with { Version = 1, Kind = "Returned", BankReturn = returned };
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, order, release)).StatusCode);
        Assert.Null((await returns.RegisterAsync(keyDebit, scope.Admin,
            new ReturnInput(returned, match.Allocation!.Value, "Retorn", null, false), default)).Error);
        Assert.Equal(0, (await PreviewAsync(fixture, scope)).ReadyCount);
        var reopened = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
        Assert.Equal("Review", reopened.Status);
        Assert.False(reopened.CanClose);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, closures, close)).StatusCode);
        Assert.True((await Record(release)).Released);
        var reviewed = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
        Assert.Equal("Review", reviewed.Status);
        Assert.True(reviewed.CanClose);
        (await SendAsync(adminClient, closures, new SepaCloseInput(reviewed.Revision, true))).EnsureSuccessStatusCode();
        Assert.Null((await collections.ReverseAsync(credit, scope.Admin, ordinaryPayment, "Rectificació", default)).Error);
        var reversed = (await adminClient.GetFromJsonAsync<SepaBatchDetail>(path))!.Closure!;
        Assert.Equal("Review", reversed.Status);
        Assert.False(reversed.CanClose);
        Assert.Equal(2, reversed.History.Count);
        Assert.Equal(1, (await PreviewAsync(fixture, scope)).ReadyCount);
        Assert.Equal(Failure.Conflict, (await returns.CancelAsync(keyDebit, scope.Admin, returned, "Error", default)).Error);
        var restored = await Record(correct with { Version = 2 });
        Assert.False(restored.Released);
        Assert.Equal(3, restored.Order!.History.Count);
        Assert.Null((await returns.CancelAsync(keyDebit, scope.Admin, returned, "Error", default)).Error);
    }

    // M3: a missing or malformed key is a configuration error (503), unlike a valid but wrong key (409).
    [PostgresFact]
    public async Task MissingOrMalformedSepaKeysFailOverHttpWithoutChangingState()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var scope = await SeedAsync(fixture, new SepaIbanProtection(new ConfigurationManager
            { [SepaIbanProtection.KeySetting] = key }));
        WebApplicationFactory<Program> Factory(string setting) => new WebApplicationFactory<Program>().WithWebHostBuilder(
            builder => builder
                .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
                .UseSetting(SepaIbanProtection.KeySetting, setting)
                .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new At(Today))));
        using var valid = Factory(key);
        await CreateUsersAsync(valid, scope, password);
        using var client = await LoginAsync(valid, "batch-admin@example.test", password);
        var draft = (await SaveAsync(fixture, scope, Input(await PreviewAsync(fixture, scope)))).Value!;
        var root = $"/api/communities/{scope.Community}/sepa-batches/{draft.Id}";
        var confirm = new GenerateSepaFile(1, true, draft.Items.Select(l => l.Concept!).ToArray(),
            draft.Items.Select(l => l.HolderVersion!.Value).ToArray());
        await using var connection = await OpenAsync(fixture);
        string[] misconfigured = ["", "no-base64!", Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))];
        var wrong = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        async Task RejectedAsync(string setting, string path, object body, HttpStatusCode status)
        {
            using var factory = Factory(setting);
            using var other = await LoginAsync(factory, "batch-admin@example.test", password);
            async Task<object> StateAsync() => (await CountAllAsync(connection, scope.Community),
                await CountAsync(connection, "sepa_files", scope.Community));
            var before = await StateAsync();
            using var response = await SendAsync(other, path, body);
            Assert.Equal(status, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            Assert.Equal(status == HttpStatusCode.ServiceUnavailable ? "sepa.key.unavailable" : "resource.conflict",
                JsonDocument.Parse(text).RootElement.GetProperty("code").GetString());
            Assert.DoesNotContain("Exception", text);
            Assert.DoesNotContain(key, text);
            if (setting.Length > 0) Assert.DoesNotContain(setting, text);
            Assert.Equal(before, await StateAsync());
        }

        foreach (var setting in misconfigured)
            await RejectedAsync(setting, $"{root}/generation", confirm, HttpStatusCode.ServiceUnavailable);
        await RejectedAsync(wrong, $"{root}/generation", confirm, HttpStatusCode.Conflict);
        (await SendAsync(client, $"{root}/generation", confirm)).EnsureSuccessStatusCode();

        foreach (var setting in misconfigured)
            await RejectedAsync(setting, $"{root}/downloads", new { }, HttpStatusCode.ServiceUnavailable);
        await RejectedAsync(wrong, $"{root}/downloads", new { }, HttpStatusCode.Conflict);
        (await SendAsync(client, $"{root}/downloads", new { })).EnsureSuccessStatusCode();
    }

    [PostgresFact]
    public async Task AdministratorsSaveListReadAndCancelDraftsOverHttp()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var scope = await SeedAsync(fixture, new SepaIbanProtection(new ConfigurationManager
            { [SepaIbanProtection.KeySetting] = key }));
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(SepaIbanProtection.KeySetting, key)
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new At(Today))));
        await CreateUsersAsync(factory, scope, password);
        using var adminClient = await LoginAsync(factory, "batch-admin@example.test", password);
        using var residentClient = await LoginAsync(factory, "batch-resident@example.test", password);
        var root = $"/api/communities/{scope.Community}/sepa-batches";
        var review = await PreviewAsync(fixture, scope);
        var input = Input(review);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await residentClient.GetAsync(root)).StatusCode);
        await AssertInvalidAsync(adminClient, root, input with { Items = [] }, "items", "sepa.batch.empty");
        await AssertInvalidAsync(adminClient, root, input with { Items = [input.Items![0], input.Items[0]] }, "items", "sepa.batch.items.invalid");
        await AssertInvalidAsync(adminClient, root, input with { Items = [input.Items![0] with { Amount = "0" }] }, "items", "sepa.batch.items.invalid");
        await AssertInvalidAsync(adminClient, root, input with { ProfileVersion = 0 }, "profileVersion", "sepa.batch.profile.required");
        await AssertInvalidAsync(adminClient, root, input with { RequestId = Guid.Empty }, "requestId", "sepa.batch.requestId.invalid");
        await AssertInvalidAsync(adminClient, root, input with { CollectionDate = new(2027, 2, 27) }, "dates", "sepa.batch.dates.invalid");

        using var created = await SendAsync(adminClient, root, input);
        created.EnsureSuccessStatusCode();
        Assert.True(created.Headers.CacheControl!.NoStore);
        var json = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ProtectedIban", json, StringComparison.OrdinalIgnoreCase);
        var batch = JsonDocument.Parse(json).RootElement;
        var id = batch.GetProperty("id").GetGuid();
        Assert.Equal(("Draft", 2, "•••• 9033"), (batch.GetProperty("state").GetString(),
            batch.GetProperty("itemCount").GetInt32(), batch.GetProperty("maskedIban").GetString()));
        using (var retry = await SendAsync(adminClient, root, input))
            Assert.Equal(json, await retry.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, root, input with { RequestId = Guid.NewGuid() })).StatusCode);

        var list = await adminClient.GetFromJsonAsync<JsonElement>(root);
        Assert.Equal(id, list.EnumerateArray().Single().GetProperty("id").GetGuid());
        Assert.Equal(json, await adminClient.GetStringAsync($"{root}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"{root}/{Guid.NewGuid()}")).StatusCode);

        var cancel = $"{root}/{id}/cancellations";
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(cancel, new { version = 1, reason = "Motiu" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, cancel, new { version = 1, reason = "Motiu" })).StatusCode);
        await AssertInvalidAsync(adminClient, cancel, new { version = 1, reason = "  " }, "reason", "sepa.batch.cancellation.reason.invalid");
        using var cancelled = await SendAsync(adminClient, cancel, new { version = 1, reason = " Error de dates " });
        cancelled.EnsureSuccessStatusCode();
        var state = await cancelled.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Cancelled", 2, "Error de dates"), (state.GetProperty("state").GetString(),
            state.GetProperty("version").GetInt32(), state.GetProperty("cancellationReason").GetString()));
        Assert.All(state.GetProperty("items").EnumerateArray(), line => Assert.True(line.GetProperty("released").GetBoolean()));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, cancel, new { version = 2, reason = "Una altra" })).StatusCode);

        using var fresh = await SendAsync(adminClient, root, input with { RequestId = Guid.NewGuid() });
        var draft = await fresh.Content.ReadFromJsonAsync<JsonElement>();
        var draftId = draft.GetProperty("id").GetGuid();
        var generation = $"{root}/{draftId}/generation";
        var downloads = $"{root}/{draftId}/downloads";
        var concepts = draft.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("concept").GetString()!).ToArray();
        var confirm = new GenerateSepaFile(1, true, concepts,
            draft.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("holderVersion").GetInt32()).ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(generation, confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, generation, confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, generation, confirm with { MandatesVerified = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, generation, confirm with { HolderVersions = null })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(adminClient, generation, confirm with { HolderVersions = [1] })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, generation, confirm with { HolderVersions = [2, 2] })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, generation, confirm with { Concepts = ["Canvi", .. concepts[1..]] })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, downloads, new { })).StatusCode);
        using var generated = await SendAsync(adminClient, generation, confirm);
        generated.EnsureSuccessStatusCode();
        var metadata = await generated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Generated", metadata.GetProperty("state").GetString());
        Assert.Equal(metadata.GetRawText(), await (await SendAsync(adminClient, generation, confirm)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, downloads, new { })).StatusCode);
        using var download = await SendAsync(adminClient, downloads, new { });
        download.EnsureSuccessStatusCode();
        Assert.True(download.Headers.CacheControl!.NoStore);
        var xml = await download.Content.ReadAsByteArrayAsync();
        Assert.Equal(metadata.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(xml)));
        Assert.Equal(xml, await (await SendAsync(adminClient, downloads, new { })).Content.ReadAsByteArrayAsync());
        var document = System.Xml.Linq.XDocument.Parse(System.Text.Encoding.UTF8.GetString(xml));
        var ns = document.Root!.Name.Namespace;
        var header = document.Descendants(ns + "GrpHdr").Single();
        Assert.Equal(draft.GetProperty("itemCount").GetInt32(), (int)header.Element(ns + "NbOfTxs")!);
        Assert.Equal(decimal.Parse(draft.GetProperty("total").GetString()!, CultureInfo.InvariantCulture),
            (decimal)header.Element(ns + "CtrlSum")!);
        Assert.Equal("RCUR", document.Descendants(ns + "SeqTp").Single().Value);
        Assert.Equal("Marcel.li Fictici i Fills",
            document.Descendants(ns + "Dbtr").Select(d => d.Element(ns + "Nm")!.Value).Distinct().Single());
        Assert.All(draft.GetProperty("items").EnumerateArray(),
            line => Assert.Equal("Marcel.li Fictici i Fills", line.GetProperty("debtorName").GetString()));
        Assert.Equal(concepts.Order(), document.Descendants(ns + "Ustrd").Select(e => e.Value).Order());
        await using var connection = await OpenAsync(fixture);
        Assert.Equal(2L, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_batch_events WHERE batch=$1 AND kind='Downloaded'", draftId));
        var protectedXml = await ScalarAsync<byte[]>(connection, "SELECT protected_xml FROM sepa_files WHERE batch=$1", draftId);
        Assert.False(xml.SequenceEqual(protectedXml));
        await ExecuteAsync(connection, """
            UPDATE "SepaMandates" SET "RevokedBy"=$2, "RevokedAt"=now(), "RevocationReason"='Baixa'
            WHERE "CommunityId"=$1
            """, scope.Community, scope.Admin);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, downloads, new { })).StatusCode);
        var release = $"{root}/{draftId}/cancellations";
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, release, new { version = 4, reason = "Baixa" })).StatusCode);
        (await SendAsync(adminClient, release, new { version = 4, reason = "Baixa", confirmedNotUploaded = true })).EnsureSuccessStatusCode();
    }

    // A3: generation is bound to the holder versions the administrator reviewed.
    // A4: each order keeps the debtor written to its XML, whatever happens to the mandate holder afterwards.
    [PostgresFact]
    public async Task GenerationIsBoundToTheReviewedHolderAndKeepsTheDebtorWrittenToTheFile()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var scope = await SeedAsync(fixture, new SepaIbanProtection(new ConfigurationManager
            { [SepaIbanProtection.KeySetting] = key }));
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(SepaIbanProtection.KeySetting, key)
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new At(Today))));
        await CreateUsersAsync(factory, scope, password);
        using var admin = await LoginAsync(factory, "batch-admin@example.test", password);
        var root = $"/api/communities/{scope.Community}/sepa-batches";
        using var created = await SendAsync(admin, root, Input(await PreviewAsync(fixture, scope)));
        created.EnsureSuccessStatusCode();
        var reviewed = (await created.Content.ReadFromJsonAsync<SepaBatchDetail>())!;
        var path = $"{root}/{reviewed.Id}";
        GenerateSepaFile Confirm(SepaBatchDetail detail) => new(1, true, detail.Items.Select(l => l.Concept!).ToArray(),
            detail.Items.Select(l => l.HolderVersion!.Value).ToArray());
        Assert.All(reviewed.Items, l => Assert.Equal(("Marcel.li Fictici i Fills", 1), (l.DebtorName, l.HolderVersion)));

        var holders = $"/api/communities/{scope.Community}/sepa-mandates/{scope.Mandate}/holders";
        (await SendAsync(admin, holders, new ChangeSepaMandateHolder(Guid.NewGuid(), 1, "Cònjuge fictici",
            "Arxiu fictici 2", "Compte del cònjuge", true))).EnsureSuccessStatusCode();
        await using var connection = await OpenAsync(fixture);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, path + "/generation", Confirm(reviewed))).StatusCode);
        Assert.Equal(0L, await CountAsync(connection, "sepa_files", scope.Community));

        var current = (await admin.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.All(current.Items, l => Assert.Equal(2, l.HolderVersion));
        var spouse = current.Items.Select(l => l.DebtorName).Distinct().Single()!;
        Assert.NotEqual("Marcel.li Fictici i Fills", spouse);
        (await SendAsync(admin, path + "/generation", Confirm(current))).EnsureSuccessStatusCode();
        // The idempotent retry is checked against the versions written to the file.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, path + "/generation", Confirm(current))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, path + "/generation", Confirm(reviewed))).StatusCode);
        using var download = await SendAsync(admin, path + "/downloads", new { });
        download.EnsureSuccessStatusCode();
        var document = System.Xml.Linq.XDocument.Parse(System.Text.Encoding.UTF8.GetString(await download.Content.ReadAsByteArrayAsync()));
        var ns = document.Root!.Name.Namespace;
        Assert.Equal(spouse, document.Descendants(ns + "Dbtr").Select(d => d.Element(ns + "Nm")!.Value).Distinct().Single());

        // The snapshot is evidence: it cannot be rewritten.
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "UPDATE sepa_file_debtors SET debtor_name='Altre' WHERE community=$1", scope.Community)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "DELETE FROM sepa_file_debtors WHERE community=$1", scope.Community)));

        // Files generated before the snapshot are reconstructed from the holder history in force at generation.
        async Task ReplaceSnapshotAsync(string sql)
        {
            await ExecuteAsync(connection, "ALTER TABLE sepa_file_debtors DISABLE TRIGGER USER");
            await ExecuteAsync(connection, "DELETE FROM sepa_file_debtors WHERE community=$1", scope.Community);
            await ExecuteAsync(connection, "ALTER TABLE sepa_file_debtors ENABLE TRIGGER USER");
            await ExecuteAsync(connection, sql, scope.Community);
        }
        await ReplaceSnapshotAsync("""
            INSERT INTO sepa_file_debtors (community,batch,line,mandate,reconstructed)
            SELECT community,batch,line,(SELECT l.mandate FROM sepa_batch_lines l WHERE l.community=c.community AND l.id=c.line),true
            FROM sepa_file_concepts c WHERE community=$1
            """);
        var legacy = (await admin.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.All(legacy.Items, l => Assert.Equal(("holder", (int?)null), (l.Issue, l.HolderVersion)));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, path + "/downloads", new { })).StatusCode);
        await ReplaceSnapshotAsync("DELETE FROM sepa_file_debtors WHERE community=$1");
        await ExecuteAsync(connection, ComunitApp.Infrastructure.Migrations.SepaFileDebtors.Backfill);
        var rebuilt = (await admin.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.All(rebuilt.Items, l => Assert.Equal((spouse, 2, (string?)null, true),
            (l.DebtorName, l.HolderVersion, l.Issue, l.DebtorReconstructed)));
        Assert.Equal(rebuilt.Items.Count, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_file_debtors WHERE community=$1 AND reconstructed AND debtor_name IS NULL", scope.Community));
        (await SendAsync(admin, path + "/downloads", new { })).EnsureSuccessStatusCode();

        // A later holder sharing the file timestamp makes the legacy backfill ambiguous.
        await ExecuteAsync(connection, """
            INSERT INTO sepa_mandate_holders (community,mandate,version,request_id,name,evidence,reason,actor,recorded_at)
            SELECT $1,$2,3,$3,'Titular posterior','Prova fictícia','Canvi posterior',$4,verified_at
            FROM sepa_files WHERE community=$1 AND batch=$5
            """, scope.Community, scope.Mandate, Guid.NewGuid(), scope.Admin, rebuilt.Id);
        await ReplaceSnapshotAsync("DELETE FROM sepa_file_debtors WHERE community=$1");
        await ExecuteAsync(connection, ComunitApp.Infrastructure.Migrations.SepaFileDebtors.Backfill);
        var ambiguous = (await admin.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.All(ambiguous.Items, l => Assert.Equal(("Titular posterior", 3, true),
            (l.DebtorName, l.HolderVersion, l.DebtorReconstructed)));
        var eventsBefore = await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_batch_events WHERE community=$1", scope.Community);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, path + "/downloads", new { })).StatusCode);
        Assert.Equal(eventsBefore, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_batch_events WHERE community=$1", scope.Community));

        // Restore the correctly reconstructed metadata to continue the existing cancellation scenario.
        await ReplaceSnapshotAsync("""
            INSERT INTO sepa_file_debtors (community,batch,line,mandate,holder_version,reconstructed)
            SELECT c.community,c.batch,c.line,l.mandate,2,true FROM sepa_file_concepts c
            JOIN sepa_batch_lines l ON l.community=c.community AND l.id=c.line WHERE c.community=$1
            """);

        // Once the file is withdrawn the holder may change again; the batch history still shows the file's debtor.
        (await SendAsync(admin, path + "/cancellations", new { version = rebuilt.Version + 1, reason = "Titular nou",
            confirmedNotUploaded = true })).EnsureSuccessStatusCode();
        (await SendAsync(admin, holders, new ChangeSepaMandateHolder(Guid.NewGuid(), 3, "Tercer titular",
            "Arxiu fictici 3", "Canvi de compte", true))).EnsureSuccessStatusCode();
        var cancelled = (await admin.GetFromJsonAsync<SepaBatchDetail>(path))!;
        Assert.Equal("Cancelled", cancelled.State);
        Assert.All(cancelled.Items, l => Assert.Equal((spouse, 2), (l.DebtorName, l.HolderVersion)));
    }

    internal static async Task AssertInvalidAsync(HttpClient client, string path, object body, string key, string code)
    {
        using var response = await SendAsync(client, path, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("errors").GetProperty(key)[0].GetString());
    }

    internal static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email, string password)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await SendAsync(client, "/api/session/login", new { email, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    internal static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
