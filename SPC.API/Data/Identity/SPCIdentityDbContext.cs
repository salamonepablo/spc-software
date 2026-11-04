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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            entity.HasIndex(u => u.SalesRepId);
        });
    }
}
