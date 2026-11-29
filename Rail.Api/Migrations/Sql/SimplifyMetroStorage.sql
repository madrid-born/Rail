SET NOCOUNT ON;

CREATE TABLE #PreviousCalls (TripId bigint NOT NULL, Sequence smallint NOT NULL,
    StationId int NOT NULL, ArrivalSecond bigint NOT NULL, DepartureSecond bigint NULL,
    PRIMARY KEY (TripId, Sequence));
INSERT #PreviousCalls
SELECT TripId, Sequence, StationId, ArrivalSecond, DepartureSecond FROM Metro.TimetableSeconds
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

IF EXISTS (SELECT 1 FROM Metro.RouteTrainConfigurations) OR EXISTS (SELECT 1 FROM Metro.BoardingPositions)
    THROW 51130, 'Existing train configurations need explicit directions before this migration.', 1;

DROP TABLE Metro.ServiceCalendarDates;
DROP TABLE Metro.BoardingPositionDestinations, Metro.BoardingPositions;
ALTER TABLE Metro.RouteTrainConfigurations DROP CONSTRAINT UQ_RouteTrainConfigurations_Route;

DECLARE @DropForeignKeys nvarchar(max);
SELECT @DropForeignKeys = STRING_AGG(CONVERT(nvarchar(max),
    'ALTER TABLE Metro.' + QUOTENAME(OBJECT_NAME(f.parent_object_id)) + ' DROP CONSTRAINT ' + QUOTENAME(f.name)), ';')
FROM sys.foreign_keys f
WHERE (f.referenced_object_id = OBJECT_ID('Metro.ServiceDayTypes'))
    OR EXISTS (SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c
       ON c.object_id = fc.parent_object_id AND c.column_id = fc.parent_column_id
       WHERE fc.constraint_object_id = f.object_id AND fc.parent_object_id = OBJECT_ID('Metro.ScheduleGroups')
         AND c.name = 'FromTerminalId');
EXEC sp_executesql @DropForeignKeys;

ALTER TABLE Metro.TravelTimeRules DROP CONSTRAINT FK_TravelTimeRules_TimeDistance, PK_TravelTimeRules;
ALTER TABLE Metro.TimeDistance DROP CONSTRAINT PK_TimeDistance;
ALTER TABLE Metro.ServiceDayTypes DROP CONSTRAINT PK_ServiceDayTypes;
DROP INDEX IX_TimetableTrips_GroupDayDeparture ON Metro.Trips;
DROP INDEX IX_TrackSegments_SourceId ON Metro.TrackSegments;
DROP INDEX IX_TrackSegments_FromStationId_IsOperational ON Metro.TrackSegments;
DROP INDEX IX_TrackSegments_ToStationId_IsOperational ON Metro.TrackSegments;
DECLARE @DropDefaults nvarchar(max);
SELECT @DropDefaults = STRING_AGG(CONVERT(nvarchar(max),
    'ALTER TABLE Metro.' + QUOTENAME(OBJECT_NAME(d.parent_object_id)) + ' DROP CONSTRAINT ' + QUOTENAME(d.name)), ';')
FROM sys.default_constraints d JOIN sys.columns c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
WHERE d.parent_object_id IN (OBJECT_ID('Metro.Stations'), OBJECT_ID('Metro.TrackSegments')) AND c.name = 'IsOperational';
IF @DropDefaults IS NOT NULL EXEC sp_executesql @DropDefaults;
ALTER TABLE Metro.Stations DROP COLUMN IsOperational;
ALTER TABLE Metro.TrackSegments DROP COLUMN SourceId, IsOperational;
ALTER TABLE Metro.ScheduleGroups DROP COLUMN ScheduleKey, FromTerminalId;

ALTER TABLE Metro.ServiceDayTypes ADD Id int NULL;
ALTER TABLE Metro.Trips ADD DayTypeId int NULL;
ALTER TABLE Metro.TimeDistance ADD DayTypeId int NULL;
ALTER TABLE Metro.TravelTimeRules ADD DayTypeId int NULL;
ALTER TABLE Metro.RouteTrainConfigurations ADD DirectionStationId int NOT NULL;
GO

WITH DayKeys AS (
    SELECT Code, CASE Code WHEN 'saturday_wednesday' THEN 1 WHEN 'thursday' THEN 2 WHEN 'friday' THEN 3
        ELSE 3 + ROW_NUMBER() OVER (ORDER BY Code) END AS Id FROM Metro.ServiceDayTypes
)
UPDATE dayType SET Id = CONVERT(int, mapping.Id)
FROM Metro.ServiceDayTypes dayType JOIN DayKeys mapping ON mapping.Code = dayType.Code;
UPDATE t SET DayTypeId = dayType.Id FROM Metro.Trips t JOIN Metro.ServiceDayTypes dayType ON dayType.Code = t.DayTypeCode;
UPDATE t SET DayTypeId = dayType.Id FROM Metro.TimeDistance t JOIN Metro.ServiceDayTypes dayType ON dayType.Code = t.DayTypeCode;
UPDATE r SET DayTypeId = dayType.Id FROM Metro.TravelTimeRules r JOIN Metro.ServiceDayTypes dayType ON dayType.Code = r.DayTypeCode;

ALTER TABLE Metro.ServiceDayTypes ALTER COLUMN Id int NOT NULL;
ALTER TABLE Metro.Trips ALTER COLUMN DayTypeId int NOT NULL;
ALTER TABLE Metro.TimeDistance ALTER COLUMN DayTypeId int NOT NULL;
ALTER TABLE Metro.TravelTimeRules ALTER COLUMN DayTypeId int NOT NULL;
ALTER TABLE Metro.Trips DROP COLUMN DayTypeCode;
ALTER TABLE Metro.TimeDistance DROP COLUMN DayTypeCode;
ALTER TABLE Metro.TravelTimeRules DROP COLUMN DayTypeCode;
GO

ALTER TABLE Metro.ServiceDayTypes ADD CONSTRAINT PK_ServiceDayTypes PRIMARY KEY (Id), CONSTRAINT AK_ServiceDayTypes_Code UNIQUE (Code);
ALTER TABLE Metro.Trips ADD CONSTRAINT FK_Trips_ServiceDayTypes_DayTypeId FOREIGN KEY (DayTypeId) REFERENCES Metro.ServiceDayTypes(Id);
CREATE INDEX IX_TimetableTrips_GroupDayDeparture ON Metro.Trips(ScheduleGroupId, DayTypeId, DepartureDayOffset, DepartureTime, Id);
ALTER TABLE Metro.TimeDistance ADD CONSTRAINT PK_TimeDistance PRIMARY KEY (ScheduleGroupId, DayTypeId, FromStopSequence),
    CONSTRAINT FK_TimeDistance_ServiceDayTypes_DayTypeId FOREIGN KEY (DayTypeId) REFERENCES Metro.ServiceDayTypes(Id);
ALTER TABLE Metro.TravelTimeRules ADD
    CONSTRAINT PK_TravelTimeRules PRIMARY KEY (ScheduleGroupId, DayTypeId, FromStopSequence, NextTripIsExpress),
    CONSTRAINT FK_TravelTimeRules_TimeDistance FOREIGN KEY (ScheduleGroupId, DayTypeId, FromStopSequence)
        REFERENCES Metro.TimeDistance(ScheduleGroupId, DayTypeId, FromStopSequence);
CREATE INDEX IX_TrackSegments_FromStationId ON Metro.TrackSegments(FromStationId);
CREATE INDEX IX_TrackSegments_ToStationId ON Metro.TrackSegments(ToStationId);

ALTER TABLE Metro.RouteTrainConfigurations ADD CONSTRAINT FK_RouteTrainConfigurations_DirectionStation
    FOREIGN KEY (DirectionStationId) REFERENCES Metro.Stations(Id);
CREATE INDEX IX_RouteTrainConfigurations_RouteDirection ON Metro.RouteTrainConfigurations(RouteId, DirectionStationId);

INSERT Metro.RouteTrainConfigurations (RouteId, DirectionStationId, CarriageCount, DoorsPerCarriage)
SELECT r.Id, endpoint.StationId, 9, 4
FROM Metro.Routes r
CROSS APPLY (SELECT TOP (1) StationId FROM Metro.RouteStops WHERE RouteId = r.Id ORDER BY Sequence) firstStop
CROSS APPLY (SELECT TOP (1) StationId FROM Metro.RouteStops WHERE RouteId = r.Id ORDER BY Sequence DESC) lastStop
CROSS APPLY (SELECT firstStop.StationId UNION SELECT lastStop.StationId) endpoint;

UPDATE Metro.Prices SET Amount = 0 WHERE Amount <> 0;
INSERT Metro.Prices (RouteId, Amount)
SELECT r.Id, 0 FROM Metro.Routes r WHERE NOT EXISTS (SELECT 1 FROM Metro.Prices p WHERE p.RouteId = r.Id);

CREATE TABLE Metro.BoardingPositions (
    Id int IDENTITY CONSTRAINT PK_BoardingPositions PRIMARY KEY,
    StationId int NOT NULL REFERENCES Metro.Stations(Id),
    TrainConfigurationId int NOT NULL REFERENCES Metro.RouteTrainConfigurations(Id),
    CarriageNumber int NOT NULL CHECK (CarriageNumber > 0),
    DoorNumber int NOT NULL CHECK (DoorNumber > 0),
    CONSTRAINT UQ_BoardingPositions_Location UNIQUE (StationId, TrainConfigurationId, CarriageNumber, DoorNumber)
);
CREATE TABLE Metro.BoardingPositionDestinations (
    Id int IDENTITY CONSTRAINT PK_BoardingPositionDestinations PRIMARY KEY,
    BoardingPositionId int NOT NULL REFERENCES Metro.BoardingPositions(Id) ON DELETE CASCADE,
    ToRouteTrainConfigurationId int NULL REFERENCES Metro.RouteTrainConfigurations(Id),
    EscalatorIn bit NULL,
    EscalatorOut bit NULL,
    CONSTRAINT UQ_BoardingPositionDestinations_Target UNIQUE (BoardingPositionId, ToRouteTrainConfigurationId)
);
GO

ALTER VIEW MetroRead.Stations AS
SELECT s.Slug AS Id, s.NameFa, s.NameEn, s.Latitude, s.Longitude,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.StationLines sl WHERE sl.StationId = s.Id AND sl.IsOperational = 1)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.Stations s;
GO

ALTER VIEW MetroRead.TrackSegments AS
SELECT seg.Id, r.Slug AS RouteId, a.Slug AS FromStationId, b.Slug AS ToStationId,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.TrackSegmentPoints p WHERE p.TrackSegmentId = seg.Id)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.TrackSegments seg JOIN Metro.Routes r ON r.Id = seg.RouteId
JOIN Metro.Stations a ON a.Id = seg.FromStationId JOIN Metro.Stations b ON b.Id = seg.ToStationId;
GO

ALTER VIEW MetroRead.ScheduleGroups AS
SELECT g.Id, r.Slug AS RouteId, g.IsBranchService, a.Slug AS FromTerminalId, b.Slug AS ToTerminalId
FROM Metro.ScheduleGroups g JOIN Metro.Routes r ON r.Id = g.RouteId
CROSS APPLY (SELECT TOP (1) StationId FROM Metro.ScheduleGroupStops WHERE ScheduleGroupId = g.Id ORDER BY Sequence) firstStop
JOIN Metro.Stations a ON a.Id = firstStop.StationId JOIN Metro.Stations b ON b.Id = g.ToTerminalId;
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
    CROSS APPLY (SELECT TOP (1) StationId FROM Metro.ScheduleGroupStops
        WHERE ScheduleGroupId = g.Id ORDER BY Sequence) firstStop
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
CROSS APPLY (SELECT TOP (1) StationId FROM Metro.ScheduleGroupStops WHERE ScheduleGroupId = g.Id ORDER BY Sequence) firstStop
JOIN Metro.Stations origin ON origin.Id = firstStop.StationId
JOIN Metro.Stations destination ON destination.Id = g.ToTerminalId
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;

GO

CREATE TABLE #CurrentCalls (TripId bigint NOT NULL, Sequence smallint NOT NULL,
    StationId int NOT NULL, ArrivalSecond bigint NOT NULL, DepartureSecond bigint NULL,
    PRIMARY KEY (TripId, Sequence));
INSERT #CurrentCalls
SELECT TripId, Sequence, StationId, ArrivalSecond, DepartureSecond FROM Metro.TimetableSeconds
OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

DECLARE @Mismatches bigint;
SELECT @Mismatches = COUNT_BIG(*) FROM #PreviousCalls oldCall
LEFT JOIN #CurrentCalls newCall ON newCall.TripId = oldCall.TripId AND newCall.Sequence = oldCall.Sequence
WHERE newCall.TripId IS NULL OR newCall.StationId <> oldCall.StationId OR newCall.ArrivalSecond <> oldCall.ArrivalSecond
    OR ISNULL(newCall.DepartureSecond, -1) <> ISNULL(oldCall.DepartureSecond, -1)
OPTION (MERGE JOIN, MAX_GRANT_PERCENT = 5, MAXDOP 1);
IF @Mismatches <> 0 OR (SELECT COUNT_BIG(*) FROM #CurrentCalls) <> (SELECT COUNT_BIG(*) FROM #PreviousCalls)
    THROW 51131, 'Simplifying the timetable keys changed a generated stop call.', 1;
DROP TABLE #PreviousCalls, #CurrentCalls;
