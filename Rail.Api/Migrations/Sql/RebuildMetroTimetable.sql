SET NOCOUNT ON;

-- Use the original rows only as conversion input. The application reads the
-- normalized schedule through the views created below.
EXEC sp_rename N'Metro.StopTimes', N'LegacyStopTimes';
EXEC sp_rename N'Metro.Trips', N'LegacyTrips';
EXEC sp_rename N'Metro.ScheduleGroups', N'LegacyScheduleGroups';
GO

ALTER TABLE Metro.ServiceDayTypes ADD IsOperational bit NOT NULL
    CONSTRAINT DF_ServiceDayTypes_IsOperational DEFAULT (1);

CREATE TABLE Metro.ScheduleGroups (
    Id smallint IDENTITY NOT NULL CONSTRAINT PK_ServicePatterns PRIMARY KEY,
    RouteId varchar(100) NOT NULL REFERENCES Metro.Routes(Id),
    ScheduleKey varchar(10) NOT NULL,
    IsBranchService bit NOT NULL,
    FromTerminalId varchar(100) NOT NULL REFERENCES Metro.Stations(Id),
    ToTerminalId varchar(100) NOT NULL REFERENCES Metro.Stations(Id),
    DirectionStationId varchar(100) NOT NULL REFERENCES Metro.Stations(Id),
    IsExpress bit NOT NULL
);

CREATE TABLE Metro.ScheduleGroupStops (
    ScheduleGroupId smallint NOT NULL REFERENCES Metro.ScheduleGroups(Id),
    Sequence smallint NOT NULL CHECK (Sequence > 0),
    StationId varchar(100) NOT NULL REFERENCES Metro.Stations(Id),
    CONSTRAINT PK_ScheduleGroupStops PRIMARY KEY (ScheduleGroupId, Sequence)
);

CREATE TABLE Metro.Trips (
    Id bigint NOT NULL CONSTRAINT PK_TimetableTrips PRIMARY KEY,
    ScheduleGroupId smallint NOT NULL REFERENCES Metro.ScheduleGroups(Id),
    DayTypeCode varchar(30) NOT NULL REFERENCES Metro.ServiceDayTypes(Code),
    DepartureTime time(7) NOT NULL,
    DepartureDayOffset tinyint NOT NULL
);
CREATE INDEX IX_TimetableTrips_GroupDayDeparture
    ON Metro.Trips(ScheduleGroupId, DayTypeCode, DepartureDayOffset, DepartureTime, Id);

CREATE TABLE Metro.TimeDistance (
    ScheduleGroupId smallint NOT NULL,
    DayTypeCode varchar(30) NOT NULL REFERENCES Metro.ServiceDayTypes(Code),
    FromStopSequence smallint NOT NULL,
    TravelSeconds int NOT NULL CHECK (TravelSeconds >= 0),
    CONSTRAINT PK_TimeDistance PRIMARY KEY (ScheduleGroupId, DayTypeCode, FromStopSequence),
    CONSTRAINT FK_TimeDistance_SourceStop FOREIGN KEY (ScheduleGroupId, FromStopSequence)
        REFERENCES Metro.ScheduleGroupStops(ScheduleGroupId, Sequence)
);

CREATE TABLE Metro.TravelTimeRules (
    ScheduleGroupId smallint NOT NULL,
    DayTypeCode varchar(30) NOT NULL,
    FromStopSequence smallint NOT NULL,
    NextTripIsExpress bit NOT NULL,
    ExtraSeconds int NOT NULL CHECK (ExtraSeconds > 0),
    CONSTRAINT PK_TravelTimeRules PRIMARY KEY (ScheduleGroupId, DayTypeCode, FromStopSequence, NextTripIsExpress),
    CONSTRAINT FK_TravelTimeRules_TimeDistance FOREIGN KEY (ScheduleGroupId, DayTypeCode, FromStopSequence)
        REFERENCES Metro.TimeDistance(ScheduleGroupId, DayTypeCode, FromStopSequence)
);
GO

IF EXISTS (SELECT 1 FROM Metro.Routes WHERE Id = 'line-5-main')
    AND (SELECT COUNT(*) FROM Metro.RouteStops WHERE RouteId = 'line-5-main'
        AND StationId IN ('golshahr', 'shahid-fakhrizadeh', 'shahid-sepahbod-qasem-soleimani')) = 3
BEGIN
    INSERT Metro.Routes (Id, LineId, BranchCode) VALUES ('line-5-golshahr-soleimani', 5, 'golshahr-soleimani');
    INSERT Metro.RouteStops (RouteId, Sequence, StationId, Status)
    SELECT 'line-5-golshahr-soleimani', ROW_NUMBER() OVER (ORDER BY Sequence), StationId, Status
    FROM Metro.RouteStops
    WHERE RouteId = 'line-5-main' AND StationId IN ('golshahr', 'shahid-fakhrizadeh', 'shahid-sepahbod-qasem-soleimani');
    DELETE FROM Metro.RouteStops WHERE RouteId = 'line-5-main'
        AND StationId IN ('shahid-fakhrizadeh', 'shahid-sepahbod-qasem-soleimani');
    UPDATE Metro.TrackSegments SET RouteId = 'line-5-golshahr-soleimani'
    WHERE RouteId = 'line-5-main'
        AND FromStationId IN ('golshahr', 'shahid-fakhrizadeh', 'shahid-sepahbod-qasem-soleimani')
        AND ToStationId IN ('golshahr', 'shahid-fakhrizadeh', 'shahid-sepahbod-qasem-soleimani');
END;

SELECT TripId, CONVERT(binary(32), HASHBYTES('SHA2_256',
    STRING_AGG(CONVERT(varchar(max), CONCAT(Sequence, ':', StationId)), '|')
        WITHIN GROUP (ORDER BY Sequence))) AS StopPattern
INTO #Patterns
FROM Metro.LegacyStopTimes
GROUP BY TripId OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
CREATE UNIQUE CLUSTERED INDEX IX_Patterns_TripId ON #Patterns(TripId);

SELECT t.Id AS TripId, CASE WHEN g.RouteId = 'line-5-main'
    AND ((t.OriginStationId = 'golshahr' AND t.DestinationStationId = 'shahid-sepahbod-qasem-soleimani')
      OR (t.OriginStationId = 'shahid-sepahbod-qasem-soleimani' AND t.DestinationStationId = 'golshahr'))
    THEN COALESCE(branch.Id, g.RouteId) ELSE g.RouteId END AS RouteId,
    CONVERT(varchar(10), CASE
        WHEN g.RouteId = 'line-5-main' AND t.OriginStationId = 'golshahr'
            AND t.DestinationStationId = 'shahid-sepahbod-qasem-soleimani' THEN '5w'
        ELSE g.ScheduleKey END) AS ScheduleKey,
    CONVERT(bit, CASE
        WHEN g.RouteId = 'line-5-main' AND t.OriginStationId = 'golshahr'
            AND t.DestinationStationId = 'shahid-sepahbod-qasem-soleimani' THEN 1
        ELSE g.IsBranchService END) AS IsBranchService,
    t.OriginStationId, t.DestinationStationId, t.DirectionStationId, t.IsExpress, p.StopPattern
INTO #TripPatterns
FROM Metro.LegacyTrips t
JOIN Metro.LegacyScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN #Patterns p ON p.TripId = t.Id
LEFT JOIN Metro.Routes branch ON branch.Id = 'line-5-golshahr-soleimani'
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

SELECT TripId, CONVERT(smallint, DENSE_RANK() OVER (ORDER BY RouteId, ScheduleKey,
    IsBranchService, OriginStationId, DestinationStationId, DirectionStationId,
    IsExpress, StopPattern)) AS GroupId
INTO #TripGroups
FROM #TripPatterns OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
CREATE UNIQUE CLUSTERED INDEX IX_TripGroups_TripId ON #TripGroups(TripId);

SET IDENTITY_INSERT Metro.ScheduleGroups ON;
INSERT Metro.ScheduleGroups (Id, RouteId, ScheduleKey, IsBranchService, FromTerminalId, ToTerminalId, DirectionStationId, IsExpress)
SELECT DISTINCT m.GroupId, p.RouteId, p.ScheduleKey, p.IsBranchService, p.OriginStationId,
    p.DestinationStationId, p.DirectionStationId, p.IsExpress
FROM #TripGroups m JOIN #TripPatterns p ON p.TripId = m.TripId
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
SET IDENTITY_INSERT Metro.ScheduleGroups OFF;

INSERT Metro.ScheduleGroupStops (ScheduleGroupId, Sequence, StationId)
SELECT m.GroupId, s.Sequence, s.StationId
FROM (SELECT GroupId, MIN(TripId) AS TripId FROM #TripGroups GROUP BY GroupId) m
JOIN Metro.LegacyStopTimes s ON s.TripId = m.TripId
OPTION (LOOP JOIN, MAX_GRANT_PERCENT = 5, MAXDOP 1);

INSERT Metro.Trips (Id, ScheduleGroupId, DayTypeCode, DepartureTime, DepartureDayOffset)
SELECT t.Id, m.GroupId, t.DayTypeCode, t.DepartureTime, t.DepartureDayOffset
FROM Metro.LegacyTrips t JOIN #TripGroups m ON m.TripId = t.Id
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

WITH Calls AS (
    SELECT s.TripId, s.Sequence, s.StationId,
        FIRST_VALUE(s.Sequence) OVER (PARTITION BY s.TripId ORDER BY s.Sequence) AS FirstSequence,
        LEAD(s.StationId) OVER (PARTITION BY s.TripId ORDER BY s.Sequence) AS NextStation,
        DATEDIFF_BIG(second, CONVERT(time, '00:00'), s.ArrivalTime) + 86400 * s.ArrivalDayOffset AS ArrivalSecond,
        LEAD(DATEDIFF_BIG(second, CONVERT(time, '00:00'), s.ArrivalTime) + 86400 * s.ArrivalDayOffset)
            OVER (PARTITION BY s.TripId ORDER BY s.Sequence) AS NextArrivalSecond
    FROM Metro.LegacyStopTimes s
)
SELECT t.ScheduleGroupId, t.DayTypeCode, c.Sequence, c.StationId, c.NextStation,
    CONVERT(int, c.NextArrivalSecond - CASE WHEN c.Sequence = c.FirstSequence
        THEN DATEDIFF_BIG(second, CONVERT(time, '00:00'), t.DepartureTime) + 86400 * t.DepartureDayOffset
        ELSE c.ArrivalSecond + 30 END) AS TravelSeconds
INTO #LegTimes
FROM Calls c JOIN Metro.Trips t ON t.Id = c.TripId
WHERE c.NextStation IS NOT NULL
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

INSERT Metro.TimeDistance (ScheduleGroupId, DayTypeCode, FromStopSequence, TravelSeconds)
SELECT ScheduleGroupId, DayTypeCode, Sequence, MIN(TravelSeconds)
FROM #LegTimes GROUP BY ScheduleGroupId, DayTypeCode, Sequence
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

INSERT Metro.TravelTimeRules (ScheduleGroupId, DayTypeCode, FromStopSequence, NextTripIsExpress, ExtraSeconds)
SELECT d.ScheduleGroupId, d.DayTypeCode, d.FromStopSequence, 1,
    CASE WHEN l.StationId = 'garmdareh' THEN 240 ELSE 360 END
FROM (SELECT DISTINCT ScheduleGroupId, DayTypeCode, Sequence, StationId, NextStation FROM #LegTimes) l
JOIN Metro.TimeDistance d ON d.ScheduleGroupId = l.ScheduleGroupId AND d.DayTypeCode = l.DayTypeCode
    AND d.FromStopSequence = l.Sequence
JOIN Metro.ScheduleGroups g ON g.Id = d.ScheduleGroupId
WHERE g.RouteId = 'line-5-main' AND g.IsExpress = 0 AND d.DayTypeCode = 'saturday_wednesday'
    AND ((g.FromTerminalId = 'golshahr' AND g.ToTerminalId = 'tehran-sadeghiyeh'
        AND l.StationId = 'garmdareh' AND l.NextStation = 'vardavard')
      OR (g.FromTerminalId = 'tehran-sadeghiyeh' AND g.ToTerminalId = 'golshahr'
        AND l.StationId = 'chitgar' AND l.NextStation = 'iran-khodro'))
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
GO

CREATE VIEW Metro.TimetableSeconds AS
WITH Departures AS (
    SELECT t.Id, t.ScheduleGroupId, t.DayTypeCode,
        DATEDIFF_BIG(second, CONVERT(time, '00:00'), t.DepartureTime) + 86400 * t.DepartureDayOffset AS OriginDeparture,
        LEAD(g.IsExpress) OVER (PARTITION BY g.RouteId, t.DayTypeCode, g.FromTerminalId, g.ToTerminalId,
            g.DirectionStationId ORDER BY t.DepartureDayOffset, t.DepartureTime, t.Id) AS NextTripIsExpress
    FROM Metro.Trips t
    JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
    JOIN Metro.ServiceDayTypes dayType ON dayType.Code = t.DayTypeCode AND dayType.IsOperational = 1
), StopOffsets AS (
    SELECT t.Id AS TripId, t.OriginDeparture, s.Sequence, s.StationId,
        ROW_NUMBER() OVER (PARTITION BY t.Id ORDER BY s.Sequence) AS StopNumber,
        COUNT(*) OVER (PARTITION BY t.Id) AS StopCount,
        SUM(COALESCE(d.TravelSeconds, 0) + COALESCE(r.ExtraSeconds, 0)) OVER
            (PARTITION BY t.Id ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousTravel
    FROM Departures t
    JOIN Metro.ScheduleGroupStops s ON s.ScheduleGroupId = t.ScheduleGroupId
    LEFT JOIN Metro.TimeDistance d ON d.ScheduleGroupId = t.ScheduleGroupId AND d.DayTypeCode = t.DayTypeCode
        AND d.FromStopSequence = s.Sequence
    LEFT JOIN Metro.TravelTimeRules r ON r.ScheduleGroupId = d.ScheduleGroupId AND r.DayTypeCode = d.DayTypeCode
        AND r.FromStopSequence = d.FromStopSequence AND r.NextTripIsExpress = t.NextTripIsExpress
)
SELECT TripId, Sequence, StationId, StopNumber, StopCount,
    CASE WHEN StopNumber = 1 THEN OriginDeparture - 30
        ELSE OriginDeparture + PreviousTravel + (StopNumber - 2) * 30 END AS ArrivalSecond,
    CASE WHEN StopNumber = StopCount THEN NULL WHEN StopNumber = 1 THEN OriginDeparture
        ELSE OriginDeparture + PreviousTravel + (StopNumber - 1) * 30 END AS DepartureSecond
FROM StopOffsets;
GO

CREATE VIEW Metro.TimetableStops AS
SELECT TripId, Sequence, StationId,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (ArrivalSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(smallint, (ArrivalSecond - (ArrivalSecond % 86400 + 86400) % 86400) / 86400) AS ArrivalDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (DepartureSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS DepartureTime,
    CONVERT(tinyint, DepartureSecond / 86400) AS DepartureDayOffset
FROM Metro.TimetableSeconds;
GO

CREATE VIEW Metro.TimetableTrips AS
SELECT t.Id, t.ScheduleGroupId, t.DayTypeCode, g.DirectionStationId,
    g.FromTerminalId AS OriginStationId, g.ToTerminalId AS DestinationStationId, g.IsExpress,
    t.DepartureTime, t.DepartureDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, s.ArrivalSecond % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(tinyint, s.ArrivalSecond / 86400) AS ArrivalDayOffset
FROM Metro.Trips t
JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;
GO

CREATE TABLE #Reconstructed (TripId bigint NOT NULL, Sequence smallint NOT NULL,
    StationId varchar(100) COLLATE DATABASE_DEFAULT NOT NULL, StopNumber bigint NOT NULL,
    StopCount int NOT NULL, ArrivalSecond bigint NOT NULL, DepartureSecond bigint NULL,
    PRIMARY KEY (TripId, Sequence));
INSERT #Reconstructed
SELECT TripId, Sequence, StationId, StopNumber, StopCount, ArrivalSecond, DepartureSecond
FROM Metro.TimetableSeconds OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

IF (SELECT COUNT_BIG(*) FROM #Reconstructed WHERE StopNumber = StopCount) <> (SELECT COUNT_BIG(*) FROM Metro.LegacyTrips)
    THROW 51001, 'Timetable conversion did not preserve the trip count.', 1;

CREATE TABLE #Expected (TripId bigint NOT NULL, Sequence smallint NOT NULL,
    StationId varchar(100) COLLATE DATABASE_DEFAULT NOT NULL, ArrivalSecond bigint NOT NULL,
    DepartureSecond bigint NULL, PRIMARY KEY (TripId, Sequence));
INSERT #Expected
SELECT st.TripId, st.Sequence, st.StationId,
    DATEDIFF_BIG(second, CONVERT(time, '00:00'), st.ArrivalTime) + 86400 * st.ArrivalDayOffset
        - CASE WHEN st.Sequence = numbered.FirstSequence THEN 30 ELSE 0 END AS ArrivalSecond,
    DATEDIFF_BIG(second, CONVERT(time, '00:00'), st.DepartureTime) + 86400 * st.DepartureDayOffset
        + CASE WHEN st.Sequence = numbered.FirstSequence THEN 0 ELSE 30 END AS DepartureSecond
FROM Metro.LegacyStopTimes st
JOIN (SELECT TripId, MIN(Sequence) AS FirstSequence FROM Metro.LegacyStopTimes GROUP BY TripId) numbered
    ON numbered.TripId = st.TripId
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

IF (SELECT COUNT_BIG(*) FROM #Reconstructed) <> (SELECT COUNT_BIG(*) FROM #Expected)
    THROW 51002, 'Timetable conversion did not preserve the stop count.', 1;

DECLARE @Mismatches bigint;
SELECT @Mismatches = COUNT_BIG(*)
FROM #Expected e LEFT JOIN #Reconstructed r ON r.TripId = e.TripId AND r.Sequence = e.Sequence
WHERE r.TripId IS NULL OR r.StationId <> e.StationId OR r.ArrivalSecond <> e.ArrivalSecond
    OR ISNULL(r.DepartureSecond, -1) <> ISNULL(e.DepartureSecond, -1)
OPTION (MERGE JOIN, MAX_GRANT_PERCENT = 5, MAXDOP 1);
IF @Mismatches <> 0
    THROW 51003, 'Timetable conversion changed a stop or an arrival/departure beyond the agreed dwell rule.', 1;

DROP TABLE Metro.LegacyStopTimes, Metro.LegacyTrips, Metro.LegacyScheduleGroups;
DROP TABLE #Expected, #Reconstructed, #LegTimes, #TripGroups, #TripPatterns, #Patterns;
