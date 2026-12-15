using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models;

public partial class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<RemainingStation> RemainingStations => Set<RemainingStation>();
    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureMetro(builder);
        ConfigureAppNotices(builder);
        ConfigureFeedback(builder);
        builder.Entity<AccountSession>(session =>
        {
            session.ToTable("AccountSessions", "Identity");
            session.HasKey(state => state.UserId);
            session.HasOne<ApplicationUser>().WithOne().HasForeignKey<AccountSession>(state => state.UserId);
            session.Property(state => state.SessionId).HasMaxLength(64).IsUnicode(false);
            session.Property(state => state.SecurityStamp).HasMaxLength(256);
            session.Property(state => state.LastInstallationKey).HasMaxLength(64).IsUnicode(false);
            session.Property(state => state.ExpiresAtUtc).IsConcurrencyToken();
            session.Property(state => state.Revision).IsConcurrencyToken();
        });
        builder.Entity<Favorite>(favorite =>
        {
            favorite.ToTable("Favorites", "app", table => table.HasCheckConstraint("CK_Favorites_Item",
                "([FavoriteType] = 1 AND [ItemId] IS NOT NULL AND [DetailedJson] IS NULL) OR " +
                "([FavoriteType] = 2 AND [ItemId] IS NULL AND [DetailedJson] IS NOT NULL)"));
            favorite.HasIndex(item => new { item.UserId, item.FavoriteType });
            favorite.Property(item => item.Title).HasMaxLength(120);
            favorite.Property(item => item.DateOfCreation).HasDefaultValueSql("SYSUTCDATETIME()");
        });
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
