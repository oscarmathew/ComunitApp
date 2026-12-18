using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Finance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static ComunitApp.Api.Tests.SepaBatchSchemaTests;

namespace ComunitApp.Api.Tests;

// A1 regularisation: unpaid quotas issued for an old collection account are moved one by one, with a reason.
public sealed class ReceiptAccountTests
{
    private const string Creditor = "ES37000A00000000";
    private static readonly DateTimeOffset Today = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly SepaBatchQuery Query = new(Creditor, Start, new(2027, 2, 28), new(2027, 3, 10));

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    private sealed record Accounts(Guid Collection, Guid Reserve);

    // Moves the SEPA creditor profile to the reserve account, so the issued quota stays on the old one.
    private static async Task<Accounts> MoveProfileAsync(ContractDatabase fixture, Scope scope)
    {
        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT p."CommunityId",2,a."Id",p."CreditorName",p."CreditorIdentifier",p."ProtectedIban",p."IbanEnding",p."CreatedBy",now()
            FROM "SepaCreditorProfiles" p JOIN "BankAccounts" a ON a."CommunityId"=p."CommunityId" AND a."Name"='Reserva'
            WHERE p."CommunityId"=$1 AND p."Version"=1
            """, scope.Community);
        await using var db = fixture.Context();
        var accounts = await db.BankAccounts.Where(b => b.CommunityId == scope.Community).ToListAsync();
        return new(accounts.Single(a => a.Name == "Cobrament").Id, accounts.Single(a => a.Name == "Reserva").Id);
    }

    private static ReceiptAccountService Service(CommunityDbContext db, Guid actor) =>
        new(new SignedIn(actor), new ReceiptAccountRepository(db));

    private static async Task<Outcome<int>> ChangeAsync(ContractDatabase fixture, Scope scope, ReceiptAccountInput input,
        Guid? actor = null, Guid? receipt = null)
    {
        await using var db = fixture.Context();
        return await Service(db, actor ?? scope.Admin).ChangeAsync(scope.Community, receipt ?? scope.Ordinary, input, default);
    }

    private static async Task<ReceiptAccountReview> PendingAsync(ContractDatabase fixture, Scope scope)
    {
        await using var db = fixture.Context();
        var outcome = await Service(db, scope.Admin).PendingAsync(scope.Community, default);
        Assert.Null(outcome.Error);
        return outcome.Value!;
    }

    private static async Task<string?> QuotaBlockerAsync(ContractDatabase fixture, Scope scope)
    {
        await using var db = fixture.Context();
        var preview = (await new SepaBatchPreviewRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, Query, default)).Value!;
        return preview.Items.Single(r => r.Id == scope.Ordinary).Blocker;
    }

    [PostgresFact]
    public async Task AnAdministratorMovesAnUnpaidQuotaToTheCreditorAccountWithAnAuditedReason()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        Assert.Empty((await PendingAsync(fixture, scope)).Items);
        var accounts = await MoveProfileAsync(fixture, scope);
        Assert.Equal("account", await QuotaBlockerAsync(fixture, scope));

        var pending = await PendingAsync(fixture, scope);
        Assert.Equal(accounts.Reserve, pending.ProfileAccountId);
        Assert.Equal(["Cobrament", "Reserva"], pending.Accounts.Select(a => a.Name));
        var row = Assert.Single(pending.Items);
        Assert.Equal((scope.Ordinary, accounts.Collection, "Cobrament", 0, (string?)null),
            (row.Id, row.AccountId, row.AccountName, row.Version, row.Blocker));
        Assert.False(pending.Truncated);

        var input = new ReceiptAccountInput(Guid.NewGuid(), 0, accounts.Reserve, " Compte nou del pilot ", true);
        Assert.Equal("receipt.account.confirmation.required",
            (await ChangeAsync(fixture, scope, input with { Confirmed = false })).ValidationErrors!["confirmed"][0]);
        Assert.Equal("receipt.account.reason.invalid",
            (await ChangeAsync(fixture, scope, input with { Reason = "  " })).ValidationErrors!["reason"][0]);
        Assert.Equal("receipt.account.same",
            (await ChangeAsync(fixture, scope, input with { AccountId = accounts.Collection })).ValidationErrors!["accountId"][0]);
        Assert.Equal("receipt.account.target.invalid",
            (await ChangeAsync(fixture, scope, input with { AccountId = Guid.NewGuid() })).ValidationErrors!["accountId"][0]);
        Assert.Equal(Failure.Conflict, (await ChangeAsync(fixture, scope, input with { Version = 1 })).Error);

        Assert.Equal(1, (await ChangeAsync(fixture, scope, input)).Value);
        Assert.Equal(1, (await ChangeAsync(fixture, scope, input)).Value);
        Assert.Equal(Failure.Conflict, (await ChangeAsync(fixture, scope, input with { Reason = "Un altre" })).Error);
        Assert.Equal(Failure.Conflict, (await ChangeAsync(fixture, scope, input with { RequestId = Guid.NewGuid() })).Error);

        Assert.Null(await QuotaBlockerAsync(fixture, scope));
        Assert.Empty((await PendingAsync(fixture, scope)).Items);
        await using var connection = await OpenAsync(fixture);
        Assert.Equal(accounts.Collection, await ScalarAsync<Guid>(connection,
            "SELECT account FROM original_issued_receipts WHERE community=$1 AND id=$2", scope.Community, scope.Ordinary));
        Assert.Equal(accounts.Reserve, await ScalarAsync<Guid>(connection,
            "SELECT account FROM receipt_balances WHERE community=$1 AND id=$2", scope.Community, scope.Ordinary));

        await using (var db = fixture.Context())
        {
            var history = (await Service(db, scope.Admin).HistoryAsync(scope.Community, scope.Ordinary, default)).Value!;
            Assert.Equal([1, 0], history.Select(h => h.Version));
            Assert.Equal((accounts.Reserve, "Reserva", accounts.Collection, "Cobrament", "Compte nou del pilot", scope.Admin),
                (history[0].AccountId, history[0].AccountName, history[0].PreviousAccountId, history[0].PreviousAccountName,
                    history[0].Reason, history[0].Actor));
            Assert.Equal((accounts.Collection, (Guid?)null, (string?)null), (history[1].AccountId, history[1].PreviousAccountId, history[1].Reason));
        }

        // Moving it back needs a new version and keeps the whole trail.
        Assert.Equal(2, (await ChangeAsync(fixture, scope,
            new(Guid.NewGuid(), 1, accounts.Collection, "Error de compte", true))).Value);
        Assert.Equal("account", await QuotaBlockerAsync(fixture, scope));

        // The history cannot be rewritten or extended out of order, even bypassing the service.
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "UPDATE ordinary_receipt_accounts SET reason='x' WHERE community=$1", scope.Community)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "DELETE FROM ordinary_receipt_accounts WHERE community=$1", scope.Community)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO ordinary_receipt_accounts(community,property,receipt,version,request_id,account,previous_account,reason,actor)
            VALUES ($1,$2,$3,5,gen_random_uuid(),$4,$5,'Salt',$6)
            """, scope.Community, scope.Property, scope.Ordinary, accounts.Reserve, accounts.Collection, scope.Admin)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO ordinary_receipt_accounts(community,property,receipt,version,request_id,account,previous_account,reason,actor)
            VALUES ($1,$2,$3,3,gen_random_uuid(),$4,$4,'Igual',$5)
            """, scope.Community, scope.Property, scope.Ordinary, accounts.Reserve, scope.Admin)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO ordinary_receipt_accounts(community,property,receipt,version,request_id,account,previous_account,reason,actor)
            VALUES ($1,$2,$3,3,gen_random_uuid(),$4,$4,'Anterior inexacte',$5)
            """, scope.Community, scope.Property, scope.Ordinary, accounts.Collection, scope.Admin)));
        Assert.Equal(2L, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM ordinary_receipt_accounts WHERE community=$1", scope.Community));
    }

    [PostgresFact]
    public async Task ReservedPaidOrClosedQuotasAreNotMovedAndPaymentsFollowTheNewAccount()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var accounts = await MoveProfileAsync(fixture, scope);
        await using var connection = await OpenAsync(fixture);

        // A line still reserved by a saved batch must be released by cancelling that batch first.
        var batch = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ($1,$2,$3,$4,2,$5,$6,$7,$8)
            """, scope.Community, batch, Guid.NewGuid(), new byte[32], Query.From, Query.To, Query.CollectionDate, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor) VALUES ($1,$2,1,'Created',$3)
            """, scope.Community, batch, scope.Admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_lines (community,id,batch,property,ordinary,receipt_version,payer_name,mandate,amount)
            SELECT $1,gen_random_uuid(),$2,$3,$4,1,payer_name,$5,remaining FROM receipt_balances WHERE community=$1 AND id=$4
            """, scope.Community, batch, scope.Property, scope.Ordinary, scope.Mandate);
        Assert.Equal("batch", Assert.Single((await PendingAsync(fixture, scope)).Items).Blocker);
        var move = new ReceiptAccountInput(Guid.NewGuid(), 0, accounts.Reserve, "Compte nou", true);
        Assert.Equal("receipt.account.batch", (await ChangeAsync(fixture, scope, move)).ValidationErrors!["receipt"][0]);
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO ordinary_receipt_accounts(community,property,receipt,version,request_id,account,previous_account,reason,actor)
            VALUES ($1,$2,$3,1,gen_random_uuid(),$4,$5,'Directe',$6)
            """, scope.Community, scope.Property, scope.Ordinary, accounts.Reserve, accounts.Collection, scope.Admin)));
        await using (var db = fixture.Context())
            Assert.Null((await new SepaBatchRepository(db, new At(Today))
                .CancelAsync(scope.Community, scope.Admin, batch, 1, "Prova", default)).Error);
        Assert.Null(Assert.Single((await PendingAsync(fixture, scope)).Items).Blocker);

        // After the move, only a credit on the new account settles the quota; a partial payment then blocks further moves.
        Assert.Equal(1, (await ChangeAsync(fixture, scope, move)).Value);
        var remaining = await ScalarAsync<string>(connection,
            "SELECT remaining::text FROM receipt_balances WHERE community=$1 AND id=$2", scope.Community, scope.Ordinary);
        await using (var db = fixture.Context())
        {
            var collections = new CollectionRepository(db);
            PaymentInput Pay() => new(Guid.NewGuid(), 0,
                [new(scope.Ordinary, scope.Property, SepaBatchService.Ordinary, 1, "10.00", remaining)]);
            var old = await CollectionFixtures.ImportAsync(db,
                await db.BankAccounts.SingleAsync(b => b.Id == accounts.Collection), "10.00", "Quota antiga");
            Assert.Equal(Failure.Conflict, (await collections.AllocateAsync(old, scope.Admin, Pay(), default)).Error);
            var fresh = await CollectionFixtures.ImportAsync(db,
                await db.BankAccounts.SingleAsync(b => b.Id == accounts.Reserve), "10.00", "Quota parcial");
            Assert.Null((await collections.AllocateAsync(fresh, scope.Admin, Pay(), default)).Error);
        }
        Assert.Equal("receipt.account.paid", (await ChangeAsync(fixture, scope,
            new(Guid.NewGuid(), 1, accounts.Collection, "Tornar", true))).ValidationErrors!["receipt"][0]);

        // A quota in a closed financial year keeps its account.
        var other = await SeedAsync(fixture);
        var otherAccounts = await MoveProfileAsync(fixture, other);
        await ExecuteAsync(connection, """
            INSERT INTO financial_year_closures (community,start_date,end_date,version,request_id,fingerprint,agreement,actor,review,ledger)
            VALUES ($1,'2027-01-01','2027-12-31',1,gen_random_uuid(),repeat('0',64),'Acta fictícia',$2,'{}','{}')
            """, other.Community, other.Admin);
        var closed = await Assert.ThrowsAnyAsync<Exception>(() => ChangeAsync(fixture, other,
            new(Guid.NewGuid(), 0, otherAccounts.Reserve, "Tancat", true)));
        Assert.Equal("P4701", Assert.IsType<PostgresException>(closed.GetBaseException()).SqlState);
        Assert.Equal(0L, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM ordinary_receipt_accounts WHERE community=$1", other.Community));
    }

    [PostgresFact]
    public async Task OtherCommunitiesResidentsAndRevokedAdministratorsCannotReadOrMoveQuotas()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var other = await SeedAsync(fixture);
        var accounts = await MoveProfileAsync(fixture, scope);
        var move = new ReceiptAccountInput(Guid.NewGuid(), 0, accounts.Reserve, "Compte nou", true);

        Assert.Equal(Failure.NotFound, (await ChangeAsync(fixture, scope, move, other.Admin)).Error);
        Assert.Equal(Failure.NotFound, (await ChangeAsync(fixture, other, move, receipt: scope.Ordinary)).Error);
        await using (var db = fixture.Context())
        {
            Assert.Equal(Failure.NotFound, (await Service(db, other.Admin).PendingAsync(scope.Community, default)).Error);
            Assert.Equal(Failure.NotFound, (await Service(db, other.Admin).HistoryAsync(scope.Community, scope.Ordinary, default)).Error);
            Assert.Equal(Failure.NotFound, (await Service(db, scope.Admin).HistoryAsync(other.Community, scope.Ordinary, default)).Error);
        }
        // An account of another community is not a valid target.
        await using (var db = fixture.Context())
        {
            var foreign = await db.BankAccounts.Where(b => b.CommunityId == other.Community).Select(b => b.Id).FirstAsync();
            Assert.Equal("receipt.account.target.invalid",
                (await ChangeAsync(fixture, scope, move with { AccountId = foreign })).ValidationErrors!["accountId"][0]);
        }

        var revoked = await SepaBatchSaveTests.RevokeWhileWritingAsync(fixture, scope, () => ChangeAsync(fixture, scope, move));
        Assert.Equal(Failure.NotFound, revoked.Error);
        await using var connection = await OpenAsync(fixture);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM ordinary_receipt_accounts"));
    }

    [PostgresFact]
    public async Task AdministratorsListMoveAndReadTheHistoryOverHttp()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var accounts = await MoveProfileAsync(fixture, scope);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        await SepaBatchSaveTests.CreateUsersAsync(factory, scope, password);
        using var admin = await SepaBatchSaveTests.LoginAsync(factory, "batch-admin@example.test", password);
        using var resident = await SepaBatchSaveTests.LoginAsync(factory, "batch-resident@example.test", password);
        var root = $"/api/communities/{scope.Community}/receipts/ordinary";
        var path = $"{root}/{scope.Ordinary}/accounts";

        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync($"{root}/accounts/pending")).StatusCode);
        using (var pending = await admin.GetAsync($"{root}/accounts/pending"))
        {
            pending.EnsureSuccessStatusCode();
            Assert.True(pending.Headers.CacheControl!.NoStore);
            var body = await pending.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(accounts.Reserve, body.GetProperty("profileAccountId").GetGuid());
            Assert.Equal(scope.Ordinary, body.GetProperty("items")[0].GetProperty("id").GetGuid());
        }

        var input = new { requestId = Guid.NewGuid(), version = 0, accountId = accounts.Reserve, reason = "Compte nou", confirmed = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SepaBatchSaveTests.SendAsync(resident, path, input)).StatusCode);
        await SepaBatchSaveTests.AssertInvalidAsync(admin, path, input with { confirmed = false }, "confirmed",
            "receipt.account.confirmation.required");
        await SepaBatchSaveTests.AssertInvalidAsync(admin, path, input with { reason = " " }, "reason", "receipt.account.reason.invalid");
        using (var moved = await SepaBatchSaveTests.SendAsync(admin, path, input))
        {
            moved.EnsureSuccessStatusCode();
            Assert.Equal(1, await moved.Content.ReadFromJsonAsync<int>());
        }
        Assert.Equal(HttpStatusCode.Conflict,
            (await SepaBatchSaveTests.SendAsync(admin, path, input with { requestId = Guid.NewGuid() })).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(path)).StatusCode);
        var history = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal([1, 0], history.EnumerateArray().Select(h => h.GetProperty("version").GetInt32()));
        Assert.Equal("Compte nou", history[0].GetProperty("reason").GetString());
    }
}
