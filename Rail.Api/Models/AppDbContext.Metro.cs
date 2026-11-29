using Microsoft.EntityFrameworkCore;
using Rail.Api.Models.Metro;

namespace Rail.Api.Models;

public partial class AppDbContext
{
    private const string MetroSchema = "Metro";

    public DbSet<MetroLine> MetroLines => Set<MetroLine>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<StationLine> StationLines => Set<StationLine>();
    public DbSet<MetroRoute> MetroRoutes => Set<MetroRoute>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
    public DbSet<TrackSegment> TrackSegments => Set<TrackSegment>();
    public DbSet<TrackSegmentPoint> TrackSegmentPoints => Set<TrackSegmentPoint>();
    public DbSet<TransferRule> TransferRules => Set<TransferRule>();
    public DbSet<ScheduleGroup> ScheduleGroups => Set<ScheduleGroup>();
    public DbSet<ScheduledTrip> ScheduledTrips => Set<ScheduledTrip>();
    public DbSet<ScheduledStopTime> ScheduledStopTimes => Set<ScheduledStopTime>();
    public DbSet<ServiceDayType> ServiceDayTypes => Set<ServiceDayType>();
    public DbSet<StationAmenity> StationAmenities => Set<StationAmenity>();
    public DbSet<StationEntrance> StationEntrances => Set<StationEntrance>();
    public DbSet<ServiceAlert> ServiceAlerts => Set<ServiceAlert>();
    public DbSet<FavoriteStation> FavoriteStations => Set<FavoriteStation>();


    private static void ConfigureMetro(ModelBuilder builder)
    {
        ConfigureNetwork(builder);
        ConfigureTimetable(builder);
        ConfigureRiderInformation(builder);
    }

    private static void ConfigureNetwork(ModelBuilder builder)
    {
        builder.Entity<MetroLine>(line =>
        {
            line.ToTable("Lines", MetroSchema, table =>
            {
                table.HasCheckConstraint("CK_Lines_Color",
                    "[Color] LIKE '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'");
            });
            line.Property(x => x.Id).ValueGeneratedNever();
            line.Property(x => x.Color).IsFixedLength();
            line.Property(x => x.IsOperational).HasDefaultValue(true);
        });

        builder.Entity<Station>(station =>
        {
            station.ToView("Stations", "MetroRead");
        });

        builder.Entity<StationLine>(membership =>
        {
            membership.ToView("StationLines", "MetroRead");
            membership.HasOne(x => x.Station).WithMany(x => x.Lines).OnDelete(DeleteBehavior.NoAction);
            membership.HasOne(x => x.Line).WithMany(x => x.Stations).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<MetroRoute>(route =>
        {
            route.ToView("Routes", "MetroRead");
            route.HasAlternateKey(x => new { x.Id, x.LineId });
            route.HasOne(x => x.Line).WithMany(x => x.Routes).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<RouteStop>(stop =>
        {
            stop.ToView("RouteStops", "MetroRead");
            stop.HasOne(x => x.Route).WithMany(x => x.Stops).OnDelete(DeleteBehavior.NoAction);
            stop.HasOne(x => x.Station).WithMany().OnDelete(DeleteBehavior.NoAction);
            stop.HasIndex(x => new { x.StationId, x.RouteId, x.Sequence });
        });

        builder.Entity<TrackSegment>(segment =>
        {
            segment.ToView("TrackSegments", "MetroRead");
            segment.HasOne(x => x.Route).WithMany().OnDelete(DeleteBehavior.NoAction);
            segment.HasOne(x => x.FromStation).WithMany().OnDelete(DeleteBehavior.NoAction);
            segment.HasOne(x => x.ToStation).WithMany().OnDelete(DeleteBehavior.NoAction);
            segment.HasIndex(x => new { x.FromStationId, x.IsOperational });
            segment.HasIndex(x => new { x.ToStationId, x.IsOperational });
        });

        builder.Entity<TrackSegmentPoint>(point =>
        {
            point.ToTable("TrackSegmentPoints", MetroSchema, table =>
            {
                table.HasCheckConstraint("CK_TrackSegmentPoints_Sequence", "[Sequence] >= 0");
                table.HasCheckConstraint("CK_TrackSegmentPoints_Latitude", "[Latitude] BETWEEN -90 AND 90");
                table.HasCheckConstraint("CK_TrackSegmentPoints_Longitude", "[Longitude] BETWEEN -180 AND 180");
            });
            point.HasOne(x => x.TrackSegment).WithMany(x => x.Points).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TransferRule>(rule =>
        {
            rule.ToView("TransferRules", "MetroRead");
            rule.Property(x => x.Id).ValueGeneratedNever();
            rule.HasOne(x => x.FromLine).WithMany().HasForeignKey(x => new { x.StationId, x.FromLineId }).OnDelete(DeleteBehavior.NoAction);
            rule.HasOne(x => x.ToLine).WithMany().HasForeignKey(x => new { x.StationId, x.ToLineId }).OnDelete(DeleteBehavior.NoAction);
            rule.HasOne(x => x.FromRoute).WithMany().HasForeignKey(x => new { x.FromRouteId, x.FromLineId })
                .HasPrincipalKey(x => new { x.Id, x.LineId }).OnDelete(DeleteBehavior.NoAction);
            rule.HasOne(x => x.ToRoute).WithMany().HasForeignKey(x => new { x.ToRouteId, x.ToLineId })
                .HasPrincipalKey(x => new { x.Id, x.LineId }).OnDelete(DeleteBehavior.NoAction);
            rule.HasIndex(x => new { x.StationId, x.FromLineId, x.ToLineId, x.FromRouteId, x.ToRouteId })
                .IsUnique().HasFilter(null);
        });
    }

    private static void ConfigureTimetable(ModelBuilder builder)
    {
        builder.Entity<ScheduleGroup>(group =>
        {
            group.ToView("ScheduleGroups", "MetroRead");
            group.Property(x => x.Id).ValueGeneratedNever();
            group.HasOne(x => x.Route).WithMany().OnDelete(DeleteBehavior.NoAction);
            group.HasOne(x => x.FromTerminal).WithMany().HasForeignKey(x => x.FromTerminalId).OnDelete(DeleteBehavior.NoAction);
            group.HasOne(x => x.ToTerminal).WithMany().HasForeignKey(x => x.ToTerminalId).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<ScheduledTrip>(trip =>
        {
            trip.ToView("TimetableTrips", MetroSchema);
            trip.Property(x => x.Id).ValueGeneratedNever();
            trip.HasOne(x => x.ScheduleGroup).WithMany(x => x.Trips).OnDelete(DeleteBehavior.NoAction);
            trip.HasOne(x => x.DayType).WithMany().HasForeignKey(x => x.DayTypeCode)
                .HasPrincipalKey(x => x.Code).OnDelete(DeleteBehavior.NoAction);
            trip.HasOne(x => x.DirectionStation).WithMany().OnDelete(DeleteBehavior.NoAction);
            trip.HasOne(x => x.OriginStation).WithMany().OnDelete(DeleteBehavior.NoAction);
            trip.HasOne(x => x.DestinationStation).WithMany().OnDelete(DeleteBehavior.NoAction);
            trip.HasIndex(x => new { x.ScheduleGroupId, x.DayTypeCode });
        });

        builder.Entity<ScheduledStopTime>(stop =>
        {
            stop.ToView("TimetableStops", MetroSchema);
            stop.HasOne(x => x.Trip).WithMany(x => x.StopTimes).OnDelete(DeleteBehavior.Cascade);
            stop.HasOne(x => x.Station).WithMany().OnDelete(DeleteBehavior.NoAction);
            stop.HasIndex(x => new { x.StationId, x.DepartureDayOffset, x.DepartureTime });
        });

        builder.Entity<ServiceDayType>(type =>
        {
            type.ToTable("ServiceDayTypes", MetroSchema);
            type.Property(x => x.Id).ValueGeneratedNever();
            type.HasAlternateKey(x => x.Code);
            type.Property(x => x.IsOperational).HasDefaultValue(true);
            type.HasData(
                new ServiceDayType { Id = 1, Code = ServiceDayType.SaturdayToWednesday, Description = "Saturday through Wednesday timetable" },
                new ServiceDayType { Id = 2, Code = ServiceDayType.Thursday, Description = "Thursday timetable" },
                new ServiceDayType { Id = 3, Code = ServiceDayType.FridayOrHoliday, Description = "Friday and confirmed official-holiday timetable" });
        });
    }

    private static void ConfigureRiderInformation(ModelBuilder builder)
    {
        builder.Entity<StationAmenity>(amenity =>
        {
            amenity.ToView("StationAmenities", "MetroRead");
            amenity.HasOne(x => x.Station).WithMany(x => x.Amenities).HasForeignKey(x => x.StationId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<StationEntrance>(entrance =>
        {
            entrance.ToView("StationEntrances", "MetroRead");
            entrance.HasOne(x => x.Station).WithMany(x => x.Entrances).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ServiceAlert>(alert =>
        {
            alert.ToTable("MetroServiceAlerts", "app", table =>
            {
                table.HasCheckConstraint("CK_ServiceAlerts_Dates", "[EndsAtUtc] IS NULL OR [EndsAtUtc] > [StartsAtUtc]");
                table.HasCheckConstraint("CK_ServiceAlerts_Severity", "[Severity] BETWEEN 1 AND 4");
            });
            alert.HasIndex(x => x.StartsAtUtc).HasFilter("[PublishedAtUtc] IS NOT NULL");
        });

        builder.Entity<ServiceAlertLine>(target =>
        {
            target.ToTable("MetroServiceAlertLines", "app");
            target.HasOne(x => x.Alert).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Cascade);
            target.HasOne(x => x.Line).WithMany().OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<ServiceAlertStation>(target =>
        {
            target.ToView("ServiceAlertStations", "MetroRead");
            target.HasOne(x => x.Alert).WithMany(x => x.Stations).OnDelete(DeleteBehavior.Cascade);
            target.HasOne(x => x.Station).WithMany().OnDelete(DeleteBehavior.NoAction);
        });

        ConfigureMetroStorage(builder);

        builder.Entity<FavoriteStation>(favorite =>
        {
            favorite.ToView("FavoriteStations", "MetroRead");
            favorite.HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            favorite.HasOne(x => x.Station).WithMany().OnDelete(DeleteBehavior.NoAction);
        });
    }
}
