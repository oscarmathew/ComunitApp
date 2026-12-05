using ComunitApp.Domain.People;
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

    public DbSet<Property> Properties => Set<Property>();

    private void AdvanceVersions()
    {
        foreach (var entry in ChangeTracker.Entries().Where(entry => entry.State == EntityState.Modified &&
            (entry.Entity is Community || entry.Entity is Property || entry.Entity is Person)))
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
