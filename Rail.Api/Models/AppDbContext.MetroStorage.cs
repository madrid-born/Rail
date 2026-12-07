using Microsoft.EntityFrameworkCore;
using Rail.Api.Models.Metro;

namespace Rail.Api.Models;

public partial class AppDbContext
{
    public DbSet<StationRecord> StationRecords => Set<StationRecord>();
    public DbSet<RouteRecord> RouteRecords => Set<RouteRecord>();
    public DbSet<RoutePrice> RoutePrices => Set<RoutePrice>();
    public DbSet<RouteTrainConfiguration> RouteTrainConfigurations => Set<RouteTrainConfiguration>();
    public DbSet<BoardingPosition> BoardingPositions => Set<BoardingPosition>();

    private static void ConfigureMetroStorage(ModelBuilder builder)
    {
        builder.Entity<StationRecord>().ToTable("Stations", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<RouteRecord>().ToTable("Routes", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<ServicePatternRecord>().ToTable("ScheduleGroups", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<ScheduleGroupStop>().ToTable("ScheduleGroupStops", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<TripDeparture>().ToTable("Trips", MetroSchema, table => table.ExcludeFromMigrations())
            .Property(trip => trip.Id).ValueGeneratedNever();
        builder.Entity<TimeDistance>().ToTable("TimeDistance", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<TravelTimeRule>().ToTable("TravelTimeRules", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<RoutePrice>().ToTable("Prices", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<RouteTrainConfiguration>().ToTable("RouteTrainConfigurations", MetroSchema, table => table.ExcludeFromMigrations());
        builder.Entity<BoardingPosition>().ToTable("BoardingPositions", MetroSchema, table => table.ExcludeFromMigrations())
            .HasMany(position => position.Destinations).WithOne().HasForeignKey(destination => destination.BoardingPositionId);
        builder.Entity<BoardingPositionDestination>(destination =>
        {
            destination.ToTable("BoardingPositionDestinations", MetroSchema, table => table.ExcludeFromMigrations());
            destination.Property(x => x.Elavator).HasDefaultValue(false);
            destination.Property(x => x.Stairs).HasDefaultValue(false);
        });
    }
}
