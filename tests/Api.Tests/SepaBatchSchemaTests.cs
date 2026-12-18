using ComunitApp.Application.Allocation;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Dues;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

// Database guarantees for saved SEPA batches; the write endpoints rely on them.
public sealed class SepaBatchSchemaTests
{
    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    internal sealed record Scope(Guid Community, Guid Admin, Guid Property, Guid Ordinary, Guid Assessment, Guid Mandate);

    internal static readonly DateOnly Start = new(2027, 1, 1);

    // One community with an issued monthly quota, an assessment receipt, a mandate and creditor profile version 1.
    internal static async Task<Scope> SeedAsync(ContractDatabase fixture, ComunitApp.Infrastructure.Collections.SepaIbanProtection? protection = null,
        string creditorIban = "ES1421000418409090909033")
    {
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var home = new Property(community, Guid.NewGuid(), "1-1", PropertyKind.Residential);
        var category = new ExpenseCategory(community, Guid.NewGuid(), "Aigua", null);
        var bank = new BankAccount(community, Guid.NewGuid(), "Cobrament", admin, now);
        var reserve = new BankAccount(community, Guid.NewGuid(), "Reserva", admin, now);
        // The fictitious holder exercises the agreed SEPA transliterations in every batch test.
        var person = new Person(community, Guid.NewGuid(), "Marcel\u00B7lí Fictici & Fills", null);
        var ownership = new Ownership(community, Guid.NewGuid(), home.Id, person.Id, new(2020, 1, 1), admin, now);
        db.Users.Add(new ApplicationUser { Id = admin });
        db.Communities.Add(new Community(community, "A", "Europe/Madrid"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, admin, true));
        db.Properties.Add(home);
        db.ExpenseCategories.Add(category);
        db.People.Add(person);
        db.Ownerships.Add(ownership);
        db.BankAccounts.AddRange(bank, reserve);
        await db.SaveChangesAsync();

        var account = new SignedIn(admin);
        var budgets = new BudgetRepository(db);
        var budgetService = new BudgetService(account, new CommunityAccessPolicy(new CommunityRepository(db), account), budgets);
        var calculator = new DuesPreviewService(account, budgetService,
            new AllocationRuleService(new AllocationRuleRepository(db), account, TimeProvider.System),
            new BankAccountRepository(db), TimeProvider.System);
        var rule = Guid.NewGuid();
        Assert.Equal(AllocationWriteStatus.Updated, await new AllocationRuleRepository(db).AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), 1, "Totes", AllocationMethod.Equal, null, [home.Id], "Acord", admin, now),
            0, admin, default));
        await budgets.SaveAsync(community, Start,
            new DraftBudget(new(2027, 12, 31), 0, "10.000000", [new(category.Id, "1200.00")]), admin, default);
        await budgets.ApproveAsync(community, Start, new(1, Start, Start, "Acta 1", null), admin, default);
        var settings = new DuesPreviewInput(Start, 2, new(2027, 1, 5), bank.Id, reserve.Id, [new(category.Id, rule)]);
        Assert.Equal(1, (await new DuesSettingsService(account, budgetService, calculator, new DuesSettingsRepository(db))
            .SaveAsync(community, new(0, settings), default)).Value);
        var dues = new MonthlyDuesService(account, new MonthlyDuesRepository(db), new DuesSettingsRepository(db),
            calculator, new ReceiptRepository(db), TimeProvider.System);
        var month = new DueMonthInput(Start, 2, settings.DueDate);
        var review = Assert.IsType<DueMonthReview>((await dues.ReviewAsync(community, month, default)).Value);
        var confirmed = await dues.ConfirmAsync(community, new(month, review.ReviewToken, [new(home.Id, ownership.Id)]), default);
        Assert.Null(confirmed.Error);
        var issued = await dues.IssueReceiptsAsync(community, confirmed.Value, default);
        Assert.Null(issued.Error);
        var quota = Assert.Single(issued.Value!.Properties).Receipt!;
        var assessment = (await new ReceiptRepository(db).RecordAsync(community, home.Id, admin, null,
            new("Derrama fictícia", new(2027, 2, 1), "100", ownership.Id, 0, null), default)).Value!;

        var mandate = Guid.NewGuid();
        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaMandates" ("CommunityId","Id","PersonId","CreditorIdentifier","Reference","SignedOn",
                "ProtectedIban","IbanEnding","EvidenceReference","CreatedBy","CreatedAt")
            VALUES ($1,$2,$3,'ES37000A00000000',$4,$5,$6,'9022','Arxiu fictici',$7,now())
            """, community, mandate, person.Id, "M-" + mandate.ToString("N")[..8], new DateOnly(2026, 12, 1),
            protection?.Protect(community, mandate, "ES4421000418499090909022") ?? new byte[53], admin);
        await ExecuteAsync(connection, """
            INSERT INTO sepa_mandate_holders (community,mandate,version,request_id,name,evidence,actor)
            VALUES ($1,$2,1,$2,$3,'Arxiu fictici',$4)
            """, community, mandate, person.Name, admin);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName",
                "CreditorIdentifier","ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            VALUES ($1,1,$2,'Comunitat fictícia','ES37000A00000000',$3,$5,$4,now())
            """, community, bank.Id, protection?.ProtectCreditorAccount(community, bank.Id, creditorIban) ?? new byte[53], admin, creditorIban[^4..]);
        return new(community, admin, home.Id, quota.Id, assessment.Id, mandate);
    }

    internal static async Task<NpgsqlConnection> OpenAsync(ContractDatabase fixture)
    {
        var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    internal static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params object?[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, params object?[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
        return (T)(await command.ExecuteScalarAsync())!;
    }

    internal static async Task<string?> StateAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (PostgresException error)
        {
            return error.SqlState;
        }
    }

    private static async Task<Guid> BatchAsync(NpgsqlConnection connection, Scope scope, int profileVersion = 1,
        DateOnly? from = null, DateOnly? to = null)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)
            """, scope.Community, id, Guid.NewGuid(), new byte[32], profileVersion, from ?? Start,
            to ?? new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 10), scope.Admin);
        return id;
    }

    private static async Task<Guid> LineAsync(NpgsqlConnection connection, Guid community, Guid batch, Guid property,
        Guid? ordinary, Guid? assessment, Guid mandate, int version = 1, decimal amount = 100m)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(connection, """
            INSERT INTO sepa_batch_lines (community,id,batch,property,ordinary,assessment,receipt_version,payer_name,mandate,amount)
            VALUES ($1,$2,$3,$4,$5::uuid,$6::uuid,$7,'Titular fictici',$8,$9)
            """, community, id, batch, property, ordinary, assessment, version, mandate, amount);
        return id;
    }

    private static Task<Guid> OrdinaryAsync(NpgsqlConnection connection, Scope scope, Guid batch, int version = 1) =>
        LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, null, scope.Mandate, version);

    private static Task<Guid> AssessmentAsync(NpgsqlConnection connection, Scope scope, Guid batch, int version = 1) =>
        LineAsync(connection, scope.Community, batch, scope.Property, null, scope.Assessment, scope.Mandate, version);

    [PostgresFact]
    public async Task ConcurrentBatchesReserveEachReceiptOnceWhateverItsVersion()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        await using var connection = await OpenAsync(fixture);

        var first = await BatchAsync(connection, scope);
        await OrdinaryAsync(connection, scope, first);
        await AssessmentAsync(connection, scope, first);
        var second = await BatchAsync(connection, scope);
        Assert.Equal("23505", await StateAsync(() => OrdinaryAsync(connection, scope, second, version: 2)));
        Assert.Equal("23505", await StateAsync(() => AssessmentAsync(connection, scope, second)));
        Assert.Equal("23505", await StateAsync(() => OrdinaryAsync(connection, scope, first)));

        await ExecuteAsync(connection, "UPDATE sepa_batch_lines SET released_at=now() WHERE community=$1", scope.Community);
        async Task<bool> ReserveAsync()
        {
            await using var own = await OpenAsync(fixture);
            await using var transaction = await own.BeginTransactionAsync();
            var batch = await BatchAsync(own, scope);
            var state = await StateAsync(async () =>
            {
                await OrdinaryAsync(own, scope, batch);
                await Task.Delay(200);
                await transaction.CommitAsync();
            });
            Assert.Contains(state, new string?[] { null, "23505" });
            return state is null;
        }
        Assert.Single(await Task.WhenAll(ReserveAsync(), ReserveAsync()), saved => saved);
        Assert.Equal(1L, await ScalarAsync<long>(connection, """
            SELECT count(*) FROM sepa_batch_lines WHERE community=$1 AND ordinary=$2 AND released_at IS NULL
            """, scope.Community, scope.Ordinary));
        Assert.Equal(3L, await ScalarAsync<long>(connection, "SELECT count(*) FROM sepa_batches WHERE community=$1", scope.Community));
    }

    [PostgresFact]
    public async Task LinesStayImmutableExceptForASingleRelease()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        await using var connection = await OpenAsync(fixture);
        var batch = await BatchAsync(connection, scope);
        var line = await OrdinaryAsync(connection, scope, batch);

        Task<string?> Update(string assignment) => StateAsync(() => ExecuteAsync(connection,
            $"UPDATE sepa_batch_lines SET {assignment} WHERE community=$1 AND id=$2", scope.Community, line));
        Assert.Equal("23514", await Update("amount=1"));
        Assert.Equal("23514", await Update("released_at=now(), amount=1"));
        Assert.Equal("23514", await Update("released_at=now(), payer_name='Una altra persona'"));
        Assert.Null(await Update("released_at=now()"));
        Assert.Equal("23514", await Update("released_at=NULL"));
        Assert.Equal("23514", await Update("released_at=now() + interval '1 day'"));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "DELETE FROM sepa_batch_lines WHERE community=$1 AND id=$2", scope.Community, line)));

        var next = await BatchAsync(connection, scope);
        await OrdinaryAsync(connection, scope, next);
        Assert.Equal(2L, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_batch_lines WHERE community=$1 AND ordinary=$2", scope.Community, scope.Ordinary));
    }

    [PostgresFact]
    public async Task LinesReferenceOnlyReceiptsMandatesAndProfilesOfTheirOwnCommunity()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var other = await SeedAsync(fixture);
        await using var connection = await OpenAsync(fixture);
        var batch = await BatchAsync(connection, scope);

        Assert.Equal("23503", await StateAsync(() => BatchAsync(connection, scope, profileVersion: 2)));
        Assert.Equal("23503", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, other.Property, other.Ordinary, null, scope.Mandate)));
        Assert.Equal("23503", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, other.Property, null, other.Assessment, scope.Mandate)));
        Assert.Equal("23503", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, null, other.Mandate)));
        Assert.Equal("23503", await StateAsync(() =>
            LineAsync(connection, other.Community, batch, other.Property, other.Ordinary, null, other.Mandate)));
        Assert.Equal("23503", await StateAsync(() => AssessmentAsync(connection, scope, batch, version: 2)));
        Assert.Equal("23503", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, other.Property, scope.Ordinary, null, scope.Mandate)));

        Assert.Equal("23514", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, null, null, scope.Mandate)));
        Assert.Equal("23514", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, scope.Assessment, scope.Mandate)));
        Assert.Equal("23514", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, null, scope.Mandate, amount: 0m)));
        Assert.Equal("23514", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, null, scope.Mandate, amount: 1.001m)));
        Assert.Equal("23514", await StateAsync(() =>
            LineAsync(connection, scope.Community, batch, scope.Property, scope.Ordinary, null, scope.Mandate, version: 0)));
        Assert.Equal("23514", await StateAsync(() =>
            BatchAsync(connection, scope, from: new(2027, 3, 1), to: new(2027, 2, 28))));

        await OrdinaryAsync(connection, scope, batch);
        await AssessmentAsync(connection, scope, batch);
        Assert.Equal(2L, await ScalarAsync<long>(connection,
            "SELECT count(*) FROM sepa_batch_lines WHERE community=$1 AND batch=$2", scope.Community, batch));
    }

    [PostgresFact]
    public async Task BatchHistoryIsAppendOnlyAndGivesTheCurrentState()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        await using var connection = await OpenAsync(fixture);
        var batch = await BatchAsync(connection, scope);

        Task<string?> Event(int version, string kind, string? reason) => StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO sepa_batch_events (community,batch,version,kind,reason,actor) VALUES ($1,$2,$3,$4,$5::text,$6)
            """, scope.Community, batch, version, kind, reason, scope.Admin));
        Assert.Equal("23514", await Event(1, "Cancelled", "Error de dates"));
        Assert.Equal("23514", await Event(1, "Created", "Motiu"));
        Assert.Null(await Event(1, "Created", null));
        Assert.Equal("23505", await Event(1, "Created", null));
        Assert.Equal("23514", await Event(2, "Created", null));
        Assert.Equal("23514", await Event(2, "Cancelled", null));
        Assert.Equal("23514", await Event(2, "Cancelled", "   "));
        Assert.Equal("23514", await Event(2, "Submitted", null));
        Assert.Equal("Draft", await ScalarAsync<string>(connection,
            "SELECT state FROM sepa_batch_states WHERE community=$1 AND batch=$2", scope.Community, batch));
        Assert.Null(await Event(2, "Cancelled", "Error de dates"));
        Assert.Equal("23505", await Event(2, "Cancelled", "Segon intent"));
        Assert.Equal(("Cancelled", 2), (await ScalarAsync<string>(connection,
            "SELECT state FROM sepa_batch_states WHERE community=$1 AND batch=$2", scope.Community, batch),
            await ScalarAsync<int>(connection,
            "SELECT version FROM sepa_batch_states WHERE community=$1 AND batch=$2", scope.Community, batch)));

        foreach (var sql in new[]
        {
            "UPDATE sepa_batch_events SET reason='Canviat' WHERE community=$1 AND batch=$2",
            "DELETE FROM sepa_batch_events WHERE community=$1 AND batch=$2",
            "UPDATE sepa_batches SET collection_date=collection_date + 1 WHERE community=$1 AND id=$2",
            "DELETE FROM sepa_batches WHERE community=$1 AND id=$2",
        })
            Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, sql, scope.Community, batch)));

        var duplicate = await ScalarAsync<Guid>(connection, "SELECT request_id FROM sepa_batches WHERE community=$1 AND id=$2",
            scope.Community, batch);
        Assert.Equal("23505", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO sepa_batches (community,id,request_id,request_hash,profile_version,period_from,period_to,collection_date,actor)
            VALUES ($1,$2,$3,$4,1,$5,$5,$5,$6)
            """, scope.Community, Guid.NewGuid(), duplicate, new byte[32], Start, scope.Admin)));
    }
}
