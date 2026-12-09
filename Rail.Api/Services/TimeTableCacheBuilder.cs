using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Rail.Api.Models;

namespace Rail.Api.Services;

public sealed partial class TimeTableCacheBuilder(AppDbContext db, HolidayCalendar holidays, IMemoryCache cache)
{
    public async Task<StationTrainBoard> BuildStationAsync(string stationId, byte lineId, DateTimeOffset at,
        CancellationToken cancellationToken, bool compact = false,
        IReadOnlyDictionary<string, (string First, string Last)>? windows = null)
    {
        var date = DateOnly.FromDateTime(at.DateTime);
        var until = at.AddHours(24);
        var schedule = await LoadLineSchedule(lineId, cancellationToken);
        var station = db.Database.IsSqlServer() ? stationId.TrimEnd(' ') : stationId;
        var routes = schedule.RoutesByStation[station].ToDictionary(route => route.RouteId, route => route.CanBoard);
        var templates = routes.Keys.SelectMany(route => schedule.TripsByRoute[route]).ToArray();
        var occurrences = new List<(TripTemplate Trip, DateOnly Date, bool Active)>();
        var arrivals = new List<StationNextArrival>();
        var maximumOffset = templates.Length == 0 ? 0 : templates.Max(trip => (int)trip.ArrivalDayOffset);
        for (var offset = -Math.Min(maximumOffset, date.DayNumber); offset <= 1; offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var serviceDate = date.AddDays(offset);
            TimeTableServiceDay? day = null;
            foreach (var trip in templates)
            {
                if (At(serviceDate, trip.ArrivalTime, trip.ArrivalDayOffset) < at) continue;
                var departure = At(serviceDate, trip.DepartureTime, trip.DepartureDayOffset);
                if (departure > until) continue;
                day ??= await holidays.GetCachedDayAsync(serviceDate, cache, cancellationToken);
                if (trip.DayTypeCode != day.DayTypeCode) continue;

                occurrences.Add((trip, serviceDate, departure <= at));
                if (!routes[trip.RouteId]) continue;
                foreach (var stop in trip.Stops)
                {
                    if (stop.Station != station) continue;
                    var target = TimeStop(serviceDate, stop);
                    if ((target.DepartureAt ?? target.ArrivalAt) >= at && target.ArrivalAt <= until)
                        arrivals.Add(new StationNextArrival(trip.RouteId, trip.DirectionStationId, trip.Id,
                            serviceDate, target.ArrivalAt, target.DepartureAt));
                }
            }
        }

        var validity = new Dictionary<long, bool>();
        bool IsValid(long id)
        {
            if (!validity.TryGetValue(id, out var valid))
                validity[id] = valid = ValidStops(TimedStops(date, schedule.TripsById[id].Stops));
            return valid;
        }

        var next = arrivals.GroupBy(arrival => (arrival.RouteId, arrival.DirectionStationId))
            .Select(group => group.OrderBy(arrival => arrival.ArrivalAt).ThenBy(arrival => arrival.TripId)
                .FirstOrDefault(arrival => IsValid(arrival.TripId)))
            .OfType<StationNextArrival>().ToArray();
        var needed = next.Select(arrival => (arrival.TripId, arrival.ServiceDate)).ToHashSet();
        var wanted = occurrences.Where(item => item.Active).Select(item => item.Trip.Id)
            .Concat(next.Select(arrival => arrival.TripId)).ToHashSet();
        var trips = new List<StationBoardTrip>();
        foreach (var (trip, serviceDate, _) in occurrences)
        {
            if (!wanted.Contains(trip.Id) || !IsValid(trip.Id)) continue;
            var stops = TimedStops(serviceDate, trip.Stops);
            var position = Position(at, stops);
            if (!needed.Contains((trip.Id, serviceDate)) && (position is null ||
                (windows is not null && windows.TryGetValue(trip.RouteId, out var window)
                    && schedule.RouteIndices.TryGetValue(trip.RouteId, out var indices)
                    && !IsInWindow(position, window, indices, stops, at)))) continue;
            var displayedStops = compact ? stops.Where((stop, index) => index == 0 || index == stops.Length - 1
                || stop.Station == position?.FromStation || stop.Station == position?.ToStation) : stops;
            trips.Add(new StationBoardTrip(trip.Id, serviceDate, trip.RouteId, trip.LineId, trip.DirectionStationId,
                position, displayedStops.Select(stop => new StationBoardStop(stop.Sequence, stop.Station, stop.ArrivalAt, stop.DepartureAt)).ToArray()));
        }

        return new StationTrainBoard(stationId, lineId, at, until, next,
            trips.OrderBy(trip => trip.Stops[0].ArrivalAt).ThenBy(trip => trip.Id).ToArray());
    }

    private static bool IsInWindow(TimeTablePosition position, (string First, string Last) window,
        Dictionary<string, int> indices, TimedStop[] stops, DateTimeOffset at)
    {
        if (!indices.TryGetValue(window.First, out var first) || !indices.TryGetValue(window.Last, out var last)) return true;
        if (position.Station is { } station)
            return indices.TryGetValue(station, out var index) && index >= first && index <= last;

        if (position.FromStation is not { } from || position.ToStation is not { } to
            || !indices.TryGetValue(from, out var fromIndex) || !indices.TryGetValue(to, out var toIndex)) return true;
        var departure = Array.Find(stops, stop => stop.Station == from)?.DepartureAt;
        var arrival = Array.Find(stops, stop => stop.Station == to)?.ArrivalAt;
        var progress = departure is { } start && arrival is { } end && end > start
            ? Math.Clamp((at - start).TotalSeconds / (end - start).TotalSeconds, 0, 1) : .5;
        var positionIndex = fromIndex + (toIndex - fromIndex) * progress;
        return positionIndex >= first && positionIndex <= last;
    }

    public async Task<StationBoardStop[]> BuildTripStopsAsync(long tripId, DateOnly serviceDate, CancellationToken cancellationToken)
    {
        var stops = await db.ScheduledStopTimes.AsNoTracking().Where(stop => stop.TripId == tripId)
            .OrderBy(stop => stop.Sequence).Select(stop => new StopTemplate(stop.Sequence, stop.StationId,
                stop.ArrivalTime, stop.ArrivalDayOffset, stop.DepartureTime, stop.DepartureDayOffset))
            .ToArrayAsync(cancellationToken);
        if (stops.Any(stop => stop.ArrivalDayOffset < -serviceDate.DayNumber
            || stop.ArrivalDayOffset > DateOnly.MaxValue.DayNumber - serviceDate.DayNumber
            || stop.DepartureDayOffset > DateOnly.MaxValue.DayNumber - serviceDate.DayNumber)) return [];
        return TimedStops(serviceDate, stops)
            .Select(stop => new StationBoardStop(stop.Sequence, stop.Station, stop.ArrivalAt, stop.DepartureAt)).ToArray();
    }

    public async Task<TimeTableCacheTrip[]> BuildAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        var local = at.DateTime;
        var date = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);
        var currentDay = await holidays.GetDayAsync(date, cancellationToken);

        // Include overnight templates of other day types: their service day may be yesterday.
        var templates = await db.ScheduledTrips.AsNoTracking()
            .Where(trip => trip.ArrivalDayOffset > 0
                || (trip.DayTypeCode == currentDay.DayTypeCode && trip.DepartureDayOffset == 0
                    && trip.DepartureTime <= time && trip.ArrivalTime > time))
            .OrderBy(trip => trip.Id)
            .Select(trip => new TripTemplate(trip.Id, trip.ScheduleGroup.RouteId,
                trip.ScheduleGroup.Route.LineId, trip.DayTypeCode, trip.DirectionStationId,
                trip.DepartureTime, trip.DepartureDayOffset, trip.ArrivalTime, trip.ArrivalDayOffset,
                trip.StopTimes.OrderBy(stop => stop.Sequence).Select(stop => new StopTemplate(stop.Sequence,
                    stop.StationId,
                    stop.ArrivalTime, stop.ArrivalDayOffset, stop.DepartureTime, stop.DepartureDayOffset)).ToArray()))
            .ToArrayAsync(cancellationToken);

        var trips = new List<(DateTimeOffset DepartureAt, DateOnly ServiceDate, TimeTableCacheTrip Trip)>();
        var maximumOffset = templates.Length == 0 ? 0 : templates.Max(trip => (int)trip.ArrivalDayOffset);
        for (var offset = 0; offset <= Math.Min(maximumOffset, date.DayNumber); offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Not finished at this instant; its departure must be on/before the requested civil day.
            var candidates = templates.Where(trip => trip.DepartureDayOffset <= offset
                && (trip.ArrivalDayOffset > offset || trip.ArrivalDayOffset == offset && trip.ArrivalTime > time)).ToArray();
            if (offset > 0 && candidates.Length == 0) continue;
            var serviceDate = date.AddDays(-offset);
            var day = offset == 0 ? currentDay : await holidays.GetDayAsync(serviceDate, cancellationToken);
            foreach (var trip in candidates.Where(trip => trip.DayTypeCode == day.DayTypeCode))
            {
                var departure = At(serviceDate, trip.DepartureTime, trip.DepartureDayOffset);
                var arrival = At(serviceDate, trip.ArrivalTime, trip.ArrivalDayOffset);
                if (departure > at || arrival <= at || arrival < departure) continue;
                var stops = trip.Stops.Select(stop => new TimedStop(stop.Sequence, stop.Station,
                    At(serviceDate, stop.ArrivalTime, stop.ArrivalDayOffset),
                    stop.DepartureTime is { } departureTime && stop.DepartureDayOffset is { } departureOffset
                        ? At(serviceDate, departureTime, departureOffset) : (DateTimeOffset?)null)).ToArray();
                var position = Position(at, stops);
                if (position is null) continue;
                trips.Add((departure, serviceDate, new TimeTableCacheTrip(trip.Id,
                    trip.RouteId, trip.LineId, trip.DirectionStationId, position)));
            }
        }

        return trips.OrderBy(trip => trip.DepartureAt).ThenBy(trip => trip.Trip.Id)
            .ThenBy(trip => trip.ServiceDate).Select(trip => trip.Trip).ToArray();
    }

    private static DateTimeOffset At(DateOnly date, TimeOnly time, int offset) =>
        TehranTime.Local(date.AddDays(offset).ToDateTime(time));

    private static TimedStop[] TimedStops(DateOnly date, StopTemplate[] stops) =>
        stops.Select(stop => TimeStop(date, stop)).ToArray();

    private static TimedStop TimeStop(DateOnly date, StopTemplate stop) => new(
        stop.Sequence, stop.Station, At(date, stop.ArrivalTime, stop.ArrivalDayOffset),
        stop.DepartureTime is { } time && stop.DepartureDayOffset is { } offset ? At(date, time, offset) : null);

    private static TimeTablePosition? Position(DateTimeOffset at, TimedStop[] stops)
    {
        if (!ValidStops(stops)) return null;

        for (var index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            if (at == stop.ArrivalAt || stop.ArrivalAt <= at && at < stop.DepartureAt)
                return new(stop.Station, null, null);
            if (index + 1 < stops.Length && stop.DepartureAt is { } leave
                && leave <= at && at < stops[index + 1].ArrivalAt)
                return new(null, stop.Station, stops[index + 1].Station);
        }
        return null;
    }

    private static bool ValidStops(TimedStop[] stops) => stops.Length > 0
        && !stops.Any(stop => stop.DepartureAt < stop.ArrivalAt)
        && !stops.Zip(stops.Skip(1)).Any(pair => pair.Second.ArrivalAt < (pair.First.DepartureAt ?? pair.First.ArrivalAt));

    private sealed record TripTemplate(long Id, string RouteId, byte LineId, string DayTypeCode,
        string DirectionStationId,
        TimeOnly DepartureTime, byte DepartureDayOffset, TimeOnly ArrivalTime, byte ArrivalDayOffset, StopTemplate[] Stops);
    private sealed record StopTemplate(short Sequence, string Station, TimeOnly ArrivalTime,
        short ArrivalDayOffset, TimeOnly? DepartureTime, byte? DepartureDayOffset);
    private sealed record TimedStop(short Sequence, string Station, DateTimeOffset ArrivalAt, DateTimeOffset? DepartureAt);
}

public sealed record TimeTableCacheTrip(long Id, string RouteId, byte LineId, string DirectionStationId,
    TimeTablePosition Position);
public sealed record TimeTablePosition(string? Station, string? FromStation, string? ToStation);
public sealed record StationTrainBoard(string StationId, byte LineId, DateTimeOffset RequestedAt,
    DateTimeOffset Until, StationNextArrival[] NextArrivals, StationBoardTrip[] Trips);
public sealed record StationNextArrival(string RouteId, string DirectionStationId, long TripId,
    DateOnly ServiceDate, DateTimeOffset ArrivalAt, DateTimeOffset? DepartureAt);
public sealed record StationBoardTrip(long Id, DateOnly ServiceDate, string RouteId, byte LineId,
    string DirectionStationId, TimeTablePosition? Position, StationBoardStop[] Stops);
public sealed record StationBoardStop(short Sequence, string StationId, DateTimeOffset ArrivalAt, DateTimeOffset? DepartureAt);
