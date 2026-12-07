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
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
    public DbSet<Community> Communities => Set<Community>();
    public DbSet<CommunityMembership> CommunityMemberships => Set<CommunityMembership>();

    public DbSet<CommunityInvitation> CommunityInvitations => Set<CommunityInvitation>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<OwnershipCorrection> OwnershipCorrections => Set<OwnershipCorrection>();

    public DbSet<Ownership> Ownerships => Set<Ownership>();

    public DbSet<PropertyCoefficientRevision> PropertyCoefficientRevisions => Set<PropertyCoefficientRevision>();

    public DbSet<CoefficientPolicyRevision> CoefficientPolicyRevisions => Set<CoefficientPolicyRevision>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<ExpenseCategoryRevision> ExpenseCategoryRevisions => Set<ExpenseCategoryRevision>();

    public DbSet<Property> Properties => Set<Property>();

    private void AdvanceVersions()
    {
        foreach (var entry in ChangeTracker.Entries().Where(entry => entry.State == EntityState.Modified &&
            (entry.Entity is Community || entry.Entity is Property || entry.Entity is Person || entry.Entity is Ownership || entry.Entity is ExpenseCategory)))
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
            property.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            property.HasIndex(item => new { item.CommunityId, item.Name, item.Id });
            property.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
            property.ToTable("Properties", table => table.HasCheckConstraint(
                "CK_Properties_Kind", "\"Kind\" IN ('Residential', 'Commercial')"));
        });

        builder.Entity<Community>(community =>
        {
            community.Property(item => item.Name).HasMaxLength(200);
            community.Property(item => item.Version).HasDefaultValue(1L).IsConcurrencyToken();
            community.HasIndex(item => new { item.Name, item.Id });
            community.Property(item => item.TimeZoneId).HasMaxLength(100);
        });

        builder.Entity<CommunityMembership>(membership =>
        {
            membership.HasKey(item => new { item.CommunityId, item.UserId });
            membership.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId);
            membership.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<CommunityInvitation>(invitation =>
        {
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
