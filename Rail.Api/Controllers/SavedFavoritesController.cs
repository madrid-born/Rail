using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.AccountPolicy)]
[Route("api/favorites")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SavedFavoritesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<FavoriteItem[]>> List(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();

        return await (from favorite in db.Favorites
                      where favorite.UserId == userId && favorite.Active == true
                      join station in db.StationRecords on favorite.ItemId equals (int?)station.Id into stations
                      from station in stations.DefaultIfEmpty()
                      orderby favorite.Id descending
                      select new FavoriteItem(favorite.Id, favorite.FavoriteType, favorite.ItemId, favorite.DetailedJson,
                          favorite.Title, favorite.DateOfCreation, station == null ? null : station.NameFa,
                          station == null ? null : station.NameEn))
            .ToArrayAsync(cancellationToken);
    }

    [HttpPut]
    public async Task<IActionResult> Save(FavoriteRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();

        var title = request.FavoriteType == FavoriteType.Navigation ? request.Title?.Trim() : null;
        switch (request.FavoriteType)
        {
            case FavoriteType.Station when request.ItemId is > 0 && request.DetailedJson is null:
                if (!await db.StationRecords.AnyAsync(station => station.Id == request.ItemId, cancellationToken))
                    return NotFound();
                break;
            case FavoriteType.Navigation when request.ItemId is null && IsTripQuery(request.DetailedJson):
                if (string.IsNullOrEmpty(title))
                    return BadRequest(new ProblemDetails { Detail = "A title is required to save a navigation favorite." });
                break;
            default:
                return BadRequest(new ProblemDetails { Detail = "Provide a station ID or a trip query string for the selected favorite type." });
        }

        // Lock the matching key range so simultaneous saves of the same item share one row.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            MERGE [app].[Favorites] WITH (HOLDLOCK) AS target
            USING (VALUES ({userId}, {(int)request.FavoriteType}, CAST({request.ItemId} AS int),
                CAST({request.DetailedJson} AS nvarchar(max)), CAST({title} AS nvarchar(120))))
                AS source ([UserId], [FavoriteType], [ItemId], [DetailedJson], [Title])
            ON target.[UserId] = source.[UserId] AND target.[FavoriteType] = source.[FavoriteType]
                AND ((source.[ItemId] IS NOT NULL AND target.[ItemId] = source.[ItemId])
                    OR (source.[ItemId] IS NULL
                        AND target.[DetailedJson] COLLATE Latin1_General_100_BIN2 = source.[DetailedJson]
                        AND DATALENGTH(target.[DetailedJson]) = DATALENGTH(source.[DetailedJson])))
            WHEN MATCHED THEN UPDATE SET [Active] = 1, [Title] = source.[Title]
            WHEN NOT MATCHED THEN INSERT ([UserId], [FavoriteType], [ItemId], [DetailedJson], [Title], [Active])
                VALUES (source.[UserId], source.[FavoriteType], source.[ItemId], source.[DetailedJson], source.[Title], 1);
            """, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();

        await db.Favorites.Where(item => item.Id == id && item.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        return NoContent();
    }

    private static bool IsTripQuery(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.StartsWith('?')
            || value.Contains('#') || value.Any(char.IsControl)) return false;
        var query = QueryHelpers.ParseQuery(value);
        return IsPoint("from") && IsPoint("to");

        bool IsPoint(string name)
        {
            if (!query.TryGetValue(name, out var values) || values.Count != 1) return false;
            return values[0]?.Split(',') is [var longitude, var latitude]
                && double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x is >= -180 and <= 180
                && double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && y is >= -90 and <= 90;
        }
    }

    public sealed record FavoriteRequest(FavoriteType FavoriteType, int? ItemId, [StringLength(4096)] string? DetailedJson,
        [StringLength(120)] string? Title);
    public sealed record FavoriteItem(int Id, FavoriteType FavoriteType, int? ItemId, string? DetailedJson,
        string? Title, DateTimeOffset? DateOfCreation, string? StationNameFa, string? StationNameEn);
}
