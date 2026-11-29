SET NOCOUNT ON;

CREATE TABLE #MetroKeys (
    SchemaName sysname NOT NULL,
    TableName sysname NOT NULL,
    ColumnName sysname NOT NULL,
    TargetTable sysname NOT NULL,
    PRIMARY KEY (SchemaName, TableName, ColumnName)
);

INSERT #MetroKeys VALUES
    ('Metro', 'Stations', 'Id', 'Stations'),
    ('Metro', 'Routes', 'Id', 'Routes'),
    ('Metro', 'StationLines', 'StationId', 'Stations'),
    ('Metro', 'RouteStops', 'RouteId', 'Routes'),
    ('Metro', 'RouteStops', 'StationId', 'Stations'),
    ('Metro', 'TrackSegments', 'RouteId', 'Routes'),
    ('Metro', 'TrackSegments', 'FromStationId', 'Stations'),
    ('Metro', 'TrackSegments', 'ToStationId', 'Stations'),
    ('Metro', 'TransferRules', 'StationId', 'Stations'),
    ('Metro', 'TransferRules', 'FromRouteId', 'Routes'),
    ('Metro', 'TransferRules', 'ToRouteId', 'Routes'),
    ('Metro', 'ScheduleGroups', 'RouteId', 'Routes'),
    ('Metro', 'ScheduleGroups', 'FromTerminalId', 'Stations'),
    ('Metro', 'ScheduleGroups', 'ToTerminalId', 'Stations'),
    ('Metro', 'ScheduleGroups', 'DirectionStationId', 'Stations'),
    ('Metro', 'ScheduleGroupStops', 'StationId', 'Stations'),
    ('Metro', 'StationAmenities', 'StationId', 'Stations'),
    ('Metro', 'StationEntrances', 'StationId', 'Stations'),
    ('app', 'MetroServiceAlertStations', 'StationId', 'Stations'),
    ('app', 'MetroFavoriteStations', 'StationId', 'Stations');

SELECT DISTINCT OBJECT_ID(QUOTENAME(SchemaName) + '.' + QUOTENAME(TableName), 'U') AS ObjectId
INTO #MetroTables FROM #MetroKeys;

SELECT k.SchemaName, k.TableName, k.ColumnName, k.TargetTable, c.is_nullable
INTO #MetroReferences
FROM #MetroKeys k JOIN sys.columns c ON c.object_id = OBJECT_ID(QUOTENAME(k.SchemaName) + '.' + QUOTENAME(k.TableName))
    AND c.name = k.ColumnName
WHERE k.ColumnName <> 'Id';

IF (SELECT COUNT(*) FROM #MetroReferences) <> (SELECT COUNT(*) - 2 FROM #MetroKeys)
    THROW 51006, 'A Metro reference column is missing.', 1;

CREATE TABLE #MetroConstraints (
    DropOrder int NOT NULL,
    DropSql nvarchar(max) NOT NULL,
    CreateSql nvarchar(max) NOT NULL
);

INSERT #MetroConstraints
SELECT 1,
    'ALTER TABLE ' + names.ChildTable + ' DROP CONSTRAINT ' + QUOTENAME(fk.name),
    'ALTER TABLE ' + names.ChildTable + ' WITH CHECK ADD CONSTRAINT ' + QUOTENAME(fk.name)
        + ' FOREIGN KEY (' + cols.ChildColumns + ') REFERENCES ' + names.ParentTable + ' (' + cols.ParentColumns + ')'
        + ' ON DELETE ' + REPLACE(fk.delete_referential_action_desc, '_', ' ')
        + ' ON UPDATE ' + REPLACE(fk.update_referential_action_desc, '_', ' ')
FROM sys.foreign_keys fk
CROSS APPLY (SELECT
    QUOTENAME(OBJECT_SCHEMA_NAME(fk.parent_object_id)) + '.' + QUOTENAME(OBJECT_NAME(fk.parent_object_id)),
    QUOTENAME(OBJECT_SCHEMA_NAME(fk.referenced_object_id)) + '.' + QUOTENAME(OBJECT_NAME(fk.referenced_object_id))
) names(ChildTable, ParentTable)
CROSS APPLY (
    SELECT STRING_AGG(QUOTENAME(child.name), ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id),
        STRING_AGG(QUOTENAME(parent.name), ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id)
    FROM sys.foreign_key_columns fkc
    JOIN sys.columns child ON child.object_id = fkc.parent_object_id AND child.column_id = fkc.parent_column_id
    JOIN sys.columns parent ON parent.object_id = fkc.referenced_object_id AND parent.column_id = fkc.referenced_column_id
    WHERE fkc.constraint_object_id = fk.object_id
) cols(ChildColumns, ParentColumns)
WHERE fk.parent_object_id IN (SELECT ObjectId FROM #MetroTables)
   OR fk.referenced_object_id IN (SELECT ObjectId FROM #MetroTables);

INSERT #MetroConstraints
SELECT 2,
    'ALTER TABLE ' + names.TableName + ' DROP CONSTRAINT ' + QUOTENAME(chk.name),
    'ALTER TABLE ' + names.TableName + ' WITH CHECK ADD CONSTRAINT ' + QUOTENAME(chk.name) + ' CHECK ' + chk.definition
FROM sys.check_constraints chk
CROSS APPLY (SELECT QUOTENAME(OBJECT_SCHEMA_NAME(chk.parent_object_id)) + '.' + QUOTENAME(OBJECT_NAME(chk.parent_object_id))) names(TableName)
WHERE chk.parent_object_id IN (SELECT ObjectId FROM #MetroTables);

INSERT #MetroConstraints
SELECT CASE WHEN i.is_primary_key = 1 OR i.is_unique_constraint = 1 THEN 4 ELSE 3 END,
    CASE WHEN i.is_primary_key = 1 OR i.is_unique_constraint = 1
        THEN 'ALTER TABLE ' + names.TableName + ' DROP CONSTRAINT ' + QUOTENAME(i.name)
        ELSE 'DROP INDEX ' + QUOTENAME(i.name) + ' ON ' + names.TableName END,
    CASE WHEN i.is_primary_key = 1 OR i.is_unique_constraint = 1
        THEN 'ALTER TABLE ' + names.TableName + ' ADD CONSTRAINT ' + QUOTENAME(i.name)
            + CASE WHEN i.is_primary_key = 1 THEN ' PRIMARY KEY ' ELSE ' UNIQUE ' END
            + CASE WHEN i.name = 'PK_MetroFavoriteStations' THEN 'NONCLUSTERED' ELSE i.type_desc END
            + ' (' + keyColumns.Columns + ')'
        ELSE 'CREATE ' + CASE WHEN i.is_unique = 1 THEN 'UNIQUE ' ELSE '' END + i.type_desc + ' INDEX '
            + QUOTENAME(i.name) + ' ON ' + names.TableName + ' (' + keyColumns.Columns + ')'
            + COALESCE(' INCLUDE (' + includes.Columns + ')', '')
            + COALESCE(' WHERE ' + i.filter_definition, '') END
FROM sys.indexes i
CROSS APPLY (SELECT QUOTENAME(OBJECT_SCHEMA_NAME(i.object_id)) + '.' + QUOTENAME(OBJECT_NAME(i.object_id))) names(TableName)
CROSS APPLY (
    SELECT STRING_AGG(QUOTENAME(c.name) + CASE WHEN ic.is_descending_key = 1 THEN ' DESC' ELSE '' END, ', ')
        WITHIN GROUP (ORDER BY ic.key_ordinal)
    FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
) keyColumns(Columns)
CROSS APPLY (
    SELECT STRING_AGG(QUOTENAME(c.name), ', ') WITHIN GROUP (ORDER BY ic.index_column_id)
    FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1
) includes(Columns)
WHERE i.object_id IN (SELECT ObjectId FROM #MetroTables) AND i.type IN (1, 2);

ALTER TABLE Metro.Stations ADD NumericKey int IDENTITY NOT NULL;
ALTER TABLE Metro.Routes ADD NumericKey int IDENTITY NOT NULL;

DECLARE @Table nvarchar(517), @Column sysname, @Target sysname, @Nullable bit, @Sql nvarchar(max), @Path nvarchar(776);
DECLARE keys_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT QUOTENAME(SchemaName) + '.' + QUOTENAME(TableName), ColumnName, TargetTable, is_nullable
    FROM #MetroReferences ORDER BY SchemaName, TableName, ColumnName;

OPEN keys_cursor;
FETCH NEXT FROM keys_cursor INTO @Table, @Column, @Target, @Nullable;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @Sql = 'ALTER TABLE ' + @Table + ' ADD ' + QUOTENAME('Numeric_' + @Column) + ' int NULL;';
    EXEC sp_executesql @Sql;
    SET @Sql = 'UPDATE child SET ' + QUOTENAME('Numeric_' + @Column) + ' = parent.NumericKey FROM '
        + @Table + ' child JOIN Metro.' + QUOTENAME(@Target) + ' parent ON parent.Id = child.' + QUOTENAME(@Column)
        + '; IF EXISTS (SELECT 1 FROM ' + @Table + ' WHERE ' + QUOTENAME(@Column) + ' IS NOT NULL AND '
        + QUOTENAME('Numeric_' + @Column) + ' IS NULL) THROW 51004, ''A Metro reference has no numeric key.'', 1;';
    EXEC sp_executesql @Sql;
    IF @Nullable = 0
    BEGIN
        SET @Sql = 'ALTER TABLE ' + @Table + ' ALTER COLUMN ' + QUOTENAME('Numeric_' + @Column) + ' int NOT NULL;';
        EXEC sp_executesql @Sql;
    END;
    FETCH NEXT FROM keys_cursor INTO @Table, @Column, @Target, @Nullable;
END;
CLOSE keys_cursor;

DECLARE constraints_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT DropSql FROM #MetroConstraints ORDER BY DropOrder;
OPEN constraints_cursor;
FETCH NEXT FROM constraints_cursor INTO @Sql;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sp_executesql @Sql;
    FETCH NEXT FROM constraints_cursor INTO @Sql;
END;
CLOSE constraints_cursor;
DEALLOCATE constraints_cursor;

DROP VIEW Metro.TimetableTrips, Metro.TimetableStops, Metro.TimetableSeconds;

OPEN keys_cursor;
FETCH NEXT FROM keys_cursor INTO @Table, @Column, @Target, @Nullable;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @Sql = 'ALTER TABLE ' + @Table + ' DROP COLUMN ' + QUOTENAME(@Column);
    EXEC sp_executesql @Sql;
    SET @Path = @Table + '.' + QUOTENAME('Numeric_' + @Column);
    EXEC sp_rename @Path, @Column, 'COLUMN';
    FETCH NEXT FROM keys_cursor INTO @Table, @Column, @Target, @Nullable;
END;
CLOSE keys_cursor;
DEALLOCATE keys_cursor;

EXEC sp_rename 'Metro.Stations.Id', 'Slug', 'COLUMN';
EXEC sp_rename 'Metro.Routes.Id', 'Slug', 'COLUMN';
EXEC sp_rename 'Metro.Stations.NumericKey', 'Id', 'COLUMN';
EXEC sp_rename 'Metro.Routes.NumericKey', 'Id', 'COLUMN';
GO

DECLARE @Sql nvarchar(max);
DECLARE constraints_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT CreateSql FROM #MetroConstraints ORDER BY DropOrder DESC;
OPEN constraints_cursor;
FETCH NEXT FROM constraints_cursor INTO @Sql;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sp_executesql @Sql;
    FETCH NEXT FROM constraints_cursor INTO @Sql;
END;
CLOSE constraints_cursor;
DEALLOCATE constraints_cursor;

CREATE UNIQUE INDEX IX_Stations_Slug ON Metro.Stations(Slug);
CREATE UNIQUE INDEX IX_Routes_Slug ON Metro.Routes(Slug);
DROP TABLE #MetroConstraints, #MetroReferences, #MetroTables, #MetroKeys;

IF EXISTS (SELECT 1 FROM Metro.FareProducts) OR EXISTS (SELECT 1 FROM Metro.FarePrices)
    THROW 51005, 'Legacy fares exist and require an explicit route mapping before migration.', 1;
DROP TABLE Metro.FarePrices, Metro.FareProducts;

CREATE TABLE Metro.Prices (
    Id int IDENTITY CONSTRAINT PK_Prices PRIMARY KEY,
    RouteId int NOT NULL REFERENCES Metro.Routes(Id) CONSTRAINT UQ_Prices_Route UNIQUE,
    Amount int NOT NULL CONSTRAINT CK_Prices_Amount CHECK (Amount >= 0)
);

CREATE TABLE Metro.RouteTrainConfigurations (
    Id int IDENTITY CONSTRAINT PK_RouteTrainConfigurations PRIMARY KEY,
    RouteId int NOT NULL REFERENCES Metro.Routes(Id),
    CarriageCount smallint NOT NULL CHECK (CarriageCount > 0),
    DoorsPerCarriage smallint NULL CHECK (DoorsPerCarriage > 0),
    CONSTRAINT UQ_RouteTrainConfigurations_Route UNIQUE (Id, RouteId)
);

CREATE TABLE Metro.BoardingPositions (
    Id int IDENTITY CONSTRAINT PK_BoardingPositions PRIMARY KEY,
    StationId int NOT NULL REFERENCES Metro.Stations(Id),
    RouteId int NOT NULL REFERENCES Metro.Routes(Id),
    DirectionStationId int NOT NULL REFERENCES Metro.Stations(Id),
    TrainConfigurationId int NULL,
    CarriageNumber int NOT NULL CHECK (CarriageNumber > 0),
    DoorNumber int NOT NULL CHECK (DoorNumber > 0),
    CONSTRAINT FK_BoardingPositions_Configuration FOREIGN KEY (TrainConfigurationId, RouteId)
        REFERENCES Metro.RouteTrainConfigurations(Id, RouteId),
    CONSTRAINT UQ_BoardingPositions_Location UNIQUE (StationId, RouteId, DirectionStationId,
        TrainConfigurationId, CarriageNumber, DoorNumber)
);

CREATE TABLE Metro.BoardingPositionDestinations (
    Id int IDENTITY CONSTRAINT PK_BoardingPositionDestinations PRIMARY KEY,
    BoardingPositionId int NOT NULL REFERENCES Metro.BoardingPositions(Id) ON DELETE CASCADE,
    ToRouteId int NULL REFERENCES Metro.Routes(Id),
    StationEntranceId int NULL REFERENCES Metro.StationEntrances(Id),
    EscalatorIn bit NULL,
    EscalatorOut bit NULL,
    CONSTRAINT CK_BoardingPositionDestinations_Exit CHECK (ToRouteId IS NULL OR StationEntranceId IS NULL),
    CONSTRAINT UQ_BoardingPositionDestinations_Target UNIQUE (BoardingPositionId, ToRouteId, StationEntranceId)
);

IF SCHEMA_ID('MetroRead') IS NULL EXEC ('CREATE SCHEMA MetroRead');
GO

-- Stable public slugs remain the app's wire identifiers. Storage foreign keys
-- use integers. These projections keep older offline clients and links working.
CREATE VIEW MetroRead.Stations AS
SELECT Slug AS Id, NameFa, NameEn, Latitude, Longitude, IsOperational FROM Metro.Stations;
GO
CREATE VIEW MetroRead.Routes AS
SELECT Slug AS Id, LineId, BranchCode FROM Metro.Routes;
GO
CREATE VIEW MetroRead.StationLines AS
SELECT s.Slug AS StationId, sl.LineId, sl.IsOperational
FROM Metro.StationLines sl JOIN Metro.Stations s ON s.Id = sl.StationId;
GO
CREATE VIEW MetroRead.RouteStops AS
SELECT r.Slug AS RouteId, stop.Sequence, s.Slug AS StationId, stop.IsOperational
FROM Metro.RouteStops stop JOIN Metro.Routes r ON r.Id = stop.RouteId
JOIN Metro.Stations s ON s.Id = stop.StationId;
GO
CREATE VIEW MetroRead.TrackSegments AS
SELECT seg.Id, seg.SourceId, r.Slug AS RouteId, a.Slug AS FromStationId, b.Slug AS ToStationId, seg.IsOperational
FROM Metro.TrackSegments seg JOIN Metro.Routes r ON r.Id = seg.RouteId
JOIN Metro.Stations a ON a.Id = seg.FromStationId JOIN Metro.Stations b ON b.Id = seg.ToStationId;
GO
CREATE VIEW MetroRead.TransferRules AS
SELECT t.Id, s.Slug AS StationId, t.FromLineId, t.ToLineId, a.Slug AS FromRouteId, b.Slug AS ToRouteId, t.WalkSeconds
FROM Metro.TransferRules t JOIN Metro.Stations s ON s.Id = t.StationId
LEFT JOIN Metro.Routes a ON a.Id = t.FromRouteId LEFT JOIN Metro.Routes b ON b.Id = t.ToRouteId;
GO
CREATE VIEW MetroRead.ScheduleGroups AS
SELECT g.Id, r.Slug AS RouteId, g.ScheduleKey, g.IsBranchService, a.Slug AS FromTerminalId, b.Slug AS ToTerminalId
FROM Metro.ScheduleGroups g JOIN Metro.Routes r ON r.Id = g.RouteId
JOIN Metro.Stations a ON a.Id = g.FromTerminalId JOIN Metro.Stations b ON b.Id = g.ToTerminalId;
GO
CREATE VIEW MetroRead.StationAmenities AS
SELECT s.Slug AS StationId, a.HasRestroom, a.HasElevator, a.HasAtm, a.HasCoffeeShop, a.HasFastFood,
    a.HasGroceryStore, a.HasFreeWifi, a.HasPrayerRoom, a.HasParking, a.HasPolice
FROM Metro.StationAmenities a JOIN Metro.Stations s ON s.Id = a.StationId;
GO
CREATE VIEW MetroRead.StationEntrances AS
SELECT e.Id, s.Slug AS StationId, e.Code, e.Latitude, e.Longitude, e.EscalatorUp, e.EscalatorDown
FROM Metro.StationEntrances e JOIN Metro.Stations s ON s.Id = e.StationId;
GO
CREATE VIEW MetroRead.ServiceAlertStations AS
SELECT a.AlertId, s.Slug AS StationId
FROM app.MetroServiceAlertStations a JOIN Metro.Stations s ON s.Id = a.StationId;
GO
CREATE VIEW MetroRead.FavoriteStations AS
SELECT f.UserId, s.Slug AS StationId, f.AddedAtUtc
FROM app.MetroFavoriteStations f JOIN Metro.Stations s ON s.Id = f.StationId;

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
SELECT TripId, Sequence, station.Slug AS StationId,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (ArrivalSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(smallint, (ArrivalSecond - (ArrivalSecond % 86400 + 86400) % 86400) / 86400) AS ArrivalDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (DepartureSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS DepartureTime,
    CONVERT(tinyint, DepartureSecond / 86400) AS DepartureDayOffset
FROM Metro.TimetableSeconds stops JOIN Metro.Stations station ON station.Id = stops.StationId;
GO

CREATE VIEW Metro.TimetableTrips AS
SELECT t.Id, t.ScheduleGroupId, t.DayTypeCode, direction.Slug AS DirectionStationId,
    origin.Slug AS OriginStationId, destination.Slug AS DestinationStationId, g.IsExpress,
    t.DepartureTime, t.DepartureDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, s.ArrivalSecond % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(tinyint, s.ArrivalSecond / 86400) AS ArrivalDayOffset
FROM Metro.Trips t
JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN Metro.Stations direction ON direction.Id = g.DirectionStationId
JOIN Metro.Stations origin ON origin.Id = g.FromTerminalId
JOIN Metro.Stations destination ON destination.Id = g.ToTerminalId
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;
