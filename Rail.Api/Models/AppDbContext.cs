using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models;

public partial class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<RemainingStation> RemainingStations => Set<RemainingStation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureMetro(builder);
        ConfigureAppNotices(builder);
        builder.Entity<RemainingStation>(station =>
        {
            station.ToTable("RemainingStations", "COLLABORATION", table => table.ExcludeFromMigrations());
            station.HasAlternateKey(x => x.StationId).HasName("UQ_RemainingStations_StationId");
        });
        builder.Entity<Holiday>(holiday =>
        {
            holiday.ToTable("Holidays", "app");
            holiday.HasIndex(h => h.Date).IsUnique();
            holiday.Property(h => h.LastAccessed).IsConcurrencyToken();
        });
        builder.Entity<ApplicationUser>().ToTable("AspNetUsers", "Identity");
        builder.Entity<IdentityRole>().ToTable("AspNetRoles", "Identity");
        builder.Entity<IdentityUserClaim<string>>().ToTable("AspNetUserClaims", "Identity");
        builder.Entity<IdentityUserLogin<string>>().ToTable("AspNetUserLogins", "Identity");
        builder.Entity<IdentityUserToken<string>>().ToTable("AspNetUserTokens", "Identity");
        builder.Entity<IdentityUserRole<string>>().ToTable("AspNetUserRoles", "Identity");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("AspNetRoleClaims", "Identity");
    }
}
