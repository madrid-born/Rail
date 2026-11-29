CREATE VIEW Metro.ScheduleGroupOrigins AS
SELECT stops.ScheduleGroupId, stops.StationId
FROM Metro.ScheduleGroupStops stops
JOIN (SELECT ScheduleGroupId, MIN(Sequence) AS Sequence
    FROM Metro.ScheduleGroupStops GROUP BY ScheduleGroupId) firstSequence
    ON firstSequence.ScheduleGroupId = stops.ScheduleGroupId AND firstSequence.Sequence = stops.Sequence;
GO

ALTER VIEW Metro.TimetableSeconds AS
WITH GroupDays AS (
    SELECT DISTINCT ScheduleGroupId, DayTypeId FROM Metro.Trips
), PatternStops AS (
    SELECT gd.ScheduleGroupId, gd.DayTypeId, s.Sequence, s.StationId,
        ROW_NUMBER() OVER (
            PARTITION BY gd.ScheduleGroupId, gd.DayTypeId ORDER BY s.Sequence) AS StopNumber,
        COUNT(*) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId) AS StopCount,
        COUNT(d.TravelSeconds) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId) AS LegCount,
        SUM(CONVERT(bigint, d.TravelSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousTravel,
        SUM(CONVERT(bigint, ruleAfterLocal.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterLocal,
        SUM(CONVERT(bigint, ruleAfterExpress.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterExpress
    FROM GroupDays gd
    JOIN Metro.ScheduleGroupStops s ON s.ScheduleGroupId = gd.ScheduleGroupId
    LEFT JOIN Metro.TimeDistance d ON d.ScheduleGroupId = gd.ScheduleGroupId AND d.DayTypeId = gd.DayTypeId
        AND d.FromStopSequence = s.Sequence
    LEFT JOIN Metro.TravelTimeRules ruleAfterLocal ON ruleAfterLocal.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterLocal.DayTypeId = d.DayTypeId AND ruleAfterLocal.FromStopSequence = d.FromStopSequence
        AND ruleAfterLocal.NextTripIsExpress = 0
    LEFT JOIN Metro.TravelTimeRules ruleAfterExpress ON ruleAfterExpress.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterExpress.DayTypeId = d.DayTypeId AND ruleAfterExpress.FromStopSequence = d.FromStopSequence
        AND ruleAfterExpress.NextTripIsExpress = 1
), ServicePatterns AS (
    SELECT g.Id, g.RouteId, g.ToTerminalId, g.DirectionStationId, g.IsExpress, firstStop.StationId AS OriginStationId
    FROM Metro.ScheduleGroups g
    JOIN Metro.ScheduleGroupOrigins firstStop ON firstStop.ScheduleGroupId = g.Id
), AffectedServices AS (
    SELECT DISTINCT g.RouteId, g.OriginStationId, g.ToTerminalId, g.DirectionStationId, r.DayTypeId
    FROM Metro.TravelTimeRules r JOIN ServicePatterns g ON g.Id = r.ScheduleGroupId
), FollowingTrains AS (
    SELECT t.Id, LEAD(g.IsExpress) OVER (
        PARTITION BY g.RouteId, t.DayTypeId, g.OriginStationId, g.ToTerminalId, g.DirectionStationId
        ORDER BY t.DepartureDayOffset, t.DepartureTime, t.Id) AS NextTripIsExpress
    FROM Metro.Trips t JOIN ServicePatterns g ON g.Id = t.ScheduleGroupId
    JOIN AffectedServices a ON a.RouteId = g.RouteId AND a.DayTypeId = t.DayTypeId
        AND a.OriginStationId = g.OriginStationId AND a.ToTerminalId = g.ToTerminalId
        AND a.DirectionStationId = g.DirectionStationId
), StopOffsets AS (
    SELECT t.Id AS TripId, p.Sequence, p.StationId, p.StopNumber, p.StopCount,
        DATEDIFF_BIG(second, CONVERT(time, '00:00'), t.DepartureTime) + 86400 * t.DepartureDayOffset AS OriginDeparture,
        p.PreviousTravel + COALESCE(CASE f.NextTripIsExpress
            WHEN 1 THEN p.PreviousExtraAfterExpress WHEN 0 THEN p.PreviousExtraAfterLocal END, 0) AS Travel
    FROM Metro.Trips t
    JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId AND dt.IsOperational = 1
    JOIN PatternStops p ON p.ScheduleGroupId = t.ScheduleGroupId AND p.DayTypeId = t.DayTypeId
        AND p.LegCount = p.StopCount - 1
    LEFT JOIN FollowingTrains f ON f.Id = t.Id
)
SELECT TripId, Sequence, StationId, StopNumber, StopCount,
    CASE WHEN StopNumber = 1 THEN OriginDeparture - 30
        ELSE OriginDeparture + Travel + (StopNumber - 2) * 30 END AS ArrivalSecond,
    CASE WHEN StopNumber = StopCount THEN NULL WHEN StopNumber = 1 THEN OriginDeparture
        ELSE OriginDeparture + Travel + (StopNumber - 1) * 30 END AS DepartureSecond
FROM StopOffsets;

GO

ALTER VIEW Metro.TimetableTrips AS
SELECT t.Id, t.ScheduleGroupId, dt.Code AS DayTypeCode, direction.Slug AS DirectionStationId,
    origin.Slug AS OriginStationId, destination.Slug AS DestinationStationId, g.IsExpress,
    t.DepartureTime, t.DepartureDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, s.ArrivalSecond % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(tinyint, s.ArrivalSecond / 86400) AS ArrivalDayOffset
FROM Metro.Trips t
JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN Metro.Stations direction ON direction.Id = g.DirectionStationId
JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId
JOIN Metro.ScheduleGroupOrigins firstStop ON firstStop.ScheduleGroupId = g.Id
JOIN Metro.Stations origin ON origin.Id = firstStop.StationId
JOIN Metro.Stations destination ON destination.Id = g.ToTerminalId
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;
