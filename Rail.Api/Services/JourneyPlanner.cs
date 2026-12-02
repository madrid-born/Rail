using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Models.Metro;

namespace Rail.Api.Services;

public sealed class JourneyPlanner(AppDbContext db, HolidayCalendar? holidays = null)
{
    public async Task<JourneyLeg[]?> FindAsync(string origin, string destination, DateTime start, DateTime end,
        int fallbackTransferMinutes, CancellationToken cancellationToken)
        => await FindAsync(new Dictionary<string, int> { [origin] = 0 },
            new Dictionary<string, int> { [destination] = 0 }, start, end, fallbackTransferMinutes, cancellationToken);

    public async Task<JourneyLeg[]?> FindAsync(IReadOnlyDictionary<string, int> accessSeconds,
        IReadOnlyDictionary<string, int> exitSeconds, DateTime start, DateTime end,
        int fallbackTransferMinutes, CancellationToken cancellationToken, bool arriveBy = false,
        bool useRequestedTransferTime = false, DateTime? observedAt = null, IReadOnlyList<string>? viaStationIds = null)
        => (await FindAlternativesAsync(accessSeconds, exitSeconds, start, end, fallbackTransferMinutes,
            cancellationToken, arriveBy, useRequestedTransferTime, observedAt, viaStationIds, 1)).FirstOrDefault();

    public async Task<JourneyLeg[][]> FindAlternativesAsync(IReadOnlyDictionary<string, int> accessSeconds,
        IReadOnlyDictionary<string, int> exitSeconds, DateTime start, DateTime end,
        int fallbackTransferMinutes, CancellationToken cancellationToken, bool arriveBy = false,
        bool useRequestedTransferTime = false, DateTime? observedAt = null, IReadOnlyList<string>? viaStationIds = null,
        int limit = 6, Func<string, DateTime, bool, int>? accessDuration = null,
        Func<string, DateTime, bool, int>? exitDuration = null, IReadOnlyDictionary<DateOnly, string>? serviceDays = null,
        bool exitArrivalIsNondecreasing = false)
    {
        var required = (viaStationIds ?? []).Distinct().Select((id, index) => (id, bit: 1 << index))
            .ToDictionary(item => item.id, item => item.bit);
        if (required.Count > 8) throw new ArgumentException("Choose at most eight required stations.", nameof(viaStationIds));
        var maxOffset = await db.ScheduledStopTimes.MaxAsync(s => s.DepartureDayOffset, cancellationToken) ?? 0;
        var startDate = DateOnly.FromDateTime(start);
        var firstDate = startDate.AddDays(-Math.Min(maxOffset, startDate.DayNumber));
        var lastDate = DateOnly.FromDateTime(end);
        var serviceDates = new List<(DateOnly Date, string DayType)>();
        for (var dayNumber = firstDate.DayNumber; dayNumber <= lastDate.DayNumber; dayNumber++)
        {
            var date = DateOnly.FromDayNumber(dayNumber);
            var dayType = serviceDays?.GetValueOrDefault(date) ?? (holidays is null
                ? ServiceDayType.DefaultCodeFor(date)
                : (await holidays.GetDayAsync(date, cancellationToken)).DayTypeCode);
            serviceDates.Add((date, dayType));
        }
        var datesByType = serviceDates.ToLookup(day => day.DayType, day => day.Date);
        var dayTypes = datesByType.Select(group => group.Key).ToArray();

        var stops = await db.ScheduledStopTimes.AsNoTracking()
            .Where(s => dayTypes.Contains(s.Trip.DayTypeCode))
            .OrderBy(s => s.TripId).ThenBy(s => s.Sequence)
            .Select(s => new TimedStop(s.TripId, s.Trip.DayTypeCode, s.Trip.ScheduleGroup.RouteId,
                s.Trip.ScheduleGroup.Route.LineId, s.Trip.DirectionStationId, s.Trip.IsExpress, s.StationId,
                s.ArrivalTime, s.ArrivalDayOffset, s.DepartureTime, s.DepartureDayOffset,
                s.Station.IsOperational
                    && s.Station.Lines.Any(l => l.IsOperational && l.LineId == s.Trip.ScheduleGroup.Route.LineId)
                    && s.Trip.ScheduleGroup.Route.Stops.Any(rs => rs.StationId == s.StationId && rs.IsOperational)))
            .ToArrayAsync(cancellationToken);
        var transferRules = (await db.TransferRules.AsNoTracking().ToArrayAsync(cancellationToken))
            .ToLookup(r => (r.StationId, r.FromLineId, r.ToLineId));

        var boardings = BuildBoardings(stops, datesByType, start.Ticks, end.Ticks, cancellationToken);
        var departures = arriveBy ? null : GroupDepartures(boardings,
            exitDuration is null || exitArrivalIsNondecreasing, exitDuration is not null, cancellationToken);
        var alightings = arriveBy ? boardings.Select(boarding => boarding.Run).Distinct()
            .SelectMany(run => run.Stops.Select((stop, index) => (run, stop, index)))
            .Where(item => item.index > 0 && item.stop.CanUseStation)
            .ToLookup(item => item.stop.StationId) : null;
        JourneyLeg[]? SearchFor(IReadOnlyDictionary<string, int> access, IReadOnlyDictionary<string, int> exit)
            => arriveBy ? SearchReverse(access, exit, start.Ticks, end.Ticks,
                fallbackTransferMinutes * 60, alightings!, transferRules, useRequestedTransferTime,
                (observedAt ?? start).Ticks, cancellationToken, required, accessDuration, exitDuration)
            : Search(access, exit, start.Ticks, end.Ticks, fallbackTransferMinutes * 60,
                departures!, transferRules, cancellationToken, useRequestedTransferTime, (observedAt ?? start).Ticks, required, accessDuration, exitDuration);
        var initial = SearchFor(accessSeconds, exitSeconds);
        if (limit <= 1) return initial is { Length: > 0 } ? [initial] : [];
        var choices = new List<JourneyLeg[]>();
        if (initial is { Length: > 0 }) choices.Add(initial);
        // Reuse the timetable and street estimates while varying the boarding/alighting station.
        foreach (var (station, seconds) in accessSeconds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var legs = SearchFor(new Dictionary<string, int> { [station] = seconds }, exitSeconds);
            if (legs is { Length: > 0 }) choices.Add(legs);
        }
        foreach (var (station, seconds) in exitSeconds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var legs = SearchFor(accessSeconds, new Dictionary<string, int> { [station] = seconds });
            if (legs is { Length: > 0 }) choices.Add(legs);
        }
        double Duration(JourneyLeg[] legs)
        {
            var departure = arriveBy ? legs[0].DepartureLocal.AddSeconds(-(accessDuration?.Invoke(legs[0].FromStationId, legs[0].DepartureLocal, true) ?? accessSeconds[legs[0].FromStationId])) : start;
            return (legs[^1].ArrivalLocal.AddSeconds(exitDuration?.Invoke(legs[^1].ToStationId, legs[^1].ArrivalLocal, false) ?? exitSeconds[legs[^1].ToStationId]) - departure).TotalSeconds;
        }
        return choices.OrderBy(Duration).ThenBy(legs => legs.Length)
            .DistinctBy(legs => (legs[0].FromStationId, legs[^1].ToStationId))
            .Take(Math.Clamp(limit, 1, 6)).ToArray();
    }

    private static List<Boarding> BuildBoardings(TimedStop[] stops,
        ILookup<string, DateOnly> datesByType, long start, long end, CancellationToken cancellationToken)
    {
        var boardings = new List<Boarding>();
        foreach (var group in stops.GroupBy(s => s.TripId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var trip = group.ToArray();
            var first = trip[0];
            // Do not route through a malformed trip whose stop times go backwards.
            if (trip.Zip(trip.Skip(1)).Any(pair => pair.Second.ArrivalTicks < (pair.First.DepartureTicks ?? pair.First.ArrivalTicks)))
                continue;

            foreach (var date in datesByType[first.DayTypeCode])
            {
                var run = new Run(date, first.TripId, new ServiceRoute(first.RouteId, first.LineId),
                    first.DirectionStationId, first.IsExpress, trip, date.ToDateTime(TimeOnly.MinValue).Ticks);
                for (var index = 0; index < trip.Length - 1; index++)
                {
                    var stop = trip[index];
                    if (stop.CanUseStation && stop.DepartureTicks is { } relativeDeparture)
                    {
                        var departure = run.MidnightTicks + relativeDeparture;
                        if (departure >= start && departure <= end)
                            boardings.Add(new Boarding(run, index, departure));
                    }
                }
            }
        }

        return boardings;
    }

    private static Dictionary<string, DepartureGroup[]> GroupDepartures(List<Boarding> boardings,
        bool useFirstReachable, bool exitDurationVaries, CancellationToken cancellationToken)
    {
        var runGroups = new Dictionary<Run, int>();
        if (useFirstReachable)
        {
            // Within a group every run visits the same stops and cannot overtake an earlier run.
            // Taking the first reachable run then preserves both arrival time and required-station progress.
            foreach (var route in boardings.Select(boarding => boarding.Run).Distinct().GroupBy(run => run.Route))
            {
                var lastRuns = new List<Run>();
                foreach (var run in route.OrderBy(run => run.MidnightTicks + run.Stops[0].ArrivalTicks))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var group = lastRuns.FindIndex(previous => CanFollow(previous, run, exitDurationVaries));
                    if (group < 0)
                    {
                        group = lastRuns.Count;
                        lastRuns.Add(run);
                    }
                    else lastRuns[group] = run;
                    runGroups.Add(run, group);
                }
            }
        }
        return boardings.GroupBy(boarding => boarding.Run.Stops[boarding.StopIndex].StationId)
            .ToDictionary(station => station.Key, station => station
                .GroupBy(boarding => (boarding.Run.Route, Group: runGroups.GetValueOrDefault(boarding.Run),
                    StopIndex: useFirstReachable ? boarding.StopIndex : 0))
                .Select(group => new DepartureGroup(group.Key.Route, group.OrderBy(boarding => boarding.Departure).ToArray(),
                    useFirstReachable)).ToArray());
    }

    private static bool CanFollow(Run previous, Run run, bool exitDurationVaries)
    {
        if (previous.Stops.Length != run.Stops.Length || previous.IsExpress != run.IsExpress
            || previous.DirectionStationId != run.DirectionStationId) return false;
        var offset = run.MidnightTicks - previous.MidnightTicks;
        for (var index = 0; index < run.Stops.Length; index++)
        {
            var first = previous.Stops[index];
            var second = run.Stops[index];
            // Whole-second duration rounding preserves arrival order on the same fractional-second grid.
            if (first.StationId != second.StationId || first.CanUseStation != second.CanUseStation
                || (first.DepartureTicks is null) != (second.DepartureTicks is null)
                || first.ArrivalTicks > offset + second.ArrivalTicks
                || (exitDurationVaries && first.ArrivalTicks % TimeSpan.TicksPerSecond != second.ArrivalTicks % TimeSpan.TicksPerSecond)
                || first.DepartureTicks > offset + second.DepartureTicks) return false;
        }
        return true;
    }

    private static JourneyLeg[]? Search(IReadOnlyDictionary<string, int> accessSeconds,
        IReadOnlyDictionary<string, int> exitSeconds, long start, long end, int fallbackSeconds,
        Dictionary<string, DepartureGroup[]> boardings,
        ILookup<(string StationId, byte FromLineId, byte ToLineId), TransferRule> transferRules,
        CancellationToken cancellationToken, bool useRequestedTransferTime, long? observedAt, IReadOnlyDictionary<string, int> required,
        Func<string, DateTime, bool, int>? accessDuration, Func<string, DateTime, bool, int>? exitDuration)
    {
        // Reaching the same station earlier cannot discard a path that has visited more required stations.
        var allRequired = (1 << required.Count) - 1;
        var best = new Dictionary<(string, ServiceRoute?, int), long>();
        var queue = new PriorityQueue<Label, long>();
        foreach (var (station, walk) in accessSeconds)
        {
            var arrival = start + (long)(accessDuration?.Invoke(station, new DateTime(start), false) ?? walk) * TimeSpan.TicksPerSecond;
            var visited = required.GetValueOrDefault(station);
            best[(station, null, visited)] = arrival;
            queue.Enqueue(new Label(station, null, arrival, null, null, visited), arrival);
        }
        Label? winner = null;
        var bestFinish = long.MaxValue;
        var firstBoardedStop = new Dictionary<(DateOnly, long, int), int>();

        while (queue.TryDequeue(out var label, out _))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (label.Arrival != best[(label.StationId, label.Route, label.Visited)])
                continue;
            if (label.Arrival > bestFinish) break;
            if (label.Visited == allRequired && label.Leg is not null && exitSeconds.TryGetValue(label.StationId, out var exit))
            {
                var finish = label.Arrival + (long)(exitDuration?.Invoke(label.StationId, new DateTime(label.Arrival), false) ?? exit) * TimeSpan.TicksPerSecond;
                if (finish <= end && (finish < bestFinish || (finish == bestFinish && winner is not null
                    && ReadLegs(label).Length < ReadLegs(winner).Length)))
                {
                    bestFinish = finish;
                    winner = label;
                }
            }
            if (!boardings.TryGetValue(label.StationId, out var routes))
                continue;

            foreach (var route in routes)
            {
                var transfer = GetTransfer(label, route.Route, transferRules, fallbackSeconds, useRequestedTransferTime);
                var earliestBoarding = label.Arrival + (transfer?.MinimumSeconds ?? 0) * TimeSpan.TicksPerSecond;
                var first = route.FirstBoardingAt(earliestBoarding);
                var count = route.FirstOnly ? Math.Min(first + 1, route.Boardings.Length) : route.Boardings.Length;
                for (var candidate = first; candidate < count; candidate++)
                {
                    var boarding = route.Boardings[candidate];
                    var run = boarding.Run;
                    var runKey = (run.ServiceDate, run.TripId, label.Visited);
                    // A run boarded upstream already offers the same arrivals at all later stops.
                    if (firstBoardedStop.TryGetValue(runKey, out var previousStop) && previousStop <= boarding.StopIndex)
                        continue;
                    firstBoardedStop[runKey] = boarding.StopIndex;

                    var visited = label.Visited;
                    for (var index = boarding.StopIndex + 1; index < run.Stops.Length; index++)
                    {
                        var stop = run.Stops[index];
                        var arrival = run.MidnightTicks + stop.ArrivalTicks;
                        if (arrival > end)
                            break;
                        if (!stop.CanUseStation)
                            continue;

                        visited |= required.GetValueOrDefault(stop.StationId);
                        var key = (stop.StationId, (ServiceRoute?)run.Route, visited);
                        if (best.TryGetValue(key, out var previousArrival) && previousArrival <= arrival)
                            continue;

                        var leg = new JourneyLeg(run.TripId, run.ServiceDate, run.Route.RouteId, run.Route.LineId,
                            run.DirectionStationId, run.IsExpress, label.StationId, stop.StationId, new DateTime(boarding.Departure),
                            new DateTime(arrival), index - boarding.StopIndex, transfer,
                            new DateTime(run.MidnightTicks + run.Stops[boarding.StopIndex].ArrivalTicks),
                            TrainPosition(run, observedAt ?? start));
                        best[key] = arrival;
                        queue.Enqueue(new Label(stop.StationId, run.Route, arrival, label, leg, visited), arrival);
                    }
                }
            }
        }
        return winner is null ? null : ReadLegs(winner);
    }

    private static TransferInfo? GetTransfer(Label label, ServiceRoute route,
        ILookup<(string StationId, byte FromLineId, byte ToLineId), TransferRule> rules, int fallbackSeconds,
        bool useRequestedTransferTime = false)
    {
        if (label.Route is not { } previous)
            return null;
        if (useRequestedTransferTime) return new TransferInfo(fallbackSeconds, "user_selected", false);

        var rule = rules[(label.StationId, previous.LineId, route.LineId)]
            .Where(r => (r.FromRouteId == null || r.FromRouteId == previous.RouteId)
                && (r.ToRouteId == null || r.ToRouteId == route.RouteId))
            .OrderByDescending(r => (r.FromRouteId == null ? 0 : 1) + (r.ToRouteId == null ? 0 : 1))
            .ThenByDescending(r => r.WalkSeconds)
            .FirstOrDefault();
        return rule is null
            ? new TransferInfo(fallbackSeconds, "estimated", true)
            : new TransferInfo(rule.WalkSeconds, "stored", false);
    }

    private static JourneyLeg[] ReadLegs(Label label)
    {
        var legs = new List<JourneyLeg>();
        for (var cursor = label; cursor.Leg is not null; cursor = cursor.Previous!)
            legs.Add(cursor.Leg);
        legs.Reverse();
        return legs.ToArray();
    }

    private static JourneyLeg[]? SearchReverse(IReadOnlyDictionary<string, int> accessSeconds,
        IReadOnlyDictionary<string, int> exitSeconds, long start, long end, int transferSeconds,
        ILookup<string, (Run run, TimedStop stop, int index)> alightings,
        ILookup<(string StationId, byte FromLineId, byte ToLineId), TransferRule> rules,
        bool useRequestedTransferTime, long observedAt, CancellationToken cancellationToken, IReadOnlyDictionary<string, int> required,
        Func<string, DateTime, bool, int>? accessDuration, Func<string, DateTime, bool, int>? exitDuration)
    {
        var queue = new PriorityQueue<Label, long>();
        var allRequired = (1 << required.Count) - 1;
        var best = new Dictionary<(string, ServiceRoute?, int), long>();
        foreach (var (station, seconds) in exitSeconds)
        {
            var latest = end - (long)(exitDuration?.Invoke(station, new DateTime(end), true) ?? seconds) * TimeSpan.TicksPerSecond;
            var visited = required.GetValueOrDefault(station);
            best[(station, null, visited)] = latest;
            queue.Enqueue(new(station, null, latest, null, null, visited), -latest);
        }
        Label? winner = null;
        var latestStart = long.MinValue;
        while (queue.TryDequeue(out var label, out _))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (best[(label.StationId, label.Route, label.Visited)] != label.Arrival) continue;
            if (label.Arrival < latestStart) break;
            if (label.Visited == allRequired && label.Leg is not null && accessSeconds.TryGetValue(label.StationId, out var access))
            {
                var departure = label.Arrival - (long)(accessDuration?.Invoke(label.StationId, new DateTime(label.Arrival), true) ?? access) * TimeSpan.TicksPerSecond;
                if (departure >= start && departure > latestStart) { latestStart = departure; winner = label; }
            }
            foreach (var (run, stop, index) in alightings[label.StationId])
            {
                var transfer = label.Route is { } nextRoute
                    ? GetTransfer(label with { Route = run.Route }, nextRoute, rules, transferSeconds, useRequestedTransferTime) : null;
                var arrival = run.MidnightTicks + stop.ArrivalTicks;
                if (arrival + (transfer?.MinimumSeconds ?? 0) * TimeSpan.TicksPerSecond > label.Arrival) continue;
                // An earlier train may encounter heavier traffic than the deadline's
                // backward estimate, so recheck the actual exit time and access budget.
                if (label.Leg is null && exitDuration is not null
                    && arrival + (long)exitDuration(label.StationId, new DateTime(arrival), false) * TimeSpan.TicksPerSecond > end)
                    continue;
                var onward = label.Leg is null ? label : label with { Leg = label.Leg with { Transfer = transfer } };
                var visited = label.Visited;
                for (var from = index - 1; from >= 0; from--)
                {
                    var boarding = run.Stops[from];
                    if (!boarding.CanUseStation || boarding.DepartureTicks is not { } departureTicks) continue;
                    var departure = run.MidnightTicks + departureTicks;
                    if (departure < start) continue;
                    visited |= required.GetValueOrDefault(boarding.StationId);
                    var key = (boarding.StationId, (ServiceRoute?)run.Route, visited);
                    if (best.TryGetValue(key, out var known) && known >= departure) continue;
                    best[key] = departure;
                    var leg = new JourneyLeg(run.TripId, run.ServiceDate, run.Route.RouteId, run.Route.LineId,
                        run.DirectionStationId, run.IsExpress, boarding.StationId, label.StationId,
                        new(departure), new(arrival), index - from, null,
                        new DateTime(run.MidnightTicks + boarding.ArrivalTicks), TrainPosition(run, observedAt));
                    queue.Enqueue(new(boarding.StationId, run.Route, departure, onward, leg, visited), -departure);
                }
            }
        }
        if (winner is null) return null;
        var legs = new List<JourneyLeg>();
        for (var cursor = winner; cursor.Leg is not null; cursor = cursor.Previous!) legs.Add(cursor.Leg);
        return legs.ToArray();
    }

    private static JourneyTrainPosition TrainPosition(Run run, long at)
    {
        for (var index = 0; index < run.Stops.Length; index++)
        {
            var stop = run.Stops[index];
            var arrival = run.MidnightTicks + stop.ArrivalTicks;
            var departure = run.MidnightTicks + (stop.DepartureTicks ?? stop.ArrivalTicks);
            if (at < arrival)
                return index == 0 ? new("not_departed", null, null, null)
                    : new("between_stations", null, run.Stops[index - 1].StationId, stop.StationId);
            if (at <= departure) return new("at_station", stop.StationId, null, null);
        }
        return new("finished", run.Stops[^1].StationId, null, null);
    }

    private sealed record TimedStop(long TripId, string DayTypeCode, string RouteId, byte LineId,
        string DirectionStationId, bool IsExpress, string StationId, TimeOnly Arrival, short ArrivalOffset,
        TimeOnly? Departure, byte? DepartureOffset, bool CanUseStation)
    {
        public long ArrivalTicks => ArrivalOffset * TimeSpan.TicksPerDay + Arrival.Ticks;
        public long? DepartureTicks => DepartureOffset * TimeSpan.TicksPerDay + Departure?.Ticks;
    }

    private readonly record struct ServiceRoute(string RouteId, byte LineId);
    private sealed record Run(DateOnly ServiceDate, long TripId, ServiceRoute Route, string DirectionStationId,
        bool IsExpress, TimedStop[] Stops, long MidnightTicks);
    private sealed record Boarding(Run Run, int StopIndex, long Departure);
    private sealed record DepartureGroup(ServiceRoute Route, Boarding[] Boardings, bool FirstOnly)
    {
        public int FirstBoardingAt(long earliest)
        {
            var first = 0;
            var end = Boardings.Length;
            while (first < end)
            {
                var middle = first + (end - first) / 2;
                if (Boardings[middle].Departure < earliest) first = middle + 1;
                else end = middle;
            }
            return first;
        }
    }
    private sealed record Label(string StationId, ServiceRoute? Route, long Arrival, Label? Previous, JourneyLeg? Leg, int Visited = 0);
}

public sealed record JourneyLeg(long TripId, DateOnly ServiceDate, string RouteId, byte LineId, string DirectionStationId,
    bool IsExpress, string FromStationId, string ToStationId, DateTime DepartureLocal, DateTime ArrivalLocal,
    int StopCount, TransferInfo? Transfer, DateTime? BoardingArrivalLocal = null, JourneyTrainPosition? TrainPosition = null);
public sealed record TransferInfo(int MinimumSeconds, string Confidence, bool UsedFallback);
public sealed record JourneyTrainPosition(string Status, string? StationId, string? FromStationId, string? ToStationId);
