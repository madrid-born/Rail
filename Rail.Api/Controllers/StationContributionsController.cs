using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/stations/{stationId:int}/contributions")]
public sealed class StationContributionsController(AppDbContext db, UserManager<ApplicationUser> users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<StationContributionOptions>> Get(int stationId, CancellationToken cancellationToken)
        => await GetOptions(stationId, true, cancellationToken);

    [AllowAnonymous]
    [HttpGet("confirmed-platforms")]
    public async Task<IActionResult> ConfirmedPlatforms(int stationId, CancellationToken cancellationToken)
    {
        var result = await GetOptions(stationId, false, cancellationToken);
        if (result.Value is not { } options) return result.Result!;
        var platforms = new List<object>();
        foreach (var platform in options.Platforms)
        {
            var records = await ReadPositions(stationId, platform.Id, true, cancellationToken);
            platforms.Add(new { Platform = platform, Positions = records });
        }
        return Ok(platforms);
    }

    private async Task<ActionResult<StationContributionOptions>> GetOptions(int stationId, bool requireOpen, CancellationToken cancellationToken)
    {
        var station = await db.StationRecords.Where(station => station.Id == stationId)
            .Select(station => new
            {
                station.NameFa, station.Latitude, station.Longitude,
                IsOpen = db.RemainingStations.Any(remaining => remaining.StationId == station.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (station is null) return NotFound();
        if (requireOpen && !station.IsOpen) return StationNotOpen();

        var stationKey = stationId.ToString(CultureInfo.InvariantCulture);
        var lineColors = await db.StationLines.Where(membership => membership.StationId == stationKey
                && membership.IsOperational && membership.Line.IsOperational)
            .OrderBy(membership => membership.LineId)
            .Select(membership => new { membership.LineId, membership.Line.Color })
            .ToDictionaryAsync(line => line.LineId, line => line.Color, cancellationToken);
        if (lineColors.Count == 0)
            return new StationContributionOptions(station.NameFa, station.Latitude, station.Longitude, lineColors, []);

        var operatingLineIds = lineColors.Keys.ToArray();
        var boardingStops = db.RouteStops.Where(stop => stop.StationId == stationKey && stop.IsOperational);
        // Keep the reusable query outside the projection so EF receives scalar endpoints.
        var operatingStops = db.RouteStops.Where(stop => stop.IsOperational
            && db.StationLines.Any(membership => membership.StationId == stop.StationId
                && membership.LineId == stop.Route.LineId && membership.IsOperational));
        var configurations = await (from configuration in db.RouteTrainConfigurations
            join route in db.MetroRoutes on configuration.RouteId.ToString() equals route.Id
            join boarding in boardingStops on route.Id equals boarding.RouteId
            join endpoint in db.RouteStops on new { RouteId = route.Id, StationId = configuration.DirectionStationId.ToString() }
                equals new { endpoint.RouteId, endpoint.StationId }
            where operatingLineIds.Contains(route.LineId)
            let towardHigherSequence = endpoint.Sequence > boarding.Sequence
                || (endpoint.Sequence == boarding.Sequence && operatingStops.Any(stop => stop.RouteId == route.Id
                    && stop.Sequence < boarding.Sequence))
            let destinationName = operatingStops.Where(stop => stop.RouteId == route.Id && (towardHigherSequence
                    ? stop.Sequence >= boarding.Sequence && stop.Sequence <= endpoint.Sequence
                    : stop.Sequence <= boarding.Sequence && stop.Sequence >= endpoint.Sequence))
                .OrderBy(stop => towardHigherSequence ? -stop.Sequence : stop.Sequence)
                .Select(stop => stop.Station.NameFa).FirstOrDefault()
            let originName = operatingStops.Where(stop => stop.RouteId == route.Id)
                .OrderBy(stop => towardHigherSequence ? stop.Sequence : -stop.Sequence)
                .Select(stop => stop.Station.NameFa).FirstOrDefault()
            orderby route.LineId, configuration.RouteId, destinationName, configuration.Id
            select new
            {
                configuration.Id, configuration.RouteId, route.LineId, LineName = route.Line.NameFa, DestinationName = destinationName,
                OriginName = originName, TowardHigherSequence = towardHigherSequence,
                IsArrival = !operatingStops.Any(stop => stop.RouteId == route.Id && (towardHigherSequence
                    ? stop.Sequence > boarding.Sequence && stop.Sequence <= endpoint.Sequence
                    : stop.Sequence < boarding.Sequence && stop.Sequence >= endpoint.Sequence)),
                configuration.CarriageCount, configuration.DoorsPerCarriage,
            })
            .ToArrayAsync(cancellationToken);
        var platforms = configurations.Where(option => option.DestinationName is not null)
            .Select(option => new PlatformContributionOption(option.Id, option.RouteId, option.LineId, option.LineName,
                lineColors[option.LineId], option.DestinationName!, option.OriginName ?? station.NameFa,
                option.TowardHigherSequence, option.CarriageCount, option.DoorsPerCarriage, option.IsArrival)).ToArray();

        return new StationContributionOptions(station.NameFa, station.Latitude, station.Longitude, lineColors, platforms);
    }

    [HttpGet("platform/{configurationId:int}/positions")]
    public async Task<DoorAccess[]> GetBoardingPositions(int stationId, int configurationId, CancellationToken cancellationToken)
        => await ReadPositions(stationId, configurationId, false, cancellationToken);

    private async Task<DoorAccess[]> ReadPositions(int stationId, int configurationId, bool confirmedOnly, CancellationToken cancellationToken)
    {
        var currentUser = users.GetUserId(User);
        var rows = await db.Database.SqlQuery<DoorAccess>($"""
            SELECT p.CarriageNumber, p.DoorNumber, d.ToRouteTrainConfigurationId AS TargetId,
                COALESCE(d.EscalatorIn, CAST(0 AS bit)) AS EscalatorIn, COALESCE(d.EscalatorOut, CAST(0 AS bit)) AS EscalatorOut,
                COALESCE(d.Stairs, CAST(0 AS bit)) AS Stairs, COALESCE(d.Elavator, CAST(0 AS bit)) AS Elevator,
                CAST(1 AS bit) AS Confirmed, s.NameFa AS DestinationName,
                CAST(CASE WHEN d.Id IS NULL THEN 0 ELSE 1 END AS bit) AS HasDestination, CAST(NULL AS int) AS MainId, CAST(0 AS bit) AS IsOwner, CAST(0 AS bit) AS CanEdit,
                0 AS AcceptCount, 0 AS RejectCount, CAST(NULL AS bit) AS MyVote
            FROM Metro.BoardingPositions p
            LEFT JOIN Metro.BoardingPositionDestinations d ON d.BoardingPositionId = p.Id
            LEFT JOIN Metro.RouteTrainConfigurations c ON c.Id = d.ToRouteTrainConfigurationId
            LEFT JOIN Metro.Stations s ON s.Id = c.DirectionStationId
            WHERE p.StationId = {stationId} AND p.TrainConfigurationId = {configurationId}
            UNION ALL
            SELECT p.CarriageNumber, p.DoorNumber, d.ToRouteTrainConfigurationId,
                COALESCE(d.EscalatorIn, CAST(0 AS bit)), COALESCE(d.EscalatorOut, CAST(0 AS bit)), d.Stairs, d.Elavator,
                CAST(0 AS bit), s.NameFa, CAST(1 AS bit), m.Id,
                CAST(CASE WHEN m.IdentityUserId = {currentUser} THEN 1 ELSE 0 END AS bit),
                CAST(CASE WHEN m.IdentityUserId = {currentUser} AND NOT EXISTS
                    (SELECT 1 FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id) THEN 1 ELSE 0 END AS bit),
                (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=1),
                (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=0),
                (SELECT TOP(1) v.Accept FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.IdentityUserId={currentUser} ORDER BY v.Id DESC)
            FROM COLLABORATION.BoardingPositions p
            JOIN COLLABORATION.BoardingPositionDestinations d ON d.BoardingPositionId = p.Id
            JOIN COLLABORATION.__Main__ m ON m.TableName=N'BoardingPositionDestinations' AND m.IdInTable=d.Id AND m.IsRejected IS NULL
            LEFT JOIN Metro.RouteTrainConfigurations c ON c.Id = d.ToRouteTrainConfigurationId
            LEFT JOIN Metro.Stations s ON s.Id = c.DirectionStationId
            WHERE p.StationId = {stationId} AND p.TrainConfigurationId = {configurationId}
                AND {confirmedOnly} = CAST(0 AS bit)
                AND EXISTS (SELECT 1 FROM COLLABORATION.__Main__ m WHERE m.TableName = N'BoardingPositionDestinations'
                    AND m.IdInTable = d.Id AND m.IsRejected IS NULL)
                AND NOT EXISTS (SELECT 1 FROM Metro.BoardingPositions confirmed
                    WHERE confirmed.StationId = p.StationId AND confirmed.TrainConfigurationId = p.TrainConfigurationId
                    AND confirmed.CarriageNumber = p.CarriageNumber AND confirmed.DoorNumber = p.DoorNumber)
            """).ToArrayAsync(cancellationToken);
        return rows;
    }

    [HttpPost("platform/{configurationId:int}/positions")]
    public async Task<IActionResult> AddBoardingPosition(int stationId, int configurationId, BoardingPositionContribution request,
        CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null || !Guid.TryParse(user.Id, out var userId)) return Unauthorized();

        if (request.Destinations is not { Length: > 0 } || request.Destinations.Any(destination => destination is null ||
                !(destination.EscalatorIn || destination.EscalatorOut || destination.Stairs || destination.Elevator))
            || request.Destinations.Select(destination => destination.ToTrainConfigurationId).Distinct().Count() != request.Destinations.Length)
            return BadRequest(new { code = "invalid_boarding_destinations" });

        var destinations = JsonSerializer.Serialize(request.Destinations, JsonSerializerOptions.Web);
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync<IActionResult>(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                // The queue row also serializes retries and concurrent edits to the same station.
                var open = await db.Database.SqlQuery<int>($"""
                    SELECT [StationId] AS [Value] FROM [COLLABORATION].[RemainingStations] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [StationId] = {stationId}
                    """).AnyAsync(cancellationToken);
                if (!open) return StationNotOpen();

                var result = await Get(stationId, cancellationToken);
                if (result.Value is not { } options) return result.Result!;
                var platform = options.Platforms.SingleOrDefault(option => option.Id == configurationId);
                if (platform is null) return NotFound();
                if (request.CarriageNumber < 1 || request.CarriageNumber > platform.CarriageCount
                    || request.DoorNumber < 1 || platform.DoorsPerCarriage is not { } doors || request.DoorNumber > doors)
                    return BadRequest(new { code = "invalid_boarding_position" });

                if (request.Destinations.Any(destination => destination.ToTrainConfigurationId is int target
                    && !options.Platforms.Any(option => option.Id == target && option.RouteId != platform.RouteId && !option.IsArrival)))
                    return BadRequest(new { code = "invalid_boarding_destinations" });

                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    IF EXISTS (SELECT 1 FROM Metro.BoardingPositions WITH (UPDLOCK, HOLDLOCK)
                        WHERE StationId = {stationId} AND TrainConfigurationId = {configurationId}
                            AND CarriageNumber = {request.CarriageNumber} AND DoorNumber = {request.DoorNumber})
                        THROW 51174, 'This door already has confirmed boarding data.', 1;

                    IF NOT EXISTS (SELECT 1 FROM [Identity].[AspNetUsers] WITH (HOLDLOCK) WHERE [Id] = {user.Id})
                        THROW 51171, 'Account no longer exists.', 1;

                    DECLARE @requested TABLE ([TargetId] int NULL, [EscalatorIn] bit NOT NULL, [EscalatorOut] bit NOT NULL,
                        [Stairs] bit NOT NULL, [Elevator] bit NOT NULL);
                    INSERT INTO @requested SELECT [TargetId], [EscalatorIn], [EscalatorOut], [Stairs], [Elevator]
                    FROM OPENJSON({destinations}) WITH ([TargetId] int '$.toTrainConfigurationId', [EscalatorIn] bit '$.escalatorIn',
                        [EscalatorOut] bit '$.escalatorOut', [Stairs] bit '$.stairs', [Elevator] bit '$.elevator');

                    DECLARE @positionId int = (SELECT TOP(1) p.Id FROM COLLABORATION.BoardingPositions p
                        JOIN COLLABORATION.__Main__ m ON m.TableName=N'BoardingPositions' AND m.IdInTable=p.Id
                        WHERE p.StationId={stationId} AND p.TrainConfigurationId={configurationId}
                        AND p.CarriageNumber={request.CarriageNumber} AND p.DoorNumber={request.DoorNumber}
                        AND m.UserId={userId} AND m.IsRejected IS NULL
                        AND NOT EXISTS (SELECT 1 FROM COLLABORATION.BoardingPositionDestinations d
                            JOIN COLLABORATION.__Main__ dm ON dm.TableName=N'BoardingPositionDestinations' AND dm.IdInTable=d.Id
                            WHERE d.BoardingPositionId=p.Id AND (dm.IsRejected IS NOT NULL OR EXISTS
                                (SELECT 1 FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=dm.Id))) ORDER BY p.Id DESC);
                    DELETE requested FROM @requested requested
                    WHERE EXISTS (
                        SELECT 1 FROM COLLABORATION.BoardingPositions p
                        JOIN COLLABORATION.BoardingPositionDestinations d ON d.BoardingPositionId=p.Id
                        JOIN COLLABORATION.__Main__ m ON m.TableName=N'BoardingPositionDestinations'
                            AND m.IdInTable=d.Id AND m.IsRejected IS NULL
                        WHERE p.StationId={stationId} AND p.TrainConfigurationId={configurationId}
                            AND p.CarriageNumber={request.CarriageNumber} AND p.DoorNumber={request.DoorNumber}
                            AND (@positionId IS NULL OR p.Id<>@positionId)
                            AND (d.ToRouteTrainConfigurationId=requested.TargetId
                                OR (d.ToRouteTrainConfigurationId IS NULL AND requested.TargetId IS NULL))
                            AND COALESCE(d.EscalatorIn,0)=requested.EscalatorIn
                            AND COALESCE(d.EscalatorOut,0)=requested.EscalatorOut
                            AND d.Stairs=requested.Stairs AND d.Elavator=requested.Elevator);
                    IF NOT EXISTS (SELECT 1 FROM @requested)
                        THROW 51175, 'All submitted access information already exists.', 1;

                    IF @positionId IS NULL
                    BEGIN
                        INSERT INTO COLLABORATION.BoardingPositions (StationId,TrainConfigurationId,CarriageNumber,DoorNumber)
                        VALUES ({stationId},{configurationId},{request.CarriageNumber},{request.DoorNumber});
                        SET @positionId=CONVERT(int,SCOPE_IDENTITY());
                        INSERT INTO COLLABORATION.__Main__ (UserId,TableName,IdInTable)
                        VALUES ({userId},N'BoardingPositions',@positionId);
                    END
                    ELSE
                    BEGIN
                        DELETE m FROM COLLABORATION.__Main__ m JOIN COLLABORATION.BoardingPositionDestinations d
                            ON m.TableName=N'BoardingPositionDestinations' AND m.IdInTable=d.Id WHERE d.BoardingPositionId=@positionId;
                        DELETE FROM COLLABORATION.BoardingPositionDestinations WHERE BoardingPositionId=@positionId;
                    END;

                    DECLARE @inserted TABLE ([Id] int NOT NULL);
                    INSERT INTO [COLLABORATION].[BoardingPositionDestinations]
                        ([BoardingPositionId], [ToRouteTrainConfigurationId], [EscalatorIn], [EscalatorOut], [Stairs], [Elavator])
                    OUTPUT INSERTED.[Id] INTO @inserted
                    SELECT @positionId, requested.[TargetId], requested.[EscalatorIn], requested.[EscalatorOut], requested.[Stairs], requested.[Elevator]
                    FROM @requested AS requested
                    WHERE NOT EXISTS (SELECT 1 FROM [COLLABORATION].[BoardingPositionDestinations] AS existing
                        WHERE existing.[BoardingPositionId] = @positionId
                            AND (existing.[ToRouteTrainConfigurationId] = requested.[TargetId]
                                OR (existing.[ToRouteTrainConfigurationId] IS NULL AND requested.[TargetId] IS NULL)));

                    INSERT INTO [COLLABORATION].[__Main__] ([UserId], [TableName], [IdInTable])
                    SELECT {userId}, N'BoardingPositionDestinations', [Id] FROM @inserted;
                    """, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return NoContent();
            });
        }
        catch (SqlException exception) when (exception.Number is 51171 or 51173 or 51174 or 51175 or 2601 or 2627)
        {
            if (exception.Number == 51175) return Conflict(new { code = "boarding_data_exists" });
            if (exception.Number == 51174) return Conflict(new { code = "boarding_door_confirmed" });
            return exception.Number == 51171 ? Unauthorized() : Conflict();
        }
    }

    [HttpPut("platform/{configurationId:int}/positions/{mainId:int}/vote")]
    public async Task<IActionResult> Vote(int stationId, int configurationId, int mainId, PositionVote request, CancellationToken cancellationToken)
        => await VoteOnSubmission(stationId, mainId, request, userId => $"""
            SELECT m.Id AS Value FROM COLLABORATION.__Main__ m
            JOIN COLLABORATION.BoardingPositionDestinations d ON m.TableName=N'BoardingPositionDestinations' AND m.IdInTable=d.Id
            JOIN COLLABORATION.BoardingPositions p ON p.Id=d.BoardingPositionId
            WHERE m.Id={mainId} AND m.IsRejected IS NULL AND m.UserId<>{userId}
                AND p.StationId={stationId} AND p.TrainConfigurationId={configurationId}
                AND NOT EXISTS (SELECT 1 FROM Metro.BoardingPositions c WHERE c.StationId=p.StationId
                    AND c.TrainConfigurationId=p.TrainConfigurationId AND c.CarriageNumber=p.CarriageNumber AND c.DoorNumber=p.DoorNumber)
            """, cancellationToken);

    [HttpPut("entrances/{mainId:int}/vote")]
    public async Task<IActionResult> VoteOnEntrance(int stationId, int mainId, PositionVote request, CancellationToken cancellationToken)
        => await VoteOnSubmission(stationId, mainId, request, userId => $"""
            SELECT m.Id AS Value FROM COLLABORATION.__Main__ m
            JOIN COLLABORATION.StationEntrances e ON m.TableName=N'StationEntrances' AND m.IdInTable=e.Id
            WHERE m.Id={mainId} AND e.StationId={stationId} AND m.UserId<>{userId}
                AND m.IsRejected IS NULL AND m.AcceptanceDateTime IS NULL
            """, cancellationToken);

    private async Task<IActionResult> VoteOnSubmission(int stationId, int mainId, PositionVote request,
        Func<Guid, FormattableString> eligibilityQuery, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null || !Guid.TryParse(user.Id, out var userId)) return Unauthorized();
        return await db.Database.CreateExecutionStrategy().ExecuteAsync<IActionResult>(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var open = await db.Database.SqlQuery<int>($"""
                SELECT StationId AS Value FROM COLLABORATION.RemainingStations WITH (UPDLOCK,HOLDLOCK) WHERE StationId={stationId}
                """).AnyAsync(cancellationToken);
            if (!open) return StationNotOpen();
            var eligible = await db.Database.SqlQuery<int>(eligibilityQuery(userId)).AnyAsync(cancellationToken);
            if (!eligible) return Conflict();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE COLLABORATION.__UserAcceptance__ SET Accept={request.Accept} WHERE MainId={mainId} AND UserId={userId};
                IF @@ROWCOUNT=0 INSERT INTO COLLABORATION.__UserAcceptance__ (MainId,UserId,Accept) VALUES ({mainId},{userId},{request.Accept});
                """, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return NoContent();
        });
    }

    [HttpGet("entrances")]
    public async Task<PendingEntrance[]> PendingEntrances(int stationId, CancellationToken cancellationToken)
        => await db.Database.SqlQuery<PendingEntrance>($"""
            SELECT e.Id, m.Id AS MainId, TRY_CONVERT(int, e.Code) AS Number, e.Latitude, e.Longitude,
                CAST(CASE WHEN m.IdentityUserId = {users.GetUserId(User)} THEN 1 ELSE 0 END AS bit) AS IsOwner,
                (SELECT TOP (1) v.Accept FROM COLLABORATION.__UserAcceptance__ v
                    WHERE v.MainId = m.Id AND v.IdentityUserId = {users.GetUserId(User)} ORDER BY v.Id DESC) AS MyVote,
                e.EscalatorDown AS EscalatorIn, e.EscalatorUp AS EscalatorOut, e.Stairs, e.Elavator AS Elevator
            FROM COLLABORATION.StationEntrances e
            JOIN COLLABORATION.__Main__ m ON m.TableName = N'StationEntrances' AND m.IdInTable = e.Id
            WHERE e.StationId = {stationId} AND m.IsRejected IS NULL AND m.AcceptanceDateTime IS NULL
            ORDER BY e.Id DESC
            """).ToArrayAsync(cancellationToken);

    [HttpPost("entrances")]
    public async Task<IActionResult> AddEntrance(int stationId, EntranceContribution request, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null || !Guid.TryParse(user.Id, out var userId)) return Unauthorized();

        var numberCode = request.Number?.ToString(CultureInfo.InvariantCulture);
        var code = numberCode ?? $"ورودی-{Guid.NewGuid():N}";
        var latitude = new SqlParameter("@selectedLatitude", SqlDbType.Decimal)
            { Precision = 10, Scale = 7, Value = decimal.Round(request.Latitude!.Value, 7) };
        var longitude = new SqlParameter("@selectedLongitude", SqlDbType.Decimal)
            { Precision = 10, Scale = 7, Value = decimal.Round(request.Longitude!.Value, 7) };

        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                // Serialize submissions for this station so a retry can reuse a matching pending request.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @latitude decimal(10, 7) = {latitude}, @longitude decimal(10, 7) = {longitude};

                    IF NOT EXISTS (SELECT 1 FROM [COLLABORATION].[RemainingStations] WITH (UPDLOCK, HOLDLOCK) WHERE [StationId] = {stationId})
                        THROW 51170, 'Station is not open for contributions.', 1;

                    IF NOT EXISTS (SELECT 1 FROM [Metro].[Stations] WITH (HOLDLOCK) WHERE [Id] = {stationId})
                        THROW 51172, 'Station no longer exists.', 1;

                    IF NOT EXISTS (SELECT 1 FROM [Identity].[AspNetUsers] WITH (HOLDLOCK) WHERE [Id] = {user.Id})
                        THROW 51171, 'Account no longer exists.', 1;

                    IF EXISTS (
                        SELECT 1 FROM [COLLABORATION].[StationEntrances] AS entrance
                        JOIN [COLLABORATION].[__Main__] AS submission
                          ON submission.[TableName] = N'StationEntrances' AND submission.[IdInTable] = entrance.[Id]
                        WHERE entrance.[StationId] = {stationId} AND entrance.[Latitude] = @latitude
                          AND entrance.[Longitude] = @longitude AND ({numberCode} IS NULL OR entrance.[Code] = {numberCode})
                          AND COALESCE(entrance.EscalatorDown, 0) = {request.EscalatorIn}
                          AND COALESCE(entrance.EscalatorUp, 0) = {request.EscalatorOut}
                          AND entrance.Stairs = {request.Stairs} AND entrance.Elavator = {request.Elevator}
                          AND submission.[UserId] = {userId} AND submission.[IsRejected] IS NULL
                          AND submission.[AcceptanceDateTime] IS NULL)
                        RETURN;

                    DECLARE @entrance TABLE ([Id] int NOT NULL);
                    INSERT INTO [COLLABORATION].[StationEntrances]
                        ([StationId], [Code], [Latitude], [Longitude], [EscalatorDown], [EscalatorUp], [Stairs], [Elavator])
                    OUTPUT INSERTED.[Id] INTO @entrance
                    VALUES ({stationId}, {code}, @latitude, @longitude,
                        {request.EscalatorIn}, {request.EscalatorOut}, {request.Stairs}, {request.Elevator});

                    INSERT INTO [COLLABORATION].[__Main__] ([UserId], [TableName], [IdInTable])
                    SELECT {userId}, N'StationEntrances', [Id] FROM @entrance;
                    """, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (SqlException exception) when (exception.Number is 51170 or 51171 or 51172 or 2601 or 2627)
        {
            return exception.Number switch
            {
                51170 => StationNotOpen(),
                51171 => Unauthorized(),
                51172 => NotFound(),
                _ => Conflict(),
            };
        }

        return NoContent();
    }

    private NotFoundObjectResult StationNotOpen() => NotFound(new { code = "station_not_open_for_contributions" });
}

public sealed record StationContributionOptions(string StationNameFa, decimal Latitude, decimal Longitude,
    Dictionary<byte, string> LineColors, PlatformContributionOption[] Platforms);
public sealed record PlatformContributionOption(int Id, int RouteId, byte LineId, string LineNameFa, string LineColor, string DirectionNameFa,
    string OriginNameFa, bool TowardHigherSequence, short CarriageCount, short? DoorsPerCarriage, bool IsArrival);
public sealed record BoardingPositionContribution(int CarriageNumber, int DoorNumber,
    [Required, MinLength(1)] BoardingDestinationContribution[] Destinations);
public sealed record BoardingDestinationContribution(int? ToTrainConfigurationId, bool EscalatorIn, bool EscalatorOut, bool Stairs, bool Elevator);
public sealed record DoorAccess(int CarriageNumber, int DoorNumber, int? TargetId, bool EscalatorIn, bool EscalatorOut,
    bool Stairs, bool Elevator, bool Confirmed, string? DestinationName, bool HasDestination, int? MainId, bool IsOwner, bool CanEdit, int AcceptCount, int RejectCount, bool? MyVote);
public sealed record EntranceContribution([Required, Range(typeof(decimal), "-90", "90")] decimal? Latitude,
    [Required, Range(typeof(decimal), "-180", "180")] decimal? Longitude,
    [Range(0, int.MaxValue)] [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Number,
    bool EscalatorIn = false, bool EscalatorOut = false, bool Stairs = false, bool Elevator = false);
public sealed record PendingEntrance(int Id, int MainId, int? Number, decimal? Latitude, decimal? Longitude, bool IsOwner, bool? MyVote,
    bool? EscalatorIn, bool? EscalatorOut, bool Stairs, bool Elevator);

public sealed record PositionVote(bool Accept);
