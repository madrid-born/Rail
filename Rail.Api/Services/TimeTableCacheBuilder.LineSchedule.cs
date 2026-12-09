using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Rail.Api.Services;

public sealed partial class TimeTableCacheBuilder
{
    private static readonly ConcurrentDictionary<byte, SemaphoreSlim> LineRefreshLocks = new();

    private async Task<LineSchedule> LoadLineSchedule(byte lineId, CancellationToken cancellationToken)
    {
        var key = (typeof(LineSchedule), lineId);
        if (cache.TryGetValue<LineSchedule>(key, out var schedule) && schedule is not null) return schedule;

        var refresh = LineRefreshLocks.GetOrAdd(lineId, _ => new SemaphoreSlim(1));
        await refresh.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue<LineSchedule>(key, out schedule) && schedule is not null) return schedule;

            schedule = db.Database.IsSqlServer()
                ? await db.Database.CreateExecutionStrategy().ExecuteAsync(
                    ct => ReadLineScheduleSql(lineId, ct), cancellationToken)
                : await ReadLineScheduleWithEf(lineId, cancellationToken);
            return cache.Set(key, schedule, TimeSpan.FromMinutes(1));
        }
        finally
        {
            refresh.Release();
        }
    }

    private async Task<LineSchedule> ReadLineScheduleSql(byte lineId, CancellationToken cancellationToken)
    {
        // Read the derived stop times once. The last stop also supplies the trip's arrival.
        const string sql = """
            SELECT rs.StationId, rs.RouteId, CONVERT(bit, MAX(CASE WHEN rs.IsOperational = 1
                AND sl.IsOperational = 1 THEN 1 ELSE 0 END)) AS CanBoard, MIN(rs.Sequence) AS Sequence
            FROM Metro.RouteStops rs
            JOIN Metro.Routes r ON r.Id = rs.RouteId
            LEFT JOIN Metro.StationLines sl ON sl.StationId = rs.StationId AND sl.LineId = r.LineId
            WHERE r.LineId = @lineId
            GROUP BY rs.StationId, rs.RouteId;

            SELECT t.Id, g.RouteId, dt.Code, g.DirectionStationId, t.DepartureTime, t.DepartureDayOffset,
                s.Sequence, s.StationId, s.ArrivalTime, s.ArrivalDayOffset, s.DepartureTime, s.DepartureDayOffset
            FROM Metro.Trips t
            JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
            JOIN Metro.Routes r ON r.Id = g.RouteId
            JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId
            JOIN [Metro].[TimetableStops] s ON s.TripId = t.Id
            WHERE r.LineId = @lineId
            ORDER BY t.Id, s.Sequence
            OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
            """;

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            if (db.Database.GetCommandTimeout() is { } timeout) command.CommandTimeout = timeout;
            var line = command.CreateParameter();
            line.ParameterName = "@lineId";
            line.DbType = DbType.Byte;
            line.Value = lineId;
            command.Parameters.Add(line);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var routes = new List<StationRoute>();
            while (await reader.ReadAsync(cancellationToken))
                routes.Add(new StationRoute(FormatId(reader.GetInt32(0)), FormatId(reader.GetInt32(1)), reader.GetBoolean(2), reader.GetInt16(3)));

            await reader.NextResultAsync(cancellationToken);
            var trips = new List<TripTemplate>();
            var stops = new List<StopTemplate>();
            var hasRow = await reader.ReadAsync(cancellationToken);
            while (hasRow)
            {
                var id = reader.GetInt64(0);
                var routeId = FormatId(reader.GetInt32(1));
                var dayType = reader.GetString(2);
                var direction = FormatId(reader.GetInt32(3));
                var departure = TimeOnly.FromTimeSpan(reader.GetFieldValue<TimeSpan>(4));
                var departureOffset = reader.GetByte(5);
                do
                {
                    stops.Add(new StopTemplate(reader.GetInt16(6), reader.GetString(7),
                        TimeOnly.FromTimeSpan(reader.GetFieldValue<TimeSpan>(8)), reader.GetInt16(9),
                        reader.IsDBNull(10) ? null : TimeOnly.FromTimeSpan(reader.GetFieldValue<TimeSpan>(10)),
                        reader.IsDBNull(11) ? null : reader.GetByte(11)));
                    hasRow = await reader.ReadAsync(cancellationToken);
                } while (hasRow && reader.GetInt64(0) == id);

                var terminal = stops[^1];
                trips.Add(new TripTemplate(id, routeId, lineId, dayType, direction, departure, departureOffset,
                    terminal.ArrivalTime, checked((byte)Math.Max(0, (int)terminal.ArrivalDayOffset)), stops.ToArray()));
                stops.Clear();
            }

            return CreateLineSchedule(routes, trips);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<LineSchedule> ReadLineScheduleWithEf(byte lineId, CancellationToken cancellationToken)
    {
        var routeStops = await db.RouteStops.AsNoTracking().Where(stop => stop.Route.LineId == lineId)
            .Select(stop => new StationRoute(stop.StationId, stop.RouteId, stop.IsOperational
                && stop.Station.IsOperational && stop.Station.Lines.Any(line => line.LineId == lineId && line.IsOperational), stop.Sequence))
            .ToArrayAsync(cancellationToken);
        var routes = routeStops.GroupBy(route => (route.StationId, route.RouteId))
            .Select(group => new StationRoute(group.Key.StationId, group.Key.RouteId, group.Any(route => route.CanBoard), group.Min(route => route.Sequence)));
        var trips = await db.ScheduledTrips.AsNoTracking().Where(trip => trip.ScheduleGroup.Route.LineId == lineId)
            .Select(trip => new TripTemplate(trip.Id, trip.ScheduleGroup.RouteId, lineId, trip.DayTypeCode,
                trip.DirectionStationId, trip.DepartureTime, trip.DepartureDayOffset, trip.ArrivalTime, trip.ArrivalDayOffset,
                trip.StopTimes.OrderBy(stop => stop.Sequence).Select(stop => new StopTemplate(stop.Sequence,
                    stop.StationId, stop.ArrivalTime, stop.ArrivalDayOffset, stop.DepartureTime, stop.DepartureDayOffset)).ToArray()))
            .ToArrayAsync(cancellationToken);
        return CreateLineSchedule(routes, trips);
    }

    private static string FormatId(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static LineSchedule CreateLineSchedule(IEnumerable<StationRoute> routes, IReadOnlyCollection<TripTemplate> trips)
    {
        var routeStops = routes.ToArray();
        var indices = routeStops.GroupBy(stop => stop.RouteId).ToDictionary(group => group.Key, group =>
            group.OrderBy(stop => stop.Sequence).Select((stop, index) => (stop.StationId, Index: index))
                .ToDictionary(stop => stop.StationId, stop => stop.Index));
        return new(routeStops.ToLookup(route => route.StationId), trips.ToLookup(trip => trip.RouteId),
            trips.ToDictionary(trip => trip.Id), indices);
    }

    private sealed record StationRoute(string StationId, string RouteId, bool CanBoard, short Sequence);
    private sealed record LineSchedule(ILookup<string, StationRoute> RoutesByStation,
        ILookup<string, TripTemplate> TripsByRoute, Dictionary<long, TripTemplate> TripsById,
        Dictionary<string, Dictionary<string, int>> RouteIndices);
}
