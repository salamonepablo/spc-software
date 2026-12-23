using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace SPC.API.Data.Identity;

/// <summary>
/// Identity store, separate from the business SPCDbContext.
/// Same database, own schema (auth), own migrations and history table.
/// </summary>
public class SPCIdentityDbContext : IdentityDbContext<ApplicationUser>
{
    public const string Schema = "auth";

    public SPCIdentityDbContext(DbContextOptions<SPCIdentityDbContext> options) : base(options)
    {
    }

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<RememberedDevice> RememberedDevices => Set<RememberedDevice>();

    public DbSet<TwoFactorChallenge> TwoFactorChallenges => Set<TwoFactorChallenge>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            entity.Property(u => u.PreferredLanguage).HasMaxLength(10);
            entity.HasIndex(u => u.SalesRepId);
        });

        // SHA-256 hex hashes are 64 characters.
        builder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.UserId);
            entity.HasIndex(t => t.FamilyId);
            entity.Property(t => t.CreatedByIp).HasMaxLength(45);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RememberedDevice>(entity =>
        {
            entity.ToTable("RememberedDevices");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(d => d.TokenHash).IsUnique();
            entity.HasIndex(d => d.UserId);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TwoFactorChallenge>(entity =>
        {
            entity.ToTable("TwoFactorChallenges");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(c => c.TokenHash).IsUnique();
            entity.HasIndex(c => c.UserId);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
