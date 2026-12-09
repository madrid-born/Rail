using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.AdminPolicy)]
[Route("api/admin/contributions")]
public sealed class AdminContributionsController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("tickets")]
    public Task<ReviewTicket[]> Tickets(CancellationToken cancellationToken) => db.Database.SqlQueryRaw<ReviewTicket>("""
        WITH pending AS (
            SELECT m.Id AS MainId, e.StationId, CAST(NULL AS int) AS ConfigurationId,
                TRY_CONVERT(int,e.Code) AS EntranceNumber, CAST(NULL AS int) AS CarriageNumber, CAST(NULL AS int) AS DoorNumber,
                m.IdentityUserId
            FROM COLLABORATION.__Main__ m JOIN COLLABORATION.StationEntrances e ON e.Id=m.IdInTable
            WHERE m.TableName=N'StationEntrances' AND m.IsRejected IS NULL
            UNION ALL
            SELECT m.Id, p.StationId, p.TrainConfigurationId, NULL, p.CarriageNumber, p.DoorNumber, m.IdentityUserId
            FROM COLLABORATION.__Main__ m JOIN COLLABORATION.BoardingPositionDestinations d ON d.Id=m.IdInTable
            JOIN COLLABORATION.BoardingPositions p ON p.Id=d.BoardingPositionId
            WHERE m.TableName=N'BoardingPositionDestinations' AND m.IsRejected IS NULL
        )
        SELECT pending.MainId, pending.StationId, s.NameFa AS StationName, pending.ConfigurationId,
            pending.EntranceNumber, pending.CarriageNumber, pending.DoorNumber, votes.VoteCount,
            COALESCE(NULLIF(author.DisplayName,N''), u.UserName) AS SubmitterName
        FROM pending JOIN Metro.Stations s ON s.Id=pending.StationId
        LEFT JOIN [Identity].AspNetUsers u ON u.Id=pending.IdentityUserId
        OUTER APPLY (SELECT TOP (1) c.ClaimValue AS DisplayName FROM [Identity].AspNetUserClaims c
            WHERE c.UserId=u.Id AND c.ClaimType=N'rail:display-name' ORDER BY c.Id DESC) author
        CROSS APPLY (SELECT COUNT(*) AS VoteCount FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=pending.MainId) votes
        ORDER BY votes.VoteCount DESC, pending.MainId
        """).ToArrayAsync(cancellationToken);

    [HttpGet]
    public Task<ReviewStation[]> Stations(CancellationToken cancellationToken) => db.Database.SqlQueryRaw<ReviewStation>("""
        WITH pending AS (
            SELECT e.StationId, 1 AS Entrances, 0 AS Platforms
            FROM COLLABORATION.__Main__ m JOIN COLLABORATION.StationEntrances e ON e.Id = m.IdInTable
            WHERE m.TableName = N'StationEntrances' AND m.IsRejected IS NULL
            UNION ALL
            SELECT p.StationId, 0, 1
            FROM COLLABORATION.__Main__ m JOIN COLLABORATION.BoardingPositionDestinations d ON d.Id = m.IdInTable
            JOIN COLLABORATION.BoardingPositions p ON p.Id = d.BoardingPositionId
            WHERE m.TableName = N'BoardingPositionDestinations' AND m.IsRejected IS NULL
        )
        SELECT s.Id, s.NameFa, s.Latitude, s.Longitude, SUM(pending.Entrances) AS EntranceCount, SUM(pending.Platforms) AS PlatformCount
        FROM pending JOIN Metro.Stations s ON s.Id = pending.StationId
        GROUP BY s.Id, s.NameFa, s.Latitude, s.Longitude ORDER BY s.NameFa, s.Id
        """).ToArrayAsync(cancellationToken);

    [HttpGet("stations/{stationId:int}/entrances")]
    public Task<ReviewEntrance[]> Entrances(int stationId, CancellationToken cancellationToken) => db.Database.SqlQuery<ReviewEntrance>($"""
        SELECT m.Id AS MainId, e.Code, e.Latitude, e.Longitude, e.EscalatorUp, e.EscalatorDown, e.Elavator, e.Stairs,
            COALESCE(NULLIF(author.DisplayName,N''), u.UserName) AS SubmitterName,
            (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=1) AS AcceptCount,
            (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=0) AS RejectCount
        FROM COLLABORATION.__Main__ m JOIN COLLABORATION.StationEntrances e ON e.Id=m.IdInTable
        LEFT JOIN [Identity].AspNetUsers u ON u.Id=m.IdentityUserId
        OUTER APPLY (SELECT TOP (1) c.ClaimValue AS DisplayName FROM [Identity].AspNetUserClaims c
            WHERE c.UserId=u.Id AND c.ClaimType=N'rail:display-name' ORDER BY c.Id DESC) author
        WHERE m.TableName=N'StationEntrances' AND m.IsRejected IS NULL AND e.StationId={stationId}
        ORDER BY m.Id
        """).ToArrayAsync(cancellationToken);

    [HttpGet("stations/{stationId:int}/platforms")]
    public Task<ReviewPlatform[]> Platforms(int stationId, CancellationToken cancellationToken) => db.Database.SqlQuery<ReviewPlatform>($"""
        SELECT m.Id AS MainId, c.Id AS ConfigurationId, c.RouteId, l.Id AS LineId, l.NameFa AS LineNameFa, l.Color AS LineColor,
            terminal.NameFa AS DirectionNameFa, COALESCE(origin.NameFa, terminal.NameFa) AS OriginNameFa,
            c.CarriageCount, c.DoorsPerCarriage, p.CarriageNumber, p.DoorNumber,
            direction.TowardHigherSequence, d.ToRouteTrainConfigurationId AS TargetId, destination.NameFa AS DestinationName,
            targetLine.Color AS TargetLineColor,
            COALESCE(d.EscalatorIn, CAST(0 AS bit)) AS EscalatorIn, COALESCE(d.EscalatorOut, CAST(0 AS bit)) AS EscalatorOut,
            d.Elavator AS Elevator, d.Stairs,
            COALESCE(NULLIF(author.DisplayName,N''), u.UserName) AS SubmitterName,
            (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=1) AS AcceptCount,
            (SELECT COUNT(*) FROM COLLABORATION.__UserAcceptance__ v WHERE v.MainId=m.Id AND v.Accept=0) AS RejectCount
        FROM COLLABORATION.__Main__ m JOIN COLLABORATION.BoardingPositionDestinations d ON d.Id=m.IdInTable
        LEFT JOIN [Identity].AspNetUsers u ON u.Id=m.IdentityUserId
        OUTER APPLY (SELECT TOP (1) c.ClaimValue AS DisplayName FROM [Identity].AspNetUserClaims c
            WHERE c.UserId=u.Id AND c.ClaimType=N'rail:display-name' ORDER BY c.Id DESC) author
        JOIN COLLABORATION.BoardingPositions p ON p.Id=d.BoardingPositionId
        JOIN Metro.RouteTrainConfigurations c ON c.Id=p.TrainConfigurationId
        JOIN Metro.Routes r ON r.Id=c.RouteId JOIN Metro.Lines l ON l.Id=r.LineId
        JOIN Metro.Stations terminal ON terminal.Id=c.DirectionStationId
        LEFT JOIN Metro.RouteTrainConfigurations target ON target.Id=d.ToRouteTrainConfigurationId
        LEFT JOIN Metro.Stations destination ON destination.Id=target.DirectionStationId
        LEFT JOIN Metro.Routes targetRoute ON targetRoute.Id=target.RouteId
        LEFT JOIN Metro.Lines targetLine ON targetLine.Id=targetRoute.LineId
        OUTER APPLY (SELECT MIN(Sequence) AS FirstSequence FROM Metro.RouteStops WHERE RouteId=c.RouteId AND IsOperational=1) firstStop
        OUTER APPLY (SELECT MIN(Sequence) AS Sequence FROM Metro.RouteStops WHERE RouteId=c.RouteId AND StationId=c.DirectionStationId) endpoint
        CROSS APPLY (SELECT CAST(CASE WHEN endpoint.Sequence > firstStop.FirstSequence THEN 1 ELSE 0 END AS bit) AS TowardHigherSequence) direction
        OUTER APPLY (
            SELECT TOP (1) s.NameFa FROM Metro.RouteStops rs JOIN Metro.Stations s ON s.Id=rs.StationId
            WHERE rs.RouteId=c.RouteId AND rs.IsOperational=1
            ORDER BY CASE WHEN direction.TowardHigherSequence=1 THEN rs.Sequence ELSE -rs.Sequence END
        ) origin
        WHERE m.TableName=N'BoardingPositionDestinations' AND m.IsRejected IS NULL AND p.StationId={stationId}
        ORDER BY l.Id, c.Id, p.CarriageNumber, p.DoorNumber, m.Id
        """).ToArrayAsync(cancellationToken);

    [HttpPut("{mainId:int}/decision")]
    public async Task<IActionResult> Decide(int mainId, ReviewDecision decision, CancellationToken cancellationToken)
    {
        if (decision.Accept is not { } accept) return BadRequest();
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync<IActionResult>(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                var acceptedAt = clock.GetUtcNow().UtcDateTime;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @table nvarchar(128), @sourceId int, @previous bit;
                    SELECT @table=TableName, @sourceId=IdInTable, @previous=IsRejected
                    FROM COLLABORATION.__Main__ WITH (UPDLOCK,HOLDLOCK) WHERE Id={mainId};
                    IF @table IS NULL OR @table NOT IN (N'StationEntrances', N'BoardingPositionDestinations')
                        THROW 51200, 'Review item not found.', 1;

                    IF @previous IS NOT NULL
                    BEGIN
                        IF @previous = 1 - CONVERT(int, {accept}) RETURN;
                        THROW 51201, 'Review item already decided.', 1;
                    END;

                    IF {accept} = 0
                    BEGIN
                        UPDATE COLLABORATION.__Main__ SET IsRejected=1 WHERE Id={mainId};
                        RETURN;
                    END;

                    IF @table=N'StationEntrances'
                    BEGIN
                        IF NOT EXISTS (SELECT 1 FROM COLLABORATION.StationEntrances WHERE Id=@sourceId)
                            THROW 51200, 'Entrance not found.', 1;
                        IF EXISTS (
                            SELECT 1 FROM COLLABORATION.StationEntrances e
                            JOIN Metro.StationEntrances published WITH (UPDLOCK,HOLDLOCK)
                                ON published.StationId=e.StationId AND published.Code=e.Code
                            WHERE e.Id=@sourceId AND EXISTS (
                                SELECT e.Latitude,e.Longitude,e.EscalatorUp,e.EscalatorDown,e.Elavator,e.Stairs
                                EXCEPT SELECT published.Latitude,published.Longitude,published.EscalatorUp,published.EscalatorDown,published.Elavator,published.Stairs))
                            THROW 51201, 'Conflicting confirmed entrance.', 1;

                        INSERT INTO Metro.StationEntrances (Code,Latitude,Longitude,EscalatorUp,EscalatorDown,StationId,Elavator,Stairs)
                        SELECT e.Code,e.Latitude,e.Longitude,e.EscalatorUp,e.EscalatorDown,e.StationId,e.Elavator,e.Stairs
                        FROM COLLABORATION.StationEntrances e WHERE e.Id=@sourceId AND NOT EXISTS (
                            SELECT 1 FROM Metro.StationEntrances published WITH (UPDLOCK,HOLDLOCK)
                            WHERE published.StationId=e.StationId AND published.Code=e.Code);
                    END
                    ELSE
                    BEGIN
                        DECLARE @positionId int, @stationId int, @configurationId int, @carriage int, @door int, @publishedId int;
                        SELECT @positionId=p.Id, @stationId=p.StationId, @configurationId=p.TrainConfigurationId,
                            @carriage=p.CarriageNumber, @door=p.DoorNumber
                        FROM COLLABORATION.BoardingPositionDestinations d JOIN COLLABORATION.BoardingPositions p ON p.Id=d.BoardingPositionId
                        WHERE d.Id=@sourceId;
                        IF @positionId IS NULL THROW 51200, 'Boarding destination not found.', 1;

                        SELECT @publishedId=Id FROM Metro.BoardingPositions WITH (UPDLOCK,HOLDLOCK)
                        WHERE StationId=@stationId AND TrainConfigurationId=@configurationId AND CarriageNumber=@carriage AND DoorNumber=@door;
                        IF @publishedId IS NULL
                        BEGIN
                            INSERT INTO Metro.BoardingPositions (StationId,TrainConfigurationId,CarriageNumber,DoorNumber)
                            VALUES (@stationId,@configurationId,@carriage,@door);
                            SET @publishedId=CONVERT(int,SCOPE_IDENTITY());
                        END;

                        IF EXISTS (
                            SELECT 1 FROM COLLABORATION.BoardingPositionDestinations d
                            JOIN Metro.BoardingPositionDestinations published WITH (UPDLOCK,HOLDLOCK) ON published.BoardingPositionId=@publishedId
                                AND (published.ToRouteTrainConfigurationId=d.ToRouteTrainConfigurationId
                                    OR (published.ToRouteTrainConfigurationId IS NULL AND d.ToRouteTrainConfigurationId IS NULL))
                            WHERE d.Id=@sourceId AND EXISTS (
                                SELECT d.EscalatorIn,d.EscalatorOut,d.Elavator,d.Stairs
                                EXCEPT SELECT published.EscalatorIn,published.EscalatorOut,published.Elavator,published.Stairs))
                            THROW 51201, 'Conflicting confirmed boarding destination.', 1;

                        INSERT INTO Metro.BoardingPositionDestinations (BoardingPositionId,ToRouteTrainConfigurationId,EscalatorIn,EscalatorOut,Elavator,Stairs)
                        SELECT @publishedId,d.ToRouteTrainConfigurationId,d.EscalatorIn,d.EscalatorOut,d.Elavator,d.Stairs
                        FROM COLLABORATION.BoardingPositionDestinations d WHERE d.Id=@sourceId AND NOT EXISTS (
                            SELECT 1 FROM Metro.BoardingPositionDestinations published WITH (UPDLOCK,HOLDLOCK)
                            WHERE published.BoardingPositionId=@publishedId AND (published.ToRouteTrainConfigurationId=d.ToRouteTrainConfigurationId
                                OR (published.ToRouteTrainConfigurationId IS NULL AND d.ToRouteTrainConfigurationId IS NULL)));

                        UPDATE COLLABORATION.__Main__ SET IsRejected=0, AcceptanceDateTime={acceptedAt}
                        WHERE TableName=N'BoardingPositions' AND IdInTable=@positionId AND IsRejected IS NULL;
                    END;

                    UPDATE COLLABORATION.__Main__ SET IsRejected=0, AcceptanceDateTime={acceptedAt} WHERE Id={mainId};
                    """, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return NoContent();
            });
        }
        catch (SqlException exception) when (exception.Number is 51200 or 51201 or 2601 or 2627)
        {
            return exception.Number == 51200 ? NotFound() : Conflict();
        }
    }
}

public sealed record ReviewStation(int Id, string NameFa, decimal Latitude, decimal Longitude, int EntranceCount, int PlatformCount);
public sealed record ReviewTicket(int MainId, int StationId, string StationName, int? ConfigurationId,
    int? EntranceNumber, int? CarriageNumber, int? DoorNumber, int VoteCount, string? SubmitterName);
public sealed record ReviewEntrance(int MainId, string Code, decimal? Latitude, decimal? Longitude, bool? EscalatorUp,
    bool? EscalatorDown, bool Elavator, bool Stairs, int AcceptCount, int RejectCount, string? SubmitterName);
public sealed record ReviewPlatform(int MainId, int ConfigurationId, int RouteId, byte LineId, string LineNameFa, string LineColor,
    string DirectionNameFa, string OriginNameFa, short CarriageCount, short? DoorsPerCarriage, int CarriageNumber, int DoorNumber,
    bool TowardHigherSequence, int? TargetId, string? DestinationName, string? TargetLineColor, bool EscalatorIn, bool EscalatorOut,
    bool Elevator, bool Stairs, int AcceptCount, int RejectCount, string? SubmitterName);
public sealed record ReviewDecision([Required] bool? Accept);
