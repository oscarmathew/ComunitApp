using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Governance;
using ComunitApp.Domain.Expenses;
using ComunitApp.Domain.People;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Ownerships;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure;

public sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<ComunitApp.Domain.Expenses.Expense> Expenses => Set<ComunitApp.Domain.Expenses.Expense>();
    public DbSet<StatementImportProfile> StatementImportProfiles => Set<StatementImportProfile>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<SepaMandate> SepaMandates => Set<SepaMandate>();
    public DbSet<SepaCreditorProfile> SepaCreditorProfiles => Set<SepaCreditorProfile>();
    public DbSet<StatementBatch> StatementBatches => Set<StatementBatch>();
    public DbSet<StatementImportRow> StatementRows => Set<StatementImportRow>();
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
    public DbSet<Community> Communities => Set<Community>();
    public DbSet<CommunitySetup> CommunitySetups => Set<CommunitySetup>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.BudgetEntryRecord> BudgetEntries => Set<ComunitApp.Infrastructure.ReadModels.BudgetEntryRecord>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.DuesSettingRecord> DuesSettings => Set<ComunitApp.Infrastructure.ReadModels.DuesSettingRecord>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.TreasuryClosingRecord> TreasuryClosings => Set<ComunitApp.Infrastructure.ReadModels.TreasuryClosingRecord>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.CreditTotalRecord> CreditTotals => Set<ComunitApp.Infrastructure.ReadModels.CreditTotalRecord>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.DebitTotalRecord> DebitTotals => Set<ComunitApp.Infrastructure.ReadModels.DebitTotalRecord>();
    public DbSet<ComunitApp.Infrastructure.ReadModels.CurrentReturnRecord> CurrentReturns => Set<ComunitApp.Infrastructure.ReadModels.CurrentReturnRecord>();
    public DbSet<CommunityAccessAudit> CommunityAccessAudits => Set<CommunityAccessAudit>();
    public DbSet<ArchiveAudit> ArchiveAudits => Set<ArchiveAudit>();
    public DbSet<CommunityMembership> CommunityMemberships => Set<CommunityMembership>();

    public DbSet<CommunityInvitation> CommunityInvitations => Set<CommunityInvitation>();

    public DbSet<BoardRevision> BoardRevisions => Set<BoardRevision>();
    public DbSet<BoardSeat> BoardSeats => Set<BoardSeat>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<OwnershipCorrection> OwnershipCorrections => Set<OwnershipCorrection>();

    public DbSet<Ownership> Ownerships => Set<Ownership>();

    public DbSet<PropertyCoefficientRevision> PropertyCoefficientRevisions => Set<PropertyCoefficientRevision>();

    public DbSet<CoefficientPolicyRevision> CoefficientPolicyRevisions => Set<CoefficientPolicyRevision>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<ExpenseCategoryRevision> ExpenseCategoryRevisions => Set<ExpenseCategoryRevision>();

    public DbSet<AllocationRule> AllocationRules => Set<AllocationRule>();
    public DbSet<AllocationRuleRevision> AllocationRuleRevisions => Set<AllocationRuleRevision>();
    public DbSet<AllocationRuleParticipant> AllocationRuleParticipants => Set<AllocationRuleParticipant>();

    public DbSet<Property> Properties => Set<Property>();

    public DbSet<Contact> Contacts => Set<Contact>();

    public string Unaccent(string value) => throw new InvalidOperationException("Database-only function.");

    public bool CanAdminister(Guid communityId, Guid userId) => throw new InvalidOperationException("Database-only function.");

    private void AdvanceVersions()
    {
        foreach (var entry in ChangeTracker.Entries().Where(entry => entry.State == EntityState.Modified &&
            (entry.Entity is CommunityMembership || entry.Entity is Community || entry.Entity is Property || entry.Entity is Person || entry.Entity is Ownership || entry.Entity is ExpenseCategory)))
        {
            var version = entry.Property("Version");
            version.CurrentValue = checked((long)version.OriginalValue! + 1);
        }
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AdvanceVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AdvanceVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension("btree_gist");
        builder.HasPostgresExtension("public", "unaccent");
        builder.HasDbFunction(typeof(CommunityDbContext).GetMethod(nameof(Unaccent))!).HasName("unaccent").HasSchema("public");
        builder.HasDbFunction(typeof(CommunityDbContext).GetMethod(nameof(CanAdminister))!).HasName("comunitapp_can_administer");
        builder.Entity<StatementImportProfile>(p =>
        {
            p.HasKey(x => new { x.CommunityId, x.Id });
            p.Property(x => x.Name).HasMaxLength(100);
            p.Property(x => x.NormalizedName).HasMaxLength(100);
            p.Property(x => x.Currency).HasMaxLength(3);
            p.Property(x => x.Layout).HasColumnType("jsonb").HasConversion(
                value => ComunitApp.Infrastructure.Finance.StatementProfilePersistence.Serialize(value),
                value => ComunitApp.Infrastructure.Finance.StatementProfilePersistence.Deserialize(value));
            p.HasIndex(x => new { x.CommunityId, x.AccountId, x.NormalizedName }).IsUnique();
            p.HasIndex(x => new { x.CommunityId, x.AccountId, x.Name, x.Id });
            p.HasOne<BankAccount>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.AccountId }).OnDelete(DeleteBehavior.Restrict);
            p.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            p.ToTable("StatementImportProfiles", table =>
            {
                table.HasCheckConstraint("CK_StatementImportProfiles_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_StatementImportProfiles_Format", "\"FormatVersion\" IN (1, 2) AND \"Currency\" = 'EUR'");
                table.HasCheckConstraint("CK_StatementImportProfiles_Layout", "jsonb_typeof(\"Layout\") = 'object' AND octet_length(\"Layout\"::text) <= 4096");
            });
        });
        builder.Entity<SepaMandate>(m =>
        {
            m.HasKey(row => new { row.CommunityId, row.Id });
            m.HasIndex(row => new { row.CommunityId, row.CreditorIdentifier, row.Reference }).IsUnique();
            m.HasIndex(row => new { row.CommunityId, row.PersonId, row.CreatedAt, row.Id });
            m.Property(row => row.CreditorIdentifier).HasMaxLength(16);
            m.Property(row => row.Reference).HasMaxLength(35);
            m.Property(row => row.IbanEnding).HasMaxLength(4);
            m.Property(row => row.EvidenceReference).HasMaxLength(200);
            m.Property(row => row.RevocationReason).HasMaxLength(200);
            m.HasOne<Person>().WithMany().HasForeignKey(row => new { row.CommunityId, Id = row.PersonId })
                .OnDelete(DeleteBehavior.Restrict);
            m.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            m.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.RevokedBy).OnDelete(DeleteBehavior.Restrict);
            m.ToTable("SepaMandates", table =>
            {
                table.HasCheckConstraint("CK_SepaMandates_Account", """
                    length("IbanEnding") = 4 AND octet_length("ProtectedIban") = 53
                    """);
                table.HasCheckConstraint("CK_SepaMandates_Revocation", """
                    ("RevokedBy" IS NULL AND "RevokedAt" IS NULL AND "RevocationReason" IS NULL) OR
                    ("RevokedBy" IS NOT NULL AND "RevokedAt" IS NOT NULL AND "RevocationReason" IS NOT NULL AND length(btrim("RevocationReason")) > 0)
                    """);
            });
        });
        builder.Entity<SepaCreditorProfile>(p =>
        {
            p.HasKey(row => new { row.CommunityId, row.Version });
            p.HasIndex(row => new { row.CommunityId, row.BankAccountId });
            p.Property(row => row.CreditorName).HasMaxLength(SepaCreditorProfile.NameLength);
            p.Property(row => row.CreditorIdentifier).HasMaxLength(16);
            p.Property(row => row.PresenterName).HasMaxLength(SepaCreditorProfile.NameLength);
            p.Property(row => row.PresenterIdentifier).HasMaxLength(16);
            p.Property(row => row.IbanEnding).HasMaxLength(4);
            p.HasOne<Community>().WithMany().HasForeignKey(row => row.CommunityId).OnDelete(DeleteBehavior.Restrict);
            p.HasOne<BankAccount>().WithMany().HasForeignKey(row => new { row.CommunityId, row.BankAccountId })
                .OnDelete(DeleteBehavior.Restrict);
            p.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            p.ToTable("SepaCreditorProfiles", table =>
            {
                table.HasCheckConstraint("CK_SepaCreditorProfiles_Version", "\"Version\" >= 1");
                table.HasCheckConstraint("CK_SepaCreditorProfiles_Account", """
                    length("IbanEnding") = 4 AND octet_length("ProtectedIban") = 53
                    """);
                table.HasCheckConstraint("CK_SepaCreditorProfiles_Parties",
                    "length(btrim(\"CreditorName\")) > 0 AND length(\"CreditorIdentifier\") = 16 AND " +
                    "((\"PresenterName\" IS NULL AND \"PresenterIdentifier\" IS NULL) OR " +
                    "(length(btrim(\"PresenterName\")) > 0 AND length(\"PresenterIdentifier\") = 16))");
            });
        });
        builder.Entity<BankAccount>(a =>
        {
            a.ToTable("BankAccounts", t => t.HasCheckConstraint("CK_BankAccounts_Currency", "\"Currency\" = 'EUR'"));
            a.HasKey(e => new { e.CommunityId, e.Id }); a.Property(e => e.Name).HasMaxLength(100); a.Property(e => e.NormalizedName).HasMaxLength(100); a.Property(e => e.Currency).HasMaxLength(3);
            a.HasIndex(e => new { e.CommunityId, e.NormalizedName }).IsUnique();
            a.HasIndex(e => e.CommunityId).IsUnique().HasFilter("\"IsPreferred\"").HasDatabaseName("IX_BankAccounts_PreferredPerCommunity");
            a.HasOne<Community>().WithMany().HasForeignKey(e => e.CommunityId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComunitApp.Domain.Expenses.Expense>(e =>
        {
            e.ToTable("Expenses", t => { t.HasCheckConstraint("CK_Expenses_Amount", "\"Amount\" > 0"); t.HasCheckConstraint("CK_Expenses_Currency", "\"Currency\" = 'EUR'"); t.HasCheckConstraint("CK_Expenses_Origin", "\"Origin\" IN ('Manual','Statement')"); });
            e.HasKey(x => new { x.CommunityId, x.Id }); e.Property(x => x.Description).HasMaxLength(1000); e.Property(x => x.Amount).HasPrecision(28, 2); e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.Origin).HasMaxLength(20);
            e.HasIndex(x => new { x.CommunityId, x.Date, x.Id }); e.HasIndex(x => new { x.CommunityId, x.Amount, x.Date, x.Id });
            e.HasOne<ExpenseCategory>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Community>().WithMany().HasForeignKey(x => x.CommunityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<StatementBatch>(b =>
        {
            b.ToTable("StatementBatches"); b.HasKey(x => new { x.CommunityId, x.Id }); b.Property(x => x.FileHash).HasMaxLength(64); b.Property(x => x.MappingHash).HasMaxLength(64);
            b.HasIndex(x => new { x.CommunityId, x.AccountId, x.FileHash, x.MappingHash }).IsUnique(); b.HasIndex(x => new { x.CommunityId, x.CreatedAt, x.Id });
            b.HasOne<BankAccount>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.AccountId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<StatementImportRow>(r =>
        {
            r.ToTable("StatementRows", t => t.HasCheckConstraint("CK_StatementRows_Review", "(\"Status\" = 'Pending' AND \"ExpenseId\" IS NULL AND \"ReviewedByUserId\" IS NULL AND \"ReviewedAt\" IS NULL AND \"Version\"=1) OR (\"Status\" = 'Ignored' AND \"ExpenseId\" IS NULL AND \"ReviewedByUserId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND \"Version\"=2) OR (\"Status\" IN ('Created','Linked') AND \"ExpenseId\" IS NOT NULL AND \"ReviewedByUserId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND \"Version\"=2)"));
            r.Ignore(x => x.CanIncorporateExpense); r.HasKey(x => new { x.CommunityId, x.Id }); r.Property(x => x.Description).HasMaxLength(4000); r.Property(x => x.Reference).HasMaxLength(4000); r.Property(x => x.Emitter).HasMaxLength(200); r.Property(x => x.SignedAmount).HasMaxLength(32); r.Property(x => x.ErrorCodes).HasMaxLength(600); r.Property(x => x.Status).HasMaxLength(20); r.Property(x => x.ReviewNote).HasMaxLength(1000); r.Property(x => x.Version).IsConcurrencyToken();
            r.HasIndex(x => new { x.CommunityId, x.BatchId, x.RowNumber }).IsUnique();
            r.HasIndex(x => new { x.CommunityId, x.Date, x.SignedAmount });
            r.HasOne<StatementBatch>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.BatchId }).OnDelete(DeleteBehavior.Restrict);
            r.HasOne<ComunitApp.Domain.Expenses.Expense>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.ExpenseId }).OnDelete(DeleteBehavior.Restrict);
            r.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Ownership>(ownership =>
        {
            ownership.HasKey(item => new { item.CommunityId, item.Id });
            ownership.HasAlternateKey(item => new { item.CommunityId, item.PropertyId, item.Id });
            ownership.Property(item => item.IsSuperseded).HasDefaultValue(false);
            ownership.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            ownership.HasIndex(item => new { item.CommunityId, item.PropertyId, item.ValidFrom, item.Id });
            ownership.HasOne<Property>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PropertyId })
                .OnDelete(DeleteBehavior.Restrict);
            ownership.HasOne<Person>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PersonId })
                .OnDelete(DeleteBehavior.Restrict);
            ownership.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            ownership.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.EndedByUserId).OnDelete(DeleteBehavior.Restrict);
            ownership.ToTable("Ownerships", table =>
            {
                table.HasCheckConstraint("CK_Ownerships_Period", "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
                table.HasCheckConstraint("CK_Ownerships_Audit", "(\"ValidTo\" IS NULL AND \"EndedByUserId\" IS NULL AND \"EndedAt\" IS NULL) OR (\"ValidTo\" IS NOT NULL AND \"EndedByUserId\" IS NOT NULL AND \"EndedAt\" IS NOT NULL AND \"EndedAt\" >= \"CreatedAt\")");
            });
        });
        builder.Entity<OwnershipCorrection>(correction =>
        {
            correction.HasKey(item => new { item.CommunityId, item.Id });
            correction.Property(item => item.Reason).HasMaxLength(1000);
            correction.Property(item => item.OriginalPersonName).HasMaxLength(200);
            correction.Property(item => item.ReplacementPersonName).HasMaxLength(200);
            correction.HasIndex(item => new { item.CommunityId, item.OriginalOwnershipId }).IsUnique();
            correction.HasIndex(item => new { item.CommunityId, item.ReplacementOwnershipId }).IsUnique();
            correction.HasIndex(item => new { item.CommunityId, item.PropertyId, item.CorrectedAt, item.Id });
            correction.HasOne<Ownership>().WithMany().HasForeignKey(item => new { item.CommunityId, item.PropertyId, Id = item.OriginalOwnershipId })
                .HasPrincipalKey(item => new { item.CommunityId, item.PropertyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            correction.HasOne<Ownership>().WithMany().HasForeignKey(item => new { item.CommunityId, item.PropertyId, Id = item.ReplacementOwnershipId })
                .HasPrincipalKey(item => new { item.CommunityId, item.PropertyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            correction.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.CorrectedByUserId).OnDelete(DeleteBehavior.Restrict);
            correction.ToTable("OwnershipCorrections", table =>
            {
                table.HasCheckConstraint("CK_OwnershipCorrections_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_OwnershipCorrections_Original", "\"OriginalOwnershipId\" <> \"ReplacementOwnershipId\" AND \"OriginalVersion\" > 0");
            });
        });
        builder.Entity<ExpenseCategory>(category =>
        {
            category.HasKey(item => new { item.CommunityId, item.Id });
            category.Property(item => item.Name).HasMaxLength(100);
            category.Property(item => item.NormalizedName).HasMaxLength(100);
            category.Property(item => item.Description).HasMaxLength(1000);
            category.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            category.HasIndex(item => new { item.CommunityId, item.NormalizedName }).IsUnique();
            category.HasIndex(item => new { item.CommunityId, item.Name, item.Id });
            category.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId).OnDelete(DeleteBehavior.Restrict);
            category.ToTable("ExpenseCategories", table =>
            {
                table.HasCheckConstraint("CK_ExpenseCategories_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_ExpenseCategories_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<ExpenseCategoryRevision>(revision =>
        {
            revision.HasKey(item => new { item.CommunityId, item.Id });
            revision.Property(item => item.Name).HasMaxLength(100);
            revision.Property(item => item.Description).HasMaxLength(1000);
            revision.Property(item => item.Reason).HasMaxLength(1000);
            revision.HasIndex(item => new { item.CommunityId, item.CategoryId, item.Version }).IsUnique();
            revision.HasOne<ExpenseCategory>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            revision.ToTable("ExpenseCategoryRevisions", table =>
            {
                table.HasCheckConstraint("CK_ExpenseCategoryRevisions_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_ExpenseCategoryRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_ExpenseCategoryRevisions_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<AllocationRule>(rule =>
        {
            rule.HasKey(item => new { item.CommunityId, item.Id });
            rule.Property(item => item.Name).HasMaxLength(100);
            rule.Property(item => item.NormalizedName).HasMaxLength(100);
            rule.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            rule.HasIndex(item => new { item.CommunityId, item.NormalizedName }).IsUnique();
            rule.HasIndex(item => new { item.CommunityId, item.Name, item.Id });
            rule.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId).OnDelete(DeleteBehavior.Restrict);
            rule.ToTable("AllocationRules", table =>
            {
                table.HasCheckConstraint("CK_AllocationRules_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_AllocationRules_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<AllocationRuleRevision>(revision =>
        {
            revision.HasKey(item => new { item.CommunityId, item.Id });
            revision.Property(item => item.Name).HasMaxLength(100);
            revision.Property(item => item.Method).HasConversion<string>().HasMaxLength(20);
            revision.Property(item => item.Reason).HasMaxLength(1000);
            revision.HasIndex(item => new { item.CommunityId, item.RuleId, item.Version }).IsUnique();
            revision.HasOne<AllocationRule>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.RuleId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ExpenseCategory>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.ExpenseCategoryId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            revision.Navigation(item => item.Participants).UsePropertyAccessMode(PropertyAccessMode.Field);
            revision.HasMany(item => item.Participants).WithOne().HasForeignKey(item => new { item.CommunityId, item.RevisionId }).OnDelete(DeleteBehavior.Restrict);
            revision.ToTable("AllocationRuleRevisions", table =>
            {
                table.HasCheckConstraint("CK_AllocationRuleRevisions_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_AllocationRuleRevisions_Method", "\"Method\" IN ('Coefficient', 'Equal')");
                table.HasCheckConstraint("CK_AllocationRuleRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_AllocationRuleRevisions_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<AllocationRuleParticipant>(participant =>
        {
            participant.HasKey(item => new { item.CommunityId, item.RevisionId, item.PropertyId });
            participant.HasOne<Property>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PropertyId }).OnDelete(DeleteBehavior.Restrict);
            participant.ToTable("AllocationRuleParticipants");
        });
        builder.Entity<PropertyCoefficientRevision>(revision =>
        {
            revision.HasKey(item => new { item.CommunityId, item.Id });
            revision.Property(item => item.Value).HasPrecision(28, 6);
            revision.Property(item => item.Reason).HasMaxLength(1000);
            revision.HasIndex(item => new { item.CommunityId, item.PropertyId, item.Version }).IsUnique();
            revision.HasOne<Property>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PropertyId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<CoefficientPolicyRevision>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PolicyRevisionId }).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            revision.ToTable("PropertyCoefficientRevisions", table =>
            {
                table.HasCheckConstraint("CK_PropertyCoefficientRevisions_Value", "\"Value\" >= 0");
                table.HasCheckConstraint("CK_PropertyCoefficientRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_PropertyCoefficientRevisions_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<CoefficientPolicyRevision>(revision =>
        {
            revision.HasKey(item => new { item.CommunityId, item.Id });
            revision.Property(item => item.Model).HasConversion<string>().HasMaxLength(30);
            revision.Property(item => item.Reason).HasMaxLength(1000);
            revision.HasIndex(item => new { item.CommunityId, item.Version }).IsUnique();
            revision.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            revision.ToTable("CoefficientPolicyRevisions", table =>
            {
                table.HasCheckConstraint("CK_CoefficientPolicyRevisions_Model", "\"Model\" IN ('Percentage', 'RelativeWeight')");
                table.HasCheckConstraint("CK_CoefficientPolicyRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_CoefficientPolicyRevisions_Version", "\"Version\" > 0");
            });
        });
        builder.Entity<ApplicationUser>().HasIndex(user => user.NormalizedEmail).IsUnique();

        builder.Entity<Person>(person =>
        {
            person.HasKey(item => new { item.CommunityId, item.Id });
            person.Property(item => item.Name).HasMaxLength(200);
            person.Property(item => item.Email).HasMaxLength(256);
            person.Property(item => item.IsArchived).HasDefaultValue(false);
            person.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            person.HasIndex(item => new { item.CommunityId, item.Name, item.Id });
            person.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Property>(property =>
        {
            property.HasKey(item => new { item.CommunityId, item.Id });
            property.Property(item => item.Name).HasMaxLength(100);
            property.Property(item => item.Kind).HasConversion<string>().HasMaxLength(20);
            property.Property(item => item.IsArchived).HasDefaultValue(false);
            property.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            property.HasIndex(item => new { item.CommunityId, item.Name, item.Id });
            property.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
            property.ToTable("Properties", table => table.HasCheckConstraint(
                "CK_Properties_Kind", "\"Kind\" IN ('Residential', 'Commercial')"));
        });

        builder.Entity<Contact>(contact =>
        {
            contact.HasKey(item => new { item.CommunityId, item.Id });
            contact.Property(item => item.Name).HasMaxLength(200);
            contact.Property(item => item.Trade).HasMaxLength(100);
            contact.Property(item => item.Phone).HasMaxLength(30);
            contact.Property(item => item.Email).HasMaxLength(256);
            contact.Property(item => item.Notes).HasMaxLength(2000);
            contact.Property(item => item.IsArchived).HasDefaultValue(false);
            contact.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            contact.Property(item => item.IsPreferred).HasDefaultValue(false);
            contact.HasIndex(item => new { item.CommunityId, item.Trade }).IsUnique()
                .HasFilter("\"IsPreferred\"").HasDatabaseName("IX_Contacts_PreferredPerTrade");
            contact.HasIndex(item => new { item.CommunityId, item.Trade, item.Name, item.Id });
            contact.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
            contact.ToTable("Contacts", table =>
            {
                table.HasCheckConstraint("CK_Contacts_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
                table.HasCheckConstraint("CK_Contacts_Trade", "length(btrim(\"Trade\")) BETWEEN 1 AND 100");
            });
        });

        builder.Entity<Community>(community =>
        {
            community.Property(item => item.Name).HasMaxLength(200);
            community.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            community.HasIndex(item => new { item.Name, item.Id });
            community.Property(item => item.TimeZoneId).HasMaxLength(100);
        });

        builder.Entity<BoardRevision>(revision =>
        {
            revision.HasKey(x => new { x.CommunityId, x.Id });
            revision.HasIndex(x => new { x.CommunityId, x.Version }).IsUnique();
            revision.Property(x => x.Reason).HasMaxLength(1000);
            revision.HasOne<Community>().WithMany().HasForeignKey(x => x.CommunityId).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            revision.HasMany(x => x.Seats).WithOne().HasForeignKey(x => new { x.CommunityId, x.RevisionId }).OnDelete(DeleteBehavior.Restrict);
            revision.Navigation(x => x.Seats).UsePropertyAccessMode(PropertyAccessMode.Field);
            revision.ToTable("BoardRevisions", table => {
                table.HasCheckConstraint("CK_BoardRevisions_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_BoardRevisions_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
            });
        });
        builder.Entity<BoardSeat>(seat =>
        {
            seat.HasKey(x => new { x.CommunityId, x.RevisionId, x.RoleId });
            seat.Property(x => x.Name).HasMaxLength(100); seat.Property(x => x.NormalizedName).HasMaxLength(100);
            seat.HasIndex(x => new { x.CommunityId, x.RevisionId, x.NormalizedName }).IsUnique();
            seat.HasIndex(x => new { x.CommunityId, x.RevisionId, x.IsPresident }).IsUnique().HasFilter("\"IsPresident\"");
            seat.HasOne<Person>().WithMany().HasForeignKey(x => new { x.CommunityId, Id = x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            seat.ToTable("BoardSeats", table => {
                table.HasCheckConstraint("CK_BoardSeats_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 100 AND length(btrim(\"NormalizedName\")) BETWEEN 1 AND 100");
                table.HasCheckConstraint("CK_BoardSeats_President", "\"IsPresident\" = (\"RoleId\" = 'b0a00000-0000-4000-8000-000000000001'::uuid)");
            });
        });

        builder.Entity<ArchiveAudit>(audit =>
        {
            audit.HasKey(item => new { item.CommunityId, item.Id });
            audit.Property(item => item.TargetKind).HasMaxLength(20);
            audit.Property(item => item.Action).HasMaxLength(20);
            audit.Property(item => item.Reason).HasMaxLength(1000);
            audit.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId).OnDelete(DeleteBehavior.Restrict);
            audit.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            audit.HasIndex(item => new { item.CommunityId, item.TargetKind, item.TargetId, item.Version }).IsUnique();
            audit.ToTable("ArchiveAudits", table =>
            {
                table.HasCheckConstraint("CK_ArchiveAudits_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_ArchiveAudits_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_ArchiveAudits_Target", "\"TargetKind\" IN ('Property','Person','Contact')");
                table.HasCheckConstraint("CK_ArchiveAudits_Action", "\"Action\" IN ('Archived','Restored')");
            });
        });

        builder.Entity<CommunityAccessAudit>(audit =>
        {
            audit.HasKey(item => new { item.CommunityId, item.Id });
            audit.Property(item => item.TargetKind).HasMaxLength(20); audit.Property(item => item.Action).HasMaxLength(30);
            audit.Property(item => item.Source).HasMaxLength(20); audit.Property(item => item.Reason).HasMaxLength(1000);
            audit.HasOne<Person>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PersonId }).OnDelete(DeleteBehavior.Restrict);
            audit.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            audit.HasIndex(item => new { item.CommunityId, item.TargetKind, item.TargetId, item.Version }).IsUnique();
            audit.HasIndex(item => new { item.CommunityId, item.PersonId, item.At, item.Id });
            audit.ToTable("CommunityAccessAudits", table =>
            {
                table.HasCheckConstraint("CK_CommunityAccessAudits_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_CommunityAccessAudits_Reason", "length(btrim(\"Reason\")) BETWEEN 1 AND 1000");
                table.HasCheckConstraint("CK_CommunityAccessAudits_Source", "\"Source\" IN ('Administrator','Invitation','LocalOperator','Migration') AND (\"Source\" NOT IN ('Administrator','Invitation') OR \"ActorUserId\" IS NOT NULL)");
                table.HasCheckConstraint("CK_CommunityAccessAudits_Target", "\"TargetKind\" IN ('Membership','Invitation')");
            });
        });
        builder.Entity<CommunityMembership>(membership =>
        {
            membership.HasKey(item => new { item.CommunityId, item.UserId });
            membership.HasQueryFilter(item => item.IsEnabled);
            membership.Property(item => item.Version).IsConcurrencyToken().HasDefaultValue(1L);
            membership.Property(item => item.IsEnabled).HasDefaultValue(true);
            membership.HasIndex(item => new { item.CommunityId, item.PersonId }).IsUnique();
            membership.HasOne<Person>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PersonId }).OnDelete(DeleteBehavior.Restrict);
            membership.ToTable("CommunityMemberships", table => table.HasCheckConstraint("CK_CommunityMemberships_Version", "\"Version\" > 0"));
            membership.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId);
            membership.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<CommunitySetup>(setup =>
        {
            setup.HasKey(item => item.CommunityId);
            setup.Ignore(item => item.IsActive);
            setup.Property(item => item.Status).HasMaxLength(20);
            setup.Property(item => item.CurrentStep).HasMaxLength(20);
            setup.Property(item => item.Version).IsConcurrencyToken().HasDefaultValue(1L);
            setup.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId).OnDelete(DeleteBehavior.Cascade);
            setup.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
            setup.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ActivatedByUserId).OnDelete(DeleteBehavior.Restrict);
            setup.ToTable("CommunitySetups", table =>
            {
                table.HasCheckConstraint("CK_CommunitySetups_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_CommunitySetups_Step", "\"CurrentStep\" IN ('general','properties','people','coefficients','board','accounts','categories','rules','budget','dues','invitations','summary')");
                table.HasCheckConstraint("CK_CommunitySetups_Skipped", "\"Skipped\" <@ ARRAY['people','board','accounts','categories','rules','budget','dues','invitations']::text[]");
                table.HasCheckConstraint("CK_CommunitySetups_Status", "(\"Status\" = 'Configuring' AND \"ActivatedAt\" IS NULL AND \"ActivatedByUserId\" IS NULL AND NOT \"IsLegacy\") OR (\"Status\" = 'Active' AND \"ActivatedAt\" IS NOT NULL AND (\"IsLegacy\" OR \"ActivatedByUserId\" IS NOT NULL))");
            });
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.BudgetEntryRecord>(entry =>
        {
            entry.HasNoKey();
            entry.ToTable("budget_entries", table => table.ExcludeFromMigrations());
            entry.Property(item => item.Community).HasColumnName("community");
            entry.Property(item => item.StartDate).HasColumnName("start_date");
            entry.Property(item => item.EndDate).HasColumnName("end_date");
            entry.Property(item => item.Approved).HasColumnName("approved");
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.DuesSettingRecord>(setting =>
        {
            setting.HasNoKey();
            setting.ToTable("dues_settings", table => table.ExcludeFromMigrations());
            setting.Property(item => item.Community).HasColumnName("community");
            setting.Property(item => item.StartDate).HasColumnName("start_date");
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.TreasuryClosingRecord>(closing =>
        {
            closing.HasNoKey();
            closing.ToTable("treasury_closings", table => table.ExcludeFromMigrations());
            closing.Property(item => item.Community).HasColumnName("community");
            closing.Property(item => item.Account).HasColumnName("account");
            closing.Property(item => item.Revision).HasColumnName("revision");
            closing.Property(item => item.ClosingDate).HasColumnName("closing_date");
            closing.Property(item => item.Amount).HasColumnName("amount");
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.CreditTotalRecord>(total =>
        {
            total.HasNoKey();
            total.ToView("credit_totals");
            total.Property(item => item.Community).HasColumnName("community");
            total.Property(item => item.Row).HasColumnName("source_row");
            total.Property(item => item.Complete).HasColumnName("complete");
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.DebitTotalRecord>(total =>
        {
            total.HasNoKey();
            total.ToView("debit_totals");
            total.Property(item => item.Community).HasColumnName("community");
            total.Property(item => item.Row).HasColumnName("debit");
            total.Property(item => item.Complete).HasColumnName("complete");
        });
        builder.Entity<ComunitApp.Infrastructure.ReadModels.CurrentReturnRecord>(item =>
        {
            item.HasNoKey();
            item.ToView("current_returns");
            item.Property(record => record.Community).HasColumnName("community");
            item.Property(record => record.Debit).HasColumnName("debit");
        });

        builder.Entity<CommunityInvitation>(invitation =>
        {
            invitation.Property(item => item.Version).IsConcurrencyToken().HasDefaultValue(1L);
            invitation.HasOne<Person>().WithMany().HasForeignKey(item => new { item.CommunityId, Id = item.PersonId }).OnDelete(DeleteBehavior.Restrict);
            invitation.HasIndex(item => new { item.CommunityId, item.PersonId, item.ExpiresAt });
            invitation.Property(item => item.Email).HasMaxLength(256);
            invitation.Property(item => item.TokenHash).HasMaxLength(64);
            invitation.HasIndex(item => item.TokenHash).IsUnique();
            invitation.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
            invitation.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.IssuedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
