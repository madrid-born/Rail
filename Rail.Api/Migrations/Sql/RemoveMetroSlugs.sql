-- The read models use decimal text for IDs because browser URLs and route
-- parameters are strings. Every identifier comes from the integer storage key.
ALTER VIEW MetroRead.Stations AS
SELECT CONVERT(varchar(11), s.Id) AS Id, s.NameFa, s.NameEn, s.Latitude, s.Longitude,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.StationLines sl WHERE sl.StationId = s.Id AND sl.IsOperational = 1)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.Stations s;
GO
ALTER VIEW MetroRead.Routes AS
SELECT CONVERT(varchar(11), Id) AS Id, LineId, BranchCode FROM Metro.Routes;
GO
ALTER VIEW MetroRead.StationLines AS
SELECT CONVERT(varchar(11), StationId) AS StationId, LineId, IsOperational FROM Metro.StationLines;
GO
ALTER VIEW MetroRead.RouteStops AS
SELECT CONVERT(varchar(11), RouteId) AS RouteId, Sequence, CONVERT(varchar(11), StationId) AS StationId, IsOperational
FROM Metro.RouteStops;
GO
ALTER VIEW MetroRead.TrackSegments AS
SELECT seg.Id, CONVERT(varchar(11), seg.RouteId) AS RouteId,
    CONVERT(varchar(11), seg.FromStationId) AS FromStationId, CONVERT(varchar(11), seg.ToStationId) AS ToStationId,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.TrackSegmentPoints p WHERE p.TrackSegmentId = seg.Id)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.TrackSegments seg;
GO
ALTER VIEW MetroRead.TransferRules AS
SELECT Id, CONVERT(varchar(11), StationId) AS StationId, FromLineId, ToLineId,
    CONVERT(varchar(11), FromRouteId) AS FromRouteId, CONVERT(varchar(11), ToRouteId) AS ToRouteId, WalkSeconds
FROM Metro.TransferRules;
GO
ALTER VIEW MetroRead.ScheduleGroups AS
SELECT g.Id, CONVERT(varchar(11), g.RouteId) AS RouteId, g.IsBranchService,
    CONVERT(varchar(11), origins.StationId) AS FromTerminalId, CONVERT(varchar(11), g.ToTerminalId) AS ToTerminalId
FROM Metro.ScheduleGroups g JOIN Metro.ScheduleGroupOrigins origins ON origins.ScheduleGroupId = g.Id;
GO
ALTER VIEW MetroRead.StationAmenities AS
SELECT CONVERT(varchar(11), StationId) AS StationId, HasRestroom, HasElevator, HasAtm, HasCoffeeShop, HasFastFood,
    HasGroceryStore, HasFreeWifi, HasPrayerRoom, HasParking, HasPolice
FROM Metro.StationAmenities;
GO
ALTER VIEW MetroRead.StationEntrances AS
SELECT Id, CONVERT(varchar(11), StationId) AS StationId, Code, Latitude, Longitude, EscalatorUp, EscalatorDown
FROM Metro.StationEntrances;
GO
ALTER VIEW MetroRead.ServiceAlertStations AS
SELECT AlertId, CONVERT(varchar(11), StationId) AS StationId FROM app.MetroServiceAlertStations;
GO
ALTER VIEW MetroRead.FavoriteStations AS
SELECT UserId, CONVERT(varchar(11), StationId) AS StationId, AddedAtUtc FROM app.MetroFavoriteStations;
GO
ALTER VIEW Metro.TimetableStops AS
SELECT TripId, Sequence, CONVERT(varchar(11), StationId) AS StationId,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (ArrivalSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(smallint, (ArrivalSecond - (ArrivalSecond % 86400 + 86400) % 86400) / 86400) AS ArrivalDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (DepartureSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS DepartureTime,
    CONVERT(tinyint, DepartureSecond / 86400) AS DepartureDayOffset
FROM Metro.TimetableSeconds;
GO
ALTER VIEW Metro.TimetableTrips AS
SELECT t.Id, t.ScheduleGroupId, dt.Code AS DayTypeCode,
    CONVERT(varchar(11), g.DirectionStationId) AS DirectionStationId,
    CONVERT(varchar(11), origins.StationId) AS OriginStationId,
    CONVERT(varchar(11), g.ToTerminalId) AS DestinationStationId, g.IsExpress,
    t.DepartureTime, t.DepartureDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, s.ArrivalSecond % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(tinyint, s.ArrivalSecond / 86400) AS ArrivalDayOffset
FROM Metro.Trips t
JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId
JOIN Metro.ScheduleGroupOrigins origins ON origins.ScheduleGroupId = g.Id
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;
GO
DROP INDEX IX_Stations_Slug ON Metro.Stations;
DROP INDEX IX_Routes_Slug ON Metro.Routes;
ALTER TABLE Metro.Stations DROP COLUMN Slug;
ALTER TABLE Metro.Routes DROP COLUMN Slug;
