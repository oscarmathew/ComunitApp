using System.Security.Cryptography;
using ComunitApp.Application.Allocation;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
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
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SepaBatchPreviewTests
{
    private const string Creditor = "ES37000A00000000";
    private const string OtherCreditor = "ES54000B00000001";
    private const string SellerIban = "ES1421000418409090909033";
    private const string BuyerIban = "ES4421000418499090909022";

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

    private static SepaIbanProtection Protection()
    {
        var config = new ConfigurationManager();
        config[SepaIbanProtection.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return new(config);
    }

    private static SepaMandateRepository Mandates(CommunityDbContext db) => new(db, Protection());

    private static async Task<Guid> MandateAsync(SepaMandateRepository mandates, Guid community, Guid actor, Guid person,
        string creditor, string reference, DateOnly signedOn, string iban = BuyerIban, string holder = "Titular fictici")
    {
        var id = Guid.NewGuid();
        var saved = await mandates.RegisterAsync(community, actor,
            new(id, person, creditor, reference, signedOn, iban, "Arxiu fictici", holder),
            new(2027, 3, 2, 12, 0, 0, TimeSpan.Zero), default);
        Assert.Null(saved.Error);
        return id;
    }

    private static async Task<SepaBatchPreview> PreviewAsync(CommunityDbContext db, DateTimeOffset now, Guid community,
        Guid actor, SepaBatchQuery query)
    {
        var outcome = await new SepaBatchPreviewRepository(db, new At(now)).ReadAsync(community, actor, query, default);
        Assert.Null(outcome.Error);
        return outcome.Value!;
    }

    [PostgresFact]
    public async Task PreviewFollowsThePayerOwnershipAndTheRemainingBalanceOfEachCurrentReceipt()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var home = new Property(community, Guid.NewGuid(), "1-1", PropertyKind.Residential);
        var category = new ExpenseCategory(community, Guid.NewGuid(), "Aigua", null);
        var bank = new BankAccount(community, Guid.NewGuid(), "Cobrament", admin, now);
        var reserve = new BankAccount(community, Guid.NewGuid(), "Reserva", admin, now);
        var seller = new Person(community, Guid.NewGuid(), "Marta Vila", null);
        var buyer = new Person(community, Guid.NewGuid(), "Marta Vila Puig", null);
        var start = new DateOnly(2027, 1, 1);
        var old = new Ownership(community, Guid.NewGuid(), home.Id, seller.Id, new(2020, 1, 1), admin, now);
        old.End(new(2027, 1, 14), admin, now);
        var next = new Ownership(community, Guid.NewGuid(), home.Id, buyer.Id, new(2027, 1, 15), admin, now);

        db.Users.Add(new ApplicationUser { Id = admin });
        db.Communities.Add(new Community(community, "A", "Europe/Madrid"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, admin, true));
        db.Properties.Add(home);
        db.ExpenseCategories.Add(category);
        db.People.AddRange(seller, buyer);
        db.Ownerships.AddRange(old, next);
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
        var draft = new DraftBudget(new(2027, 12, 31), 0, "10.000000", [new(category.Id, "1200.00")]);
        await budgets.SaveAsync(community, start, draft, admin, default);
        await budgets.ApproveAsync(community, start, new(1, start, start, "Acta 1", null), admin, default);
        var settingsInput = new DuesPreviewInput(start, 2, new(2027, 1, 5), bank.Id, reserve.Id, [new(category.Id, rule)]);
        Assert.Equal(1, (await new DuesSettingsService(account, budgetService, calculator, new DuesSettingsRepository(db))
            .SaveAsync(community, new(0, settingsInput), default)).Value);
        var dues = new MonthlyDuesService(account, new MonthlyDuesRepository(db), new DuesSettingsRepository(db),
            calculator, new ReceiptRepository(db), TimeProvider.System);
        var month = new DueMonthInput(start, 2, settingsInput.DueDate);
        var review = Assert.IsType<DueMonthReview>((await dues.ReviewAsync(community, month, default)).Value);
        var confirmed = await dues.ConfirmAsync(community, new(month, review.ReviewToken, [new(home.Id, next.Id)]), default);
        Assert.Equal((null, null), (confirmed.Error, confirmed.ValidationErrors));
        var monthId = confirmed.Value;
        var issuedMonth = await dues.IssueReceiptsAsync(community, monthId, default);
        Assert.Equal((null, null), (issuedMonth.Error, issuedMonth.ValidationErrors));
        var quota = Assert.Single(issuedMonth.Value!.Properties).Receipt!;

        var assessment = (await new ReceiptRepository(db).RecordAsync(community, home.Id, admin, null,
            new("Derrama façana", new(2027, 2, 1), "100", next.Id, 0, null), default)).Value!;
        var mandates = Mandates(db);
        var outgoing = await MandateAsync(mandates, community, admin, seller.Id, Creditor, "MANDAT-SORTINT", new(2026, 6, 1), SellerIban);
        var incoming = await MandateAsync(mandates, community, admin, buyer.Id, Creditor, "MANDAT-ENTRANT", new(2027, 1, 20));

        var clock = new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var query = new SepaBatchQuery(Creditor, start, new(2027, 2, 28), new(2027, 3, 10));
        Task<SepaBatchPreview> Read() => PreviewAsync(db, clock, community, admin, query);
        void AssertRows(SepaBatchPreview preview, params (string Kind, string Payer, string Mandate, string Amount)[] expected)
        {
            Assert.Equal(expected, preview.Items.Select(row => (row.Kind, row.PayerName, row.MandateReference!, row.Amount)));
            Assert.All(preview.Items, row => Assert.Null(row.Blocker));
            Assert.Equal(preview.Items.Count, preview.Items.DistinctBy(row => (row.Kind, row.Property, row.Id)).Count());
            Assert.Equal(expected.Length, preview.ReadyCount);
            Assert.Equal(0, preview.BlockedCount);
            Assert.Equal(expected.Sum(row => decimal.Parse(row.Amount, System.Globalization.CultureInfo.InvariantCulture)),
                decimal.Parse(preview.Total, System.Globalization.CultureInfo.InvariantCulture));
        }

        var issued = await Read();
        AssertRows(issued, ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"),
            ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "100.00"));
        Assert.Equal([quota.Id, assessment.Id], issued.Items.Select(row => row.Id));
        Assert.All(issued.Items, row => Assert.Equal("•••• 9022", row.MaskedIban));
        Assert.All(issued.Items, row => Assert.Null(row.IssuedAmount));
        Assert.Equal(new (int, Guid?)[] { (1, incoming), (1, incoming) }, issued.Items.Select(row => (row.Version, row.MandateId)));
        Assert.Null(issued.ProfileVersion);

        var changes = new OrdinaryChangeService(account, new OrdinaryChangeRepository(db, new ReceiptRepository(db)));
        Task<Outcome<int>> Change(int version, string action, Guid? ownership) =>
            changes.ChangeAsync(community, quota.Id, new(Guid.NewGuid(), version, action, ownership, "Revisió fictícia"), default);
        Assert.Equal(2, (await Change(1, "Correct", old.Id)).Value);
        var corrected = await Read();
        AssertRows(corrected, ("Ordinary", "Marta Vila", "MANDAT-SORTINT", "110.00"),
            ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "100.00"));
        Assert.Equal("•••• 9033", corrected.Items[0].MaskedIban);
        Assert.Equal(new (int, Guid?)[] { (2, outgoing), (1, incoming) }, corrected.Items.Select(row => (row.Version, row.MandateId)));

        Assert.Equal(3, (await Change(2, "Cancel", null)).Value);
        AssertRows(await Read(), ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "100.00"));
        Assert.Equal(4, (await Change(3, "Reissue", next.Id)).Value);
        var reissued = await Read();
        AssertRows(reissued, ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"),
            ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "100.00"));
        Assert.Equal([4, 1], reissued.Items.Select(row => row.Version));

        var settings = new SepaSettingsRepository(db, Protection());
        Assert.Null((await settings.SaveAsync(community, admin,
            new(0, bank.Id, "Comunitat fictícia", Creditor, null, null, SellerIban), now, default)).Error);
        Assert.Equal(1, (await Read()).ProfileVersion);
        Assert.Null((await PreviewAsync(db, clock, community, admin, query with { CreditorIdentifier = OtherCreditor })).ProfileVersion);

        var collections = new CollectionRepository(db);
        var firstCredit = await CollectionFixtures.ImportAsync(db, bank, "60.00", "Primer cobrament");
        Assert.Null((await collections.AllocateAsync(firstCredit, admin, new(Guid.NewGuid(), 0,
            [new(assessment.Id, home.Id, "Assessment", 1, "60.00", "100.00")]), default)).Error);
        var partial = await Read();
        AssertRows(partial, ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"),
            ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "40.00"));
        Assert.Equal([null, "100.00"], partial.Items.Select(row => row.IssuedAmount));

        var secondCredit = await CollectionFixtures.ImportAsync(db, bank, "40.00", "Segon cobrament");
        Assert.Null((await collections.AllocateAsync(secondCredit, admin, new(Guid.NewGuid(), 0,
            [new(assessment.Id, home.Id, "Assessment", 1, "40.00", "40.00")]), default)).Error);
        AssertRows(await Read(), ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"));

        var settlement = Assert.Single((await collections.CandidatesAsync(secondCredit, admin, new(), default)).Value!.History).Id;
        var debit = await CollectionFixtures.ImportAsync(db, bank, "-40.00", "Retorn");
        var key = new DebitKey(community, debit.Batch, debit.Row);
        var returns = new BankReturnRepository(db, new At(clock));
        var returned = new ReturnInput(Guid.NewGuid(), settlement, "Rebut retornat", null, false);
        Assert.Null((await returns.RegisterAsync(key, admin, returned, default)).Error);
        var firstReturn = await ActiveReturnAsync(db, community);
        AssertReturned(await Read(), firstReturn, "Rebut retornat");

        var recollections = new ReturnRecollectionRepository(db);
        Assert.Equal(Failure.NotFound, (await recollections.RecordAsync(community, Guid.NewGuid(), firstReturn, "Revisat", default)).Error);
        Assert.Equal(Failure.NotFound, (await recollections.RecordAsync(Guid.NewGuid(), admin, firstReturn, "Revisat", default)).Error);
        Assert.Equal(Failure.NotFound, (await recollections.RecordAsync(community, admin, Guid.NewGuid(), "Revisat", default)).Error);
        var approved = await recollections.RecordAsync(community, admin, firstReturn, "El banc confirma el compte", default);
        Assert.Null(approved.Error);
        Assert.Equal((firstReturn, "El banc confirma el compte", admin), (approved.Value!.ReturnId, approved.Value.Note, approved.Value.RecordedBy));
        Assert.Null((await recollections.RecordAsync(community, admin, firstReturn, "El banc confirma el compte", default)).Error);
        Assert.Equal(Failure.Conflict, (await recollections.RecordAsync(community, admin, firstReturn, "Una altra nota", default)).Error);
        AssertRows(await Read(), ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"),
            ("Assessment", "Marta Vila Puig", "MANDAT-ENTRANT", "40.00"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE return_recollections SET note='Canviada' WHERE community={community}"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM return_recollections WHERE community={community}"));

        Assert.Null((await returns.CancelAsync(key, admin, returned.RequestId, "Retorn registrat per error", default)).Error);
        AssertRows(await Read(), ("Ordinary", "Marta Vila Puig", "MANDAT-ENTRANT", "110.00"));
        Assert.Equal(Failure.NotFound, (await recollections.RecordAsync(community, admin, firstReturn, "El banc confirma el compte", default)).Error);
        Assert.Equal(Failure.NotFound, (await recollections.RecordAsync(community, admin, firstReturn, "Una altra nota", default)).Error);

        var secondDebit = await CollectionFixtures.ImportAsync(db, bank, "-40.00", "Segon retorn");
        var secondKey = new DebitKey(community, secondDebit.Batch, secondDebit.Row);
        Assert.Null((await returns.RegisterAsync(secondKey, admin,
            new ReturnInput(Guid.NewGuid(), settlement, "Compte sense fons", null, false), default)).Error);
        var secondReturn = await ActiveReturnAsync(db, community);
        Assert.NotEqual(firstReturn, secondReturn);
        AssertReturned(await Read(), secondReturn, "Compte sense fons");

        void AssertReturned(SepaBatchPreview preview, Guid bankReturn, string reason)
        {
            Assert.Equal([quota.Id, assessment.Id], preview.Items.Select(row => row.Id));
            var blocked = preview.Items[1];
            Assert.Equal(("returned", bankReturn, reason, "40.00", "MANDAT-ENTRANT", "100.00"),
                (blocked.Blocker, blocked.ReturnId, blocked.ReturnReason, blocked.Amount, blocked.MandateReference, blocked.IssuedAmount));
            Assert.Null(preview.Items[0].Blocker);
            Assert.Equal((1, 1, "110.00"), (preview.ReadyCount, preview.BlockedCount, preview.Total));
        }
    }

    private static Task<Guid> ActiveReturnAsync(CommunityDbContext db, Guid community) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM current_returns WHERE community={community}").SingleAsync();

    [PostgresFact]
    public async Task PreviewBlocksPayerNamesAndConceptsThatCannotBeWrittenToTheBankFile()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Users.Add(new ApplicationUser { Id = admin });
        db.Communities.Add(new Community(community, "A", "Europe/Madrid"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, admin, true));
        // The SEPA debtor is the mandate holder: the payer name no longer decides, and a legacy mandate has no holder.
        var rows = new (string Property, string Payer, string? Holder)[]
        {
            ("1\u00BA 2\u00AA", "Pagador u", "Marcel\u00B7lí Puig & Fills"),
            ("2-1", "Pagador dos", "Fruites € Verdures"),
            ("3-1", new string('a', 71), "Cònjuge fictici"),
            ("4-1", "Pagador quatre", null),
            ("Local €", "Pagador local", "Titular fictici"),
        };
        var owners = new List<(Property Home, Person Person, Ownership Ownership, string? Holder)>();
        foreach (var (property, payer, holder) in rows)
        {
            var home = new Property(community, Guid.NewGuid(), property, PropertyKind.Residential);
            var person = new Person(community, Guid.NewGuid(), payer, null);
            var ownership = new Ownership(community, Guid.NewGuid(), home.Id, person.Id, new(2020, 1, 1), admin, now);
            db.Properties.Add(home);
            db.People.Add(person);
            db.Ownerships.Add(ownership);
            owners.Add((home, person, ownership, holder));
        }
        await db.SaveChangesAsync();

        var receipts = new ReceiptRepository(db);
        var mandates = Mandates(db);
        foreach (var (home, person, ownership, holder) in owners)
        {
            Assert.Null((await receipts.RecordAsync(community, home.Id, admin, null,
                new("Instal\u00B7lació ascensor", new(2027, 2, 10), "10", ownership.Id, 0, null), default)).Error);
            if (holder is not null)
                await MandateAsync(mandates, community, admin, person.Id, Creditor, "M-" + person.Id.ToString("N")[..8],
                    new(2027, 1, 10), holder: holder);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "SepaMandates" ("CommunityId","Id","PersonId","CreditorIdentifier","Reference","SignedOn",
                        "ProtectedIban","IbanEnding","EvidenceReference","CreatedBy","CreatedAt")
                    VALUES ({community},{Guid.NewGuid()},{person.Id},{Creditor},'M-ANTIC',{new DateOnly(2027, 1, 10)},
                        {new byte[53]},'9022','Arxiu fictici',{admin},now())
                    """);
        }

        var preview = await PreviewAsync(db, new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero), community, admin,
            new SepaBatchQuery(Creditor, new(2027, 2, 1), new(2027, 2, 28), new(2027, 3, 2)));
        Assert.Equal(new (string, string?)[]
        {
            ("1\u00BA 2\u00AA", null),
            ("2-1", "payerName"),
            ("3-1", null),
            ("4-1", "holder"),
            ("Local €", "concept"),
        }, preview.Items.Select(row => (row.PropertyName, row.Blocker)).OrderBy(row => row.PropertyName, StringComparer.Ordinal));
        Assert.Equal((2, 3, "20.00"), (preview.ReadyCount, preview.BlockedCount, preview.Total));
    }

    [PostgresFact]
    public async Task PreviewBlocksUnclearMandatesAndHonoursTheInclusivePeriodAndTheCommunityDay()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.Add(new Community(community, "A", "Europe/Madrid"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true),
            MembershipFixtures.Create(db, community, member));
        var owners = new Dictionary<string, (Property Home, Person Person, Ownership Ownership)>();
        foreach (var name in new[] { "Single", "Other creditor", "Two mandates", "Revoked", "Signed tomorrow" })
        {
            var home = new Property(community, Guid.NewGuid(), $"{owners.Count + 1}-1", PropertyKind.Residential);
            var person = new Person(community, Guid.NewGuid(), name, null);
            var ownership = new Ownership(community, Guid.NewGuid(), home.Id, person.Id, new(2020, 1, 1), admin, now);
            db.Properties.Add(home);
            db.People.Add(person);
            db.Ownerships.Add(ownership);
            owners[name] = (home, person, ownership);
        }
        await db.SaveChangesAsync();

        var receipts = new ReceiptRepository(db);
        async Task Issue(string owner, DateOnly due, string amount)
        {
            var (home, _, ownership) = owners[owner];
            Assert.Null((await receipts.RecordAsync(community, home.Id, admin, null,
                new("Derrama " + due, due, amount, ownership.Id, 0, null), default)).Error);
        }
        foreach (var due in new DateOnly[] { new(2027, 1, 31), new(2027, 2, 1), new(2027, 2, 28), new(2027, 3, 1) })
            await Issue("Single", due, "10");
        foreach (var owner in new[] { "Other creditor", "Two mandates", "Revoked" })
            await Issue(owner, new(2027, 2, 10), "20");
        await Issue("Signed tomorrow", new(2027, 2, 10), "5");

        var mandates = Mandates(db);
        var signed = new DateOnly(2027, 1, 10);
        await MandateAsync(mandates, community, admin, owners["Single"].Person.Id, Creditor, "M-SINGLE", signed);
        await MandateAsync(mandates, community, admin, owners["Other creditor"].Person.Id, OtherCreditor, "M-OTHER", signed);
        await MandateAsync(mandates, community, admin, owners["Two mandates"].Person.Id, Creditor, "M-TWO-1", signed);
        await MandateAsync(mandates, community, admin, owners["Two mandates"].Person.Id, Creditor, "M-TWO-2", signed);
        var revoked = await MandateAsync(mandates, community, admin, owners["Revoked"].Person.Id, Creditor, "M-REVOKED", signed);
        Assert.Null((await mandates.RevokeAsync(community, admin, revoked, "Baixa",
            new DateTimeOffset(2027, 3, 2, 13, 0, 0, TimeSpan.Zero), default)).Error);
        await MandateAsync(mandates, community, admin, owners["Signed tomorrow"].Person.Id, Creditor, "M-TOMORROW", new(2027, 3, 2));

        // 22:30 UTC is still 1 March in Madrid; 23:30 UTC is already 2 March.
        var lateEvening = new DateTimeOffset(2027, 3, 1, 22, 30, 0, TimeSpan.Zero);
        var afterMidnight = lateEvening.AddHours(1);
        var february = new SepaBatchQuery(Creditor, new(2027, 2, 1), new(2027, 2, 28), new(2027, 3, 1));
        var before = await PreviewAsync(db, lateEvening, community, admin, february);
        Assert.Equal(new (string, DateOnly, string?, string)[]
        {
            ("1-1", new(2027, 2, 1), null, "10.00"),
            ("2-1", new(2027, 2, 10), "missing", "20.00"),
            ("3-1", new(2027, 2, 10), "ambiguous", "20.00"),
            ("4-1", new(2027, 2, 10), "missing", "20.00"),
            ("5-1", new(2027, 2, 10), "missing", "5.00"),
            ("1-1", new(2027, 2, 28), null, "10.00"),
        }, before.Items.Select(row => (row.PropertyName, row.DueDate, row.Blocker, row.Amount)));
        Assert.All(before.Items.Where(row => row.Blocker is not null),
            row => Assert.True(row.MandateReference is null && row.MaskedIban is null && row.MandateId is null));
        Assert.All(before.Items.Where(row => row.Blocker is null), row => Assert.NotNull(row.MandateId));
        Assert.Equal((2, 4, "20.00"), (before.ReadyCount, before.BlockedCount, before.Total));

        var repository = new SepaBatchPreviewRepository(db, new At(afterMidnight));
        var expired = await repository.ReadAsync(community, admin, february, default);
        Assert.Equal(Failure.Invalid, expired.Error);
        Assert.Equal(["sepa.batch.collectionDate.invalid"], expired.ValidationErrors!["collectionDate"]);
        Assert.Null(expired.Value);
        var after = await PreviewAsync(db, afterMidnight, community, admin, february with { CollectionDate = new(2027, 3, 2) });
        Assert.Null(after.Items.Single(row => row.PropertyName == "5-1").Blocker);
        Assert.Equal((3, 3, "25.00"), (after.ReadyCount, after.BlockedCount, after.Total));

        var empty = await PreviewAsync(db, lateEvening, community, admin, february with { From = new(2027, 2, 11), To = new(2027, 2, 27) });
        Assert.Empty(empty.Items);
        Assert.Equal((0, 0, "0.00"), (empty.ReadyCount, empty.BlockedCount, empty.Total));
        var otherCreditor = await PreviewAsync(db, lateEvening, community, admin, february with { CreditorIdentifier = OtherCreditor });
        Assert.Equal("M-OTHER", Assert.Single(otherCreditor.Items, row => row.Blocker is null).MandateReference);

        var preview = new SepaBatchPreviewRepository(db, new At(lateEvening));
        Assert.Equal(Failure.NotFound, (await preview.ReadAsync(community, member, february, default)).Error);
        Assert.Equal(Failure.NotFound, (await preview.ReadAsync(Guid.NewGuid(), admin, february, default)).Error);
        SepaBatchPreviewService Service(Guid user)
        {
            var account = new SignedIn(user);
            return new(preview, new CommunityAccessPolicy(new CommunityRepository(db), account), account);
        }
        Assert.Equal(Failure.NotFound, (await Service(member).ReadAsync(community, february, default)).Error);
        foreach (var (invalid, field) in new[]
        {
            (february with { CreditorIdentifier = "ES38000A00000000" }, "creditorIdentifier"),
            (february with { From = default }, "dates"),
            (february with { From = new(2027, 3, 1) }, "dates"),
            (february with { To = new(2027, 3, 2) }, "dates"),
        })
        {
            var outcome = await Service(admin).ReadAsync(community, invalid, default);
            Assert.Equal(Failure.Invalid, outcome.Error);
            Assert.True(outcome.ValidationErrors!.ContainsKey(field));
        }
    }

    [PostgresFact]
    public async Task PreviewReturnsFiveThousandReceiptsAndRejectsOneMoreWithoutPartialTotals()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var home = new Property(community, Guid.NewGuid(), "1-1", PropertyKind.Residential);
        var person = new Person(community, Guid.NewGuid(), "Titular fictici", null);
        var ownership = new Ownership(community, Guid.NewGuid(), home.Id, person.Id, new(2020, 1, 1), admin, now);
        db.Users.Add(new ApplicationUser { Id = admin });
        db.Communities.Add(new Community(community, "A", "Europe/Madrid"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, admin, true));
        db.Properties.Add(home);
        db.People.Add(person);
        db.Ownerships.Add(ownership);
        await db.SaveChangesAsync();
        await MandateAsync(Mandates(db), community, admin, person.Id, Creditor, "M-VOLUM", new(2027, 1, 1));

        // Seeding thousands of receipts through the repository one by one would dominate the suite.
        async Task SeedAsync(int from, int to) => await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO assessment_receipts (community,property,id,version,reference,due_date,amount,ownership,payer_name,actor)
            SELECT {community},{home.Id},gen_random_uuid(),1,'Derrama ' || n,{new DateOnly(2027, 2, 1)},1.00,
                {ownership.Id},{person.Name},{admin}
            FROM generate_series({from},{to}) n
            """);
        await SeedAsync(1, 5000);
        var query = new SepaBatchQuery(Creditor, new(2027, 2, 1), new(2027, 2, 1), new(2027, 3, 1));
        var clock = new DateTimeOffset(2027, 2, 15, 10, 0, 0, TimeSpan.Zero);
        var full = await PreviewAsync(db, clock, community, admin, query);
        Assert.Equal(5000, full.Items.Count);
        Assert.Equal((5000, 0, "5000.00"), (full.ReadyCount, full.BlockedCount, full.Total));

        await SeedAsync(5001, 5001);
        var tooMany = await new SepaBatchPreviewRepository(db, new At(clock)).ReadAsync(community, admin, query, default);
        Assert.Equal(Failure.Invalid, tooMany.Error);
        Assert.Equal(["sepa.batch.tooMany"], tooMany.ValidationErrors!["dates"]);
        Assert.Null(tooMany.Value);
    }
}
