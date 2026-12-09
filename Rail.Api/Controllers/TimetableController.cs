using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Models.Metro;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Route("api/timetable")]
public sealed class TimetableController(AppDbContext db, TimeProvider clock, TimeTableCacheBuilder cacheBuilder) : ControllerBase
{
    [HttpGet("stations/{stationId}/board")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<StationTrainBoard>> StationBoard(string stationId,
        [FromQuery, Range(1, 255)] byte lineId,
        [FromQuery, StringLength(64)] string? dateTime, CancellationToken cancellationToken,
        [FromQuery] bool compact = false, [FromQuery] string[]? window = null)
    {
        var at = TehranTime.Convert(clock.GetUtcNow());
        if (!string.IsNullOrWhiteSpace(dateTime) && !TehranTime.TryParse(dateTime, out at))
            return BadRequest(new ProblemDetails { Detail = "Use an ISO dateTime; offset-free times are interpreted in Asia/Tehran." });
        if (!await db.Stations.AnyAsync(station => station.Id == stationId
            && station.Lines.Any(line => line.LineId == lineId), cancellationToken)) return NotFound();
        var windows = new Dictionary<string, (string First, string Last)>();
        foreach (var item in window ?? [])
        {
            var parts = item.Split(':');
            if (parts.Length != 3 || parts.Any(part => !int.TryParse(part, out var id) || id <= 0))
                return BadRequest(new ProblemDetails { Detail = "Use routeId:firstStationId:lastStationId for a diagram window." });
            windows[parts[0]] = (parts[1], parts[2]);
        }
        try
        {
            return await cacheBuilder.BuildStationAsync(stationId, lineId, at, cancellationToken, compact, windows);
        }
        catch (HolidayCalendarException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Holiday calendar unavailable");
        }
    }

    [HttpGet("TimeTableCache")]
    [EndpointSummary("TimeTableCache")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<TimeTableCacheTrip[]>> TimeTableCache(
        [FromQuery, StringLength(64)] string? dateTime,
        CancellationToken cancellationToken)
    {
        var at = TehranTime.Convert(clock.GetUtcNow());
        if (!string.IsNullOrWhiteSpace(dateTime) && !TehranTime.TryParse(dateTime, out at))
            return BadRequest(new ProblemDetails { Detail = "Use an ISO dateTime, for example 2026-11-11T14:30:00. Without an offset, time is interpreted in Asia/Tehran." });
        try
        {
            return await cacheBuilder.BuildAsync(at, cancellationToken);
        }
        catch (HolidayCalendarException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Holiday calendar unavailable",
                detail: "The service-day type could not be verified. Retry when holidayapi.ir is available.");
        }
    }

    [HttpGet("day-types")]
    public Task<DayTypeInfo[]> DayTypes(CancellationToken cancellationToken) => db.ServiceDayTypes.AsNoTracking().Where(day => day.IsOperational)
        .OrderBy(d => d.Id).Select(d => new DayTypeInfo(d.Id, d.Code, d.Description)).ToArrayAsync(cancellationToken);

    [HttpGet("routes/{routeId:int:min(1)}/today")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<RouteDailySchedule>> Today(int routeId, CancellationToken cancellationToken)
    {
        try
        {
            var schedule = await cacheBuilder.BuildRouteDayAsync(routeId,
                DateOnly.FromDateTime(TehranTime.Now(clock)), cancellationToken);
            return schedule is null ? NotFound() : schedule;
        }
        catch (HolidayCalendarException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Holiday calendar unavailable");
        }
    }

    [HttpGet("schedule-groups")]
    public Task<ScheduleGroupInfo[]> ScheduleGroups([FromQuery] byte? lineId, CancellationToken cancellationToken) =>
        db.ScheduleGroups.AsNoTracking().Where(g => lineId == null || g.Route.LineId == lineId)
            .OrderBy(g => g.Route.LineId).ThenBy(g => g.Id)
            .Select(g => new ScheduleGroupInfo(g.Id, g.RouteId, g.Route.LineId,
                g.IsBranchService, g.FromTerminalId, g.ToTerminalId)).ToArrayAsync(cancellationToken);

    [HttpGet("schedule-groups/{groupId}/trips")]
    public async Task<ActionResult<ScheduleGroupTimetable>> GroupTrips(
        short groupId,
        [FromQuery] DateOnly? date,
        [FromQuery] TimeOnly? after,
        [FromQuery, Range(0, 100_000)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (!await db.ScheduleGroups.AnyAsync(g => g.Id == groupId, cancellationToken))
            return NotFound();

        var serviceDate = date ?? DateOnly.FromDateTime(TehranTime.Now(clock));
        var dayType = ServiceDayType.DefaultCodeFor(serviceDate);
        var trips = await db.ScheduledTrips.AsNoTracking()
            .Where(t => t.ScheduleGroupId == groupId && t.DayTypeCode == dayType
                && (after == null || t.DepartureDayOffset > 0 || t.DepartureTime >= after))
            .OrderBy(t => t.DepartureDayOffset).ThenBy(t => t.DepartureTime).ThenBy(t => t.Id)
            .Skip(offset).Take(limit)
            .Select(t => new TripSummary(t.Id, t.DirectionStationId, t.OriginStationId, t.DestinationStationId, t.IsExpress,
                t.DepartureTime, t.DepartureDayOffset, t.ArrivalTime, t.ArrivalDayOffset))
            .ToArrayAsync(cancellationToken);
        return new ScheduleGroupTimetable(groupId, serviceDate, dayType, trips);
    }

    [HttpGet("trips/{tripId:long}/stops")]
    public async Task<ActionResult<StationBoardStop[]>> TripStops(long tripId, [FromQuery, BindRequired] DateOnly serviceDate,
        CancellationToken cancellationToken)
    {
        var stops = await cacheBuilder.BuildTripStopsAsync(tripId, serviceDate, cancellationToken);
        return stops.Length == 0 ? NotFound() : stops;
    }

    [HttpGet("trips/{tripId:long}")]
    public async Task<ActionResult<TripDetails>> Trip(long tripId, CancellationToken cancellationToken)
    {
        var trip = await db.ScheduledTrips.AsNoTracking().Where(t => t.Id == tripId)
            .Select(t => new TripDetails(t.Id, t.ScheduleGroupId, t.ScheduleGroup.RouteId, t.ScheduleGroup.Route.LineId,
                t.DayTypeCode, t.DirectionStationId, t.OriginStationId, t.DestinationStationId, t.IsExpress,
                t.DepartureTime, t.DepartureDayOffset, t.ArrivalTime, t.ArrivalDayOffset, Array.Empty<TripStopInfo>()))
            .SingleOrDefaultAsync(cancellationToken);
        if (trip is null) return NotFound();

        var stops = await db.ScheduledStopTimes.AsNoTracking().Where(s => s.TripId == tripId)
            .OrderBy(s => s.Sequence).Select(s => new TripStopInfo(s.Sequence, s.StationId,
                s.Station.NameFa, s.Station.NameEn, s.ArrivalTime, s.ArrivalDayOffset,
                s.DepartureTime, s.DepartureDayOffset)).ToArrayAsync(cancellationToken);
        return trip with { Stops = stops };
    }

    // TODO : For live arrivals, choose an official operator feed and match its service-date trip IDs to these schedules.
    // Record observation times and expiry, reconcile cancelled or short-turned trains, and fall back to scheduled data
    // when the feed is stale. Expose the source and observation time so riders can distinguish live and scheduled times.
    // TODO : If the operator provides crowding data, establish its granularity, freshness and display thresholds.
    // Mark unavailable readings as unknown and avoid predicting occupancy from the published timetable alone.
}

public sealed record DayTypeInfo(int Id, string Code, string Description);
public sealed record ScheduleGroupInfo(short Id, string RouteId, byte LineId, bool IsBranchService,
    string FromTerminalId, string ToTerminalId);
public sealed record ScheduleGroupTimetable(short ScheduleGroupId, DateOnly ServiceDate, string DayTypeCode, TripSummary[] Trips);
public sealed record TripSummary(long Id, string DirectionStationId, string OriginStationId, string DestinationStationId,
    bool IsExpress, TimeOnly DepartureTime, byte DepartureDayOffset, TimeOnly ArrivalTime, byte ArrivalDayOffset);
public sealed record TripDetails(long Id, short ScheduleGroupId, string RouteId, byte LineId, string DayTypeCode,
    string DirectionStationId, string OriginStationId, string DestinationStationId, bool IsExpress, TimeOnly DepartureTime,
    byte DepartureDayOffset, TimeOnly ArrivalTime, byte ArrivalDayOffset, TripStopInfo[] Stops);
public sealed record TripStopInfo(short Sequence, string StationId, string NameFa, string NameEn, TimeOnly ArrivalTime,
    short ArrivalDayOffset, TimeOnly? DepartureTime, byte? DepartureDayOffset);
