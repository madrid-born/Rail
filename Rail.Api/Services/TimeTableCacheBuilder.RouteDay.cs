using Microsoft.EntityFrameworkCore;
using Rail.Api.Models.Metro;

namespace Rail.Api.Services;

public sealed partial class TimeTableCacheBuilder
{
    public async Task<RouteDailySchedule?> BuildRouteDayAsync(int routeId, DateOnly date, CancellationToken cancellationToken)
    {
        var operational = await (from route in db.RouteRecords
                                 join line in db.MetroLines on route.LineId equals line.Id
                                 where route.Id == routeId && line.IsOperational
                                 select route.Id).AnyAsync(cancellationToken);
        if (!operational) return null;

        var groups = db.Set<ServicePatternRecord>().AsNoTracking().Where(group => group.RouteId == routeId);
        var departures = from trip in db.Set<TripDeparture>().AsNoTracking()
                         join pattern in groups on trip.ScheduleGroupId equals pattern.Id
                         join day in db.ServiceDayTypes on trip.DayTypeId equals day.Id
                         where day.IsOperational
                         select new { Trip = trip, day.Code };
        var offsets = await departures.Select(row => row.Trip.DepartureDayOffset).Distinct().ToArrayAsync(cancellationToken);
        var serviceDates = new Dictionary<(string Code, byte Offset), DateOnly>();
        foreach (var offset in offsets.Where(offset => offset <= date.DayNumber))
        {
            var serviceDate = date.AddDays(-offset);
            var day = await holidays.GetCachedDayAsync(serviceDate, cache, cancellationToken);
            serviceDates.Add((day.DayTypeCode, offset), serviceDate);
        }
        if (serviceDates.Count == 0) return new(date, [], []);

        var codes = serviceDates.Keys.Select(key => key.Code).Distinct().ToArray();
        var trips = await departures.Where(row => codes.Contains(row.Code))
            .OrderBy(row => row.Trip.DepartureDayOffset).ThenBy(row => row.Trip.DepartureTime).ThenBy(row => row.Trip.Id)
            .ToArrayAsync(cancellationToken);
        var dayIds = trips.Select(row => row.Trip.DayTypeId).Distinct().ToArray();
        if (dayIds.Length == 0) return new(date, [], []);
        var stops = await (from pattern in groups
                           join stop in db.Set<ScheduleGroupStop>().AsNoTracking() on pattern.Id equals stop.ScheduleGroupId
                           orderby stop.Sequence
                           select new { Group = pattern, Stop = stop }).ToArrayAsync(cancellationToken);
        var patterns = stops.GroupBy(row => row.Group.Id).ToDictionary(rows => rows.Key, rows => new
        {
            Group = rows.First().Group,
            Stops = rows.Select(row => new RouteScheduleStop(row.Stop.Sequence, FormatId(row.Stop.StationId))).ToArray()
        });

        var legs = await (from pattern in groups
                          join leg in db.Set<TimeDistance>().AsNoTracking() on pattern.Id equals leg.ScheduleGroupId
                          where dayIds.Contains(leg.DayTypeId)
                          select leg).ToArrayAsync(cancellationToken);
        var rules = await (from pattern in groups
                           join rule in db.Set<TravelTimeRule>().AsNoTracking() on pattern.Id equals rule.ScheduleGroupId
                           where dayIds.Contains(rule.DayTypeId)
                           select rule).ToDictionaryAsync(
            rule => (rule.ScheduleGroupId, rule.DayTypeId, rule.FromStopSequence, rule.NextTripIsExpress),
            rule => rule.ExtraSeconds, cancellationToken);

        var dailyTrips = new List<RouteScheduleDeparture>();
        // Match TimetableSeconds: look ahead across groups with the same origin, terminal and direction.
        // Include departures outside the display date in that ordering, even if they will not be returned.
        var services = trips.Where(row => patterns.ContainsKey(row.Trip.ScheduleGroupId)).GroupBy(row =>
        {
            var trip = row.Trip;
            var pattern = patterns[trip.ScheduleGroupId];
            return (trip.DayTypeId, pattern.Stops[0].StationId, pattern.Group.ToTerminalId, pattern.Group.DirectionStationId);
        });
        foreach (var service in services)
        {
            bool? nextIsExpress = null;
            foreach (var (trip, code) in service.Reverse().Select(row => (row.Trip, row.Code)))
            {
                var group = patterns[trip.ScheduleGroupId].Group;
                if (serviceDates.TryGetValue((code, trip.DepartureDayOffset), out var serviceDate))
                    dailyTrips.Add(new(trip.Id, trip.ScheduleGroupId, trip.DayTypeId, serviceDate,
                        At(date, new TimeOnly(trip.DepartureTime.Hour, trip.DepartureTime.Minute, trip.DepartureTime.Second), 0),
                        nextIsExpress));
                nextIsExpress = group.IsExpress;
            }
        }

        var usedPatterns = dailyTrips.Select(trip => (trip.ScheduleGroupId, trip.DayTypeId)).Distinct();
        var legsByPattern = legs.ToLookup(leg => (leg.ScheduleGroupId, leg.DayTypeId));
        var timings = usedPatterns.Select(key =>
        {
            var pattern = patterns[key.ScheduleGroupId];
            return new RouteSchedulePattern(key.ScheduleGroupId, key.DayTypeId, FormatId(pattern.Group.DirectionStationId),
                pattern.Group.IsExpress, pattern.Stops, legsByPattern[key].Select(leg => new RouteScheduleLeg(
                    leg.FromStopSequence, leg.TravelSeconds,
                    rules.GetValueOrDefault((key.ScheduleGroupId, key.DayTypeId, leg.FromStopSequence, false)),
                    rules.GetValueOrDefault((key.ScheduleGroupId, key.DayTypeId, leg.FromStopSequence, true)))).ToArray());
        }).ToArray();
        return new(date, timings, dailyTrips.OrderBy(trip => trip.DepartureAt).ThenBy(trip => trip.Id).ToArray());
    }
}

public sealed record RouteDailySchedule(DateOnly Date, RouteSchedulePattern[] Patterns, RouteScheduleDeparture[] Trips);
public sealed record RouteSchedulePattern(short ScheduleGroupId, int DayTypeId, string DirectionStationId,
    bool IsExpress, RouteScheduleStop[] Stops, RouteScheduleLeg[] Legs);
public sealed record RouteScheduleStop(short Sequence, string StationId);
public sealed record RouteScheduleLeg(short FromSequence, int TravelSeconds, int ExtraBeforeLocal, int ExtraBeforeExpress);
public sealed record RouteScheduleDeparture(long Id, short ScheduleGroupId, int DayTypeId, DateOnly ServiceDate,
    DateTimeOffset DepartureAt, bool? NextIsExpress);
