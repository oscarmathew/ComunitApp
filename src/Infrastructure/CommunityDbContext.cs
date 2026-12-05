using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure;

public sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Community> Communities => Set<Community>();
    public DbSet<CommunityMembership> CommunityMemberships => Set<CommunityMembership>();

    public DbSet<CommunityInvitation> CommunityInvitations => Set<CommunityInvitation>();

    public DbSet<Property> Properties => Set<Property>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ApplicationUser>().HasIndex(user => user.NormalizedEmail).IsUnique();

        builder.Entity<Property>(property =>
        {
            property.HasKey(item => new { item.CommunityId, item.Id });
            property.Property(item => item.Name).HasMaxLength(100);
            property.Property(item => item.Kind).HasMaxLength(20);
            property.HasOne<Community>().WithMany().HasForeignKey(item => item.CommunityId)
                .OnDelete(DeleteBehavior.Restrict);
            property.ToTable("Properties", table => table.HasCheckConstraint(
                "CK_Properties_Kind", "\"Kind\" IN ('Residential', 'Commercial')"));
        });

        builder.Entity<Community>(community =>
        {
            community.Property(item => item.Name).HasMaxLength(200);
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
