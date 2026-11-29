-- Compute offsets once per pattern and service day, then reuse them for the
-- departures in that pattern. Only service families with an exception need
-- to look at the following train.
ALTER VIEW Metro.TimetableSeconds AS
WITH GroupDays AS (
    SELECT DISTINCT ScheduleGroupId, DayTypeCode FROM Metro.Trips
), PatternStops AS (
    SELECT gd.ScheduleGroupId, gd.DayTypeCode, s.Sequence, s.StationId,
        ROW_NUMBER() OVER (
            PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode ORDER BY s.Sequence) AS StopNumber,
        COUNT(*) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode) AS StopCount,
        COUNT(d.TravelSeconds) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode) AS LegCount,
        SUM(CONVERT(bigint, d.TravelSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousTravel,
        SUM(CONVERT(bigint, ruleAfterLocal.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterLocal,
        SUM(CONVERT(bigint, ruleAfterExpress.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeCode
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterExpress
    FROM GroupDays gd
    JOIN Metro.ScheduleGroupStops s ON s.ScheduleGroupId = gd.ScheduleGroupId
    LEFT JOIN Metro.TimeDistance d ON d.ScheduleGroupId = gd.ScheduleGroupId AND d.DayTypeCode = gd.DayTypeCode
        AND d.FromStopSequence = s.Sequence
    LEFT JOIN Metro.TravelTimeRules ruleAfterLocal ON ruleAfterLocal.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterLocal.DayTypeCode = d.DayTypeCode AND ruleAfterLocal.FromStopSequence = d.FromStopSequence
        AND ruleAfterLocal.NextTripIsExpress = 0
    LEFT JOIN Metro.TravelTimeRules ruleAfterExpress ON ruleAfterExpress.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterExpress.DayTypeCode = d.DayTypeCode AND ruleAfterExpress.FromStopSequence = d.FromStopSequence
        AND ruleAfterExpress.NextTripIsExpress = 1
), AffectedServices AS (
    SELECT DISTINCT g.RouteId, g.FromTerminalId, g.ToTerminalId, g.DirectionStationId, r.DayTypeCode
    FROM Metro.TravelTimeRules r JOIN Metro.ScheduleGroups g ON g.Id = r.ScheduleGroupId
), FollowingTrains AS (
    SELECT t.Id, LEAD(g.IsExpress) OVER (
        PARTITION BY g.RouteId, t.DayTypeCode, g.FromTerminalId, g.ToTerminalId, g.DirectionStationId
        ORDER BY t.DepartureDayOffset, t.DepartureTime, t.Id) AS NextTripIsExpress
    FROM Metro.Trips t JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
    JOIN AffectedServices a ON a.RouteId = g.RouteId AND a.DayTypeCode = t.DayTypeCode
        AND a.FromTerminalId = g.FromTerminalId AND a.ToTerminalId = g.ToTerminalId
        AND a.DirectionStationId = g.DirectionStationId
), StopOffsets AS (
    SELECT t.Id AS TripId, p.Sequence, p.StationId, p.StopNumber, p.StopCount,
        DATEDIFF_BIG(second, CONVERT(time, '00:00'), t.DepartureTime) + 86400 * t.DepartureDayOffset AS OriginDeparture,
        p.PreviousTravel + COALESCE(CASE f.NextTripIsExpress
            WHEN 1 THEN p.PreviousExtraAfterExpress WHEN 0 THEN p.PreviousExtraAfterLocal END, 0) AS Travel
    FROM Metro.Trips t
    JOIN Metro.ServiceDayTypes dt ON dt.Code = t.DayTypeCode AND dt.IsOperational = 1
    JOIN PatternStops p ON p.ScheduleGroupId = t.ScheduleGroupId AND p.DayTypeCode = t.DayTypeCode
        AND p.LegCount = p.StopCount - 1
    LEFT JOIN FollowingTrains f ON f.Id = t.Id
)
SELECT TripId, Sequence, StationId, StopNumber, StopCount,
    CASE WHEN StopNumber = 1 THEN OriginDeparture - 30
        ELSE OriginDeparture + Travel + (StopNumber - 2) * 30 END AS ArrivalSecond,
    CASE WHEN StopNumber = StopCount THEN NULL WHEN StopNumber = 1 THEN OriginDeparture
        ELSE OriginDeparture + Travel + (StopNumber - 1) * 30 END AS DepartureSecond
FROM StopOffsets;
