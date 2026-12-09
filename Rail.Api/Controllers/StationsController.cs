using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Rail.Api.Models;
using Rail.Api.Models.Metro;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Route("api/stations")]
public sealed class StationsController(AppDbContext db, TimeProvider clock, IMemoryCache cache) : ControllerBase
{
    [HttpGet("{stationId}/page")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<StationPageData>> Page(string stationId,
        [FromQuery, Range(1, 255)] byte? lineId,
        [FromServices] TimeTableCacheBuilder timetable, CancellationToken cancellationToken,
        [FromQuery] bool includeBoard = true)
    {
        var key = (nameof(StationPageContext), stationId);
        var context = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            var station = (await Get(stationId, cancellationToken)).Value;
            if (station is null) return null;
            var lineIds = station.Lines.Select(line => line.LineId).ToArray();
            var routes = await db.MetroRoutes.AsNoTracking().Where(route => lineIds.Contains(route.LineId)
                    && route.Stops.Any(stop => stop.StationId == stationId))
                .Select(RouteDetails.Projection).ToArrayAsync(cancellationToken);
            var stationIds = routes.SelectMany(route => route.Stops.Select(stop => stop.StationId)).ToHashSet();
            var stations = await db.Stations.AsNoTracking().Where(item => stationIds.Contains(item.Id))
                .Select(item => new CachedStation(item.Id, item.NameFa, item.NameEn, item.Latitude, item.Longitude, (item.IsOperational ? "operational" : "planned"),
                    item.Lines.Select(line => new StationLineInfo(line.LineId, line.IsOperational)).ToArray()))
                .ToArrayAsync(cancellationToken);
            var relatedLineIds = lineIds.Concat(stations.SelectMany(item => item.Lines.Select(line => line.LineId))).Distinct().ToArray();
            var relatedLines = await db.MetroLines.AsNoTracking().Where(line => relatedLineIds.Contains(line.Id))
                .OrderBy(line => line.Id).Select(LineInfo.Projection).ToArrayAsync(cancellationToken);
            return new StationPageContext(station, relatedLines.Where(line => lineIds.Contains(line.Id)).ToArray(), routes, stations,
                relatedLines.ToDictionary(line => line.Id, line => line.Color));
        });
        if (context is null) { cache.Remove(key); return NotFound(); }
        var selectedLine = lineId is { } requested && context.Station.Lines.Any(line => line.LineId == requested)
            ? requested : context.Station.Lines.Select(line => (byte?)line.LineId).Order().FirstOrDefault();
        StationTrainBoard? board = null;
        var boardUnavailable = false;
        if (includeBoard && selectedLine is { } selected)
        {
            try { board = await timetable.BuildStationAsync(stationId, selected, TehranTime.Convert(clock.GetUtcNow()), cancellationToken); }
            catch (HolidayCalendarException) { boardUnavailable = true; }
        }
        var needsContribution = int.TryParse(context.Station.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var metroStationId)
            && await db.RemainingStations.AnyAsync(station => station.StationId == metroStationId, cancellationToken);
        return new StationPageData(context.Station, selectedLine, context.Lines, context.Routes, context.Stations, board, boardUnavailable,
            context.LineColors, needsContribution);
    }

    [HttpGet]
    public async Task<StationSummary[]> List(
        [FromQuery, StringLength(200)] string? q,
        [FromQuery] byte? lineId,
        [FromQuery] bool operationalOnly = false,
        [FromQuery, Range(0, 100_000)] int offset = 0,
        [FromQuery, Range(1, 250)] int limit = 200,
        CancellationToken cancellationToken = default)
    {
        var stations = FilterStations(lineId, operationalOnly).OrderBy(s => s.NameEn).ThenBy(s => s.Id)
            .Select(StationSummary.Projection);
        if (string.IsNullOrWhiteSpace(q))
            return await stations.Skip(offset).Take(limit).ToArrayAsync(cancellationToken);

        var term = NormalizeSearch(q);
        var candidates = await stations.ToArrayAsync(cancellationToken);
        return candidates.Where(s => NormalizeSearch(s.NameFa).Contains(term, StringComparison.OrdinalIgnoreCase)
                || NormalizeSearch(s.NameEn).Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.Id.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Skip(offset).Take(limit).ToArray();
    }

    [HttpGet("contribution-candidates")]
    public async Task<ContributionStation[]> ContributionCandidates(CancellationToken cancellationToken)
        => await (from station in FilterStations(null, true)
                  join remaining in db.RemainingStations on station.Id equals remaining.StationId.ToString()
                  where station.Lines.Any(line => line.IsOperational && line.Line.IsOperational)
                  select new ContributionStation(station.Id, station.NameFa, station.NameEn, station.Latitude, station.Longitude,
                      station.Lines.Where(line => line.IsOperational && line.Line.IsOperational).OrderBy(line => line.LineId)
                          .Select(line => new ContributionLine(line.LineId, line.Line.NameFa, line.Line.Color)).ToArray()))
            .ToArrayAsync(cancellationToken);

    public sealed record ContributionStation(string Id, string NameFa, string NameEn, decimal Latitude, decimal Longitude,
        ContributionLine[] Lines);
    public sealed record ContributionLine(byte Id, string NameFa, string Color);

    [HttpGet("nearby")]
    public async Task<ActionResult<NearbyStation[]>> Nearby(
        [FromQuery, Required, Range(-90d, 90d)] double? latitude,
        [FromQuery, Required, Range(-180d, 180d)] double? longitude,
        [FromQuery, Range(1, 100_000)] int? radiusMeters,
        [FromQuery, Range(1, 50)] int limit = 5,
        [FromQuery] bool operationalOnly = true,
        CancellationToken cancellationToken = default)
    {
        var stations = await FilterStations(null, operationalOnly).Select(StationSummary.Projection)
            .ToArrayAsync(cancellationToken);
        return stations.Select(s => new NearbyStation(s, DistanceMeters(latitude!.Value, longitude!.Value, s)))
            .Where(s => radiusMeters is null || s.DistanceMeters <= radiusMeters)
            .OrderBy(s => s.DistanceMeters).ThenBy(s => s.Station.Id, StringComparer.Ordinal)
            .Take(limit).ToArray();
    }

    [HttpGet("{stationId}")]
    public async Task<ActionResult<StationDetails>> Get(string stationId, CancellationToken cancellationToken)
    {
        var station = await db.Stations.AsNoTracking().AsSingleQuery()
            .Where(s => s.Id == stationId)
            .Select(s => new StationDetailsRow(s.Id, s.NameFa, s.NameEn, s.Latitude, s.Longitude, (s.IsOperational ? "operational" : "planned"),
                s.Lines.OrderBy(l => l.LineId).Select(l => new StationLineInfo(l.LineId, l.IsOperational)).ToArray(),
                s.Amenities.FirstOrDefault(),
                s.Entrances.OrderBy(e => e.Code).Select(e => new EntranceInfo(e.Code,
                    e.Latitude, e.Longitude, e.EscalatorUp, e.EscalatorDown, e.Elavator, e.Stairs)).ToArray()))
            .SingleOrDefaultAsync(cancellationToken);
        return station is null ? NotFound() : new StationDetails(station.Id, station.NameFa, station.NameEn,
            station.Latitude, station.Longitude, station.InfrastructureStatus, station.Lines,
            GetAmenities(station.Amenities), station.Entrances);
    }

    private static AmenityInfo[] GetAmenities(StationAmenity? amenities)
    {
        if (amenities is null) return [];
        AmenityInfo[] values =
        [
            new(AmenityType.Restroom, amenities.HasRestroom),
            new(AmenityType.Elevator, amenities.HasElevator),
            new(AmenityType.Atm, amenities.HasAtm),
            new(AmenityType.CoffeeShop, amenities.HasCoffeeShop),
            new(AmenityType.FastFood, amenities.HasFastFood),
            new(AmenityType.GroceryStore, amenities.HasGroceryStore),
            new(AmenityType.FreeWifi, amenities.HasFreeWifi),
            new(AmenityType.PrayerRoom, amenities.HasPrayerRoom),
            new(AmenityType.Parking, amenities.HasParking),
            new(AmenityType.Police, amenities.HasPolice),
        ];
        return values.Where(value => value.IsAvailable.HasValue).ToArray();
    }

    private sealed record StationDetailsRow(string Id, string NameFa, string NameEn, decimal Latitude, decimal Longitude,
        string InfrastructureStatus, StationLineInfo[] Lines, StationAmenity? Amenities, EntranceInfo[] Entrances);

    [HttpGet("{stationId}/departures")]
    public async Task<ActionResult<DepartureBoard>> Departures(
        string stationId,
        [FromQuery] DateOnly? date,
        [FromQuery] TimeOnly? after,
        [FromQuery] byte? lineId,
        [FromQuery, StringLength(100)] string? directionStationId,
        [FromQuery, Range(1, 200)] int limit = 30,
        CancellationToken cancellationToken = default)
    {
        var station = await db.Stations.AsNoTracking().Where(s => s.Id == stationId)
            .Select(s => s.Id).SingleOrDefaultAsync(cancellationToken);
        if (station is null)
            return NotFound();

        var now = TehranTime.Now(clock);
        var serviceDate = date ?? DateOnly.FromDateTime(now);
        var from = after ?? (date.HasValue ? TimeOnly.MinValue : TimeOnly.FromDateTime(now));
        var dayType = ServiceDayType.DefaultCodeFor(serviceDate);
        var departures = await db.ScheduledStopTimes.AsNoTracking()
            .Where(s => s.StationId == station && s.Trip.DayTypeCode == dayType
                && s.DepartureTime != null && (s.DepartureDayOffset > 0 || s.DepartureTime >= from)
                && (lineId == null || s.Trip.ScheduleGroup.Route.LineId == lineId)
                && (directionStationId == null || s.Trip.DirectionStationId == directionStationId)
                && s.Station.IsOperational
                && s.Station.Lines.Any(l => l.IsOperational && l.LineId == s.Trip.ScheduleGroup.Route.LineId)
                && s.Trip.ScheduleGroup.Route.Stops.Any(rs => rs.StationId == s.StationId && rs.IsOperational))
            .OrderBy(s => s.DepartureDayOffset).ThenBy(s => s.DepartureTime).ThenBy(s => s.TripId).ThenBy(s => s.Sequence)
            .Take(limit)
            .Select(s => new DepartureInfo(s.TripId, s.Trip.ScheduleGroup.RouteId, s.Trip.ScheduleGroup.Route.LineId,
                s.Trip.DirectionStationId, s.Trip.DirectionStation.NameFa, s.Trip.DirectionStation.NameEn,
                s.Trip.DestinationStationId, s.Trip.IsExpress, s.DepartureTime!.Value, s.DepartureDayOffset!.Value))
            .ToArrayAsync(cancellationToken);
        return new DepartureBoard(station, serviceDate, dayType, departures);
    }

    [HttpGet("{stationId:int}/boarding-positions")]
    public async Task<ActionResult<BoardingPosition[]>> BoardingPositions(
        int stationId, CancellationToken cancellationToken)
    {
        if (!await db.StationRecords.AnyAsync(station => station.Id == stationId, cancellationToken)) return NotFound();

        return await db.BoardingPositions.AsNoTracking().Include(position => position.Destinations)
            .Where(position => position.StationId == stationId).OrderBy(position => position.TrainConfigurationId)
            .ThenBy(position => position.CarriageNumber)
            .ThenBy(position => position.DoorNumber).ThenBy(position => position.Id).ToArrayAsync(cancellationToken);
    }

    // TODO : For indoor routing, obtain surveyed entrance, platform and corridor geometry with elevator/stair
    // edges, accessible directions and opening hours. Straight-line distance is only useful for finding nearby stations.
    // TODO : Decide how station edits are verified and who can publish them. Require a staff policy, source attribution,
    // optimistic concurrency and an audit trail before adding write endpoints for station details and accessibility.

    private IQueryable<Station> FilterStations(byte? lineId, bool operationalOnly) =>
        db.Stations.AsNoTracking().Where(s => (!operationalOnly || s.IsOperational)
            && (lineId == null || s.Lines.Any(l => l.LineId == lineId && (!operationalOnly || l.IsOperational))));

    private sealed record StationPageContext(StationDetails Station, LineInfo[] Lines, RouteDetails[] Routes, CachedStation[] Stations,
        Dictionary<byte, string> LineColors);

    private static string NormalizeSearch(string value) => value.Trim().Normalize(NormalizationForm.FormC)
        .Replace('ي', 'ی').Replace('ى', 'ی').Replace('ك', 'ک').Replace("\u200c", "");

    private static double DistanceMeters(double latitude, double longitude, StationSummary station)
    {
        const double radians = Math.PI / 180;
        const double earthRadiusMeters = 6_371_000;
        var deltaLatitude = ((double)station.Latitude - latitude) * radians;
        var deltaLongitude = ((double)station.Longitude - longitude) * radians;
        var haversine = Math.Pow(Math.Sin(deltaLatitude / 2), 2)
            + Math.Cos(latitude * radians) * Math.Cos((double)station.Latitude * radians)
            * Math.Pow(Math.Sin(deltaLongitude / 2), 2);
        return 2 * earthRadiusMeters * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0, 1)));
    }
}

public sealed record StationSummary(string Id, string NameFa, string NameEn, decimal Latitude, decimal Longitude,
    string InfrastructureStatus, StationLineInfo[] Lines)
{
    internal static readonly Expression<Func<Station, StationSummary>> Projection =
        s => new StationSummary(s.Id, s.NameFa, s.NameEn, s.Latitude, s.Longitude, (s.IsOperational ? "operational" : "planned"),
            s.Lines.OrderBy(l => l.LineId).Select(l => new StationLineInfo(l.LineId, l.IsOperational)).ToArray());
}

public sealed record StationLineInfo(byte LineId, bool IsOperational);
public sealed record NearbyStation(StationSummary Station, double DistanceMeters);
public sealed record AmenityInfo(AmenityType Type, bool? IsAvailable);
public sealed record EntranceInfo(string Code, decimal? Latitude, decimal? Longitude,
    bool? EscalatorUp, bool? EscalatorDown, bool Elavator, bool Stairs);
public sealed record StationDetails(string Id, string NameFa, string NameEn, decimal Latitude, decimal Longitude,
    string InfrastructureStatus, StationLineInfo[] Lines, AmenityInfo[] Amenities, EntranceInfo[] Entrances);
public sealed record StationPageData(StationDetails Station, byte? SelectedLineId, LineInfo[] Lines,
    RouteDetails[] Routes, CachedStation[] Stations, StationTrainBoard? Board, bool BoardUnavailable,
    Dictionary<byte, string> LineColors, bool NeedsContribution);
public sealed record DepartureBoard(string StationId, DateOnly ServiceDate, string DayTypeCode, DepartureInfo[] Departures);
public sealed record DepartureInfo(long TripId, string RouteId, byte LineId, string DirectionStationId,
    string DirectionNameFa, string DirectionNameEn, string DestinationStationId, bool IsExpress, TimeOnly DepartureTime,
    byte DepartureDayOffset);
