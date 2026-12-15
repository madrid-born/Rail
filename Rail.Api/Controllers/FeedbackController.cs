using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/feedback")]
public sealed class FeedbackController(AppDbContext db, UserManager<ApplicationUser> users, TimeProvider clock)
    : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("FeedbackSubmit")]
    [RequestSizeLimit(98_304)]
    [HttpPost]
    public async Task<ActionResult<FeedbackReceipt>> Submit(SubmitFeedback request, CancellationToken cancellationToken)
    {
        string? reporterId = null;
        if (Request.Headers.ContainsKey("Authorization"))
        {
            var authentication = await HttpContext.AuthenticateAsync(IdentityConstants.BearerScheme);
            if (authentication.Principal is null || await users.GetUserAsync(authentication.Principal) is not { } account)
                return Unauthorized();
            reporterId = account.Id;
        }

        var description = request.Description.Trim();
        if (request.Id == Guid.Empty || !FeedbackData.ValidCategory(request.Kind, request.Area) ||
            description.Length == 0 || !FeedbackData.ValidContext(request.Context) ||
            (request.Context.ContainsKey("tripReplay") && (request.Kind != "information" || request.Area != "trip")) ||
            (reporterId is null && (request.GuestCode is null || request.GuestCode == Guid.Empty)))
            return BadRequest();

        var guestHash = reporterId is null ? FeedbackData.HashCode(request.GuestCode!.Value) : null;
        var existing = await db.FeedbackReports.AsNoTracking().SingleOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
        if (existing is not null) return Receipt(existing, reporterId, guestHash);

        var report = new FeedbackReport
        {
            Id = request.Id,
            ReporterId = reporterId,
            GuestCodeHash = guestHash,
            GuestEmail = reporterId is null ? request.GuestEmail?.Trim() : null,
            Kind = request.Kind,
            Area = request.Area,
            Description = description,
            ContextJson = JsonSerializer.Serialize(request.Context, FeedbackData.JsonOptions),
            CreatedAtUtc = clock.GetUtcNow()
        };
        db.FeedbackReports.Add(report);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (FeedbackData.IsDuplicate(error))
        {
            existing = await db.FeedbackReports.AsNoTracking().SingleAsync(r => r.Id == request.Id, cancellationToken);
            return Receipt(existing, reporterId, guestHash);
        }
        return StatusCode(201, new FeedbackReceipt(report.Id));
    }

    [Authorize(Policy = AppNotices.AccountPolicy)]
    [HttpGet("mine")]
    public async Task<FeedbackPage<FeedbackSummary>> Mine([Range(0, 100000)] int offset, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        var query = db.FeedbackReports.Where(r => r.ReporterId == userId && r.ReporterId != null);
        return await FeedbackData.Page(query, offset, cancellationToken);
    }

    [Authorize(Policy = AppNotices.AccountPolicy)]
    [HttpGet("mine/{id:guid}")]
    public async Task<ActionResult<FeedbackDetails>> MineDetails(Guid id, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        var report = await db.FeedbackReports.AsNoTracking().Include(r => r.Replies)
            .SingleOrDefaultAsync(r => r.Id == id && r.ReporterId == userId && r.ReporterId != null, cancellationToken);
        return report is null ? NotFound() : FeedbackData.Details(report);
    }

    [AllowAnonymous]
    [EnableRateLimiting("FeedbackLookup")]
    [RequestSizeLimit(2048)]
    [HttpPost("guest")]
    public async Task<ActionResult<FeedbackDetails>> Guest(GuestFeedbackLookup lookup, CancellationToken cancellationToken)
    {
        var hash = FeedbackData.HashCode(lookup.Code);
        var report = await db.FeedbackReports.AsNoTracking().Include(r => r.Replies)
            .SingleOrDefaultAsync(r => r.Id == lookup.Id && r.GuestCodeHash == hash, cancellationToken);
        return report is null ? NotFound() : FeedbackData.Details(report);
    }

    private ActionResult<FeedbackReceipt> Receipt(FeedbackReport report, string? reporterId, string? guestHash)
    {
        if (reporterId is not null ? report.ReporterId == reporterId : report.GuestCodeHash == guestHash)
            return new FeedbackReceipt(report.Id);
        return Conflict();
    }
}

public sealed record SubmitFeedback(Guid Id, Guid? GuestCode,
    [EmailAddress, StringLength(254)] string? GuestEmail,
    [Required, StringLength(20)] string Kind,
    [StringLength(30)] string? Area,
    [Required, StringLength(4000)] string Description,
    [Required] Dictionary<string, string> Context);

public sealed record GuestFeedbackLookup(Guid Id, Guid Code);
public sealed record FeedbackReceipt(Guid Id);
public sealed record FeedbackPage<T>(T[] Items, bool HasMore);
public sealed record FeedbackSummary(Guid Id, string Kind, string? Area, string Preview,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc, int ReplyCount);
public sealed record FeedbackDetails(Guid Id, string Kind, string? Area, string Description,
    Dictionary<string, string> Context, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc, FeedbackMessage[] Replies);
public sealed record FeedbackMessage(string Message, DateTimeOffset CreatedAtUtc);

internal static class FeedbackData
{
    public const int PageSize = 25;
    private static readonly HashSet<string> InformationAreas =
        ["station", "network", "timetable", "trip", "map", "notice", "fare", "other"];
    private static readonly HashSet<string> FeatureAreas =
        ["map", "station", "trip", "saved", "account", "settings", "notice", "contributions", "admin", "other"];
    private static readonly HashSet<string> ContextFields =
        ["screen", "platform", "station", "stationId", "line", "lineId", "routeId", "branch", "direction",
            "detail", "carriageDoor", "dateTime", "tripId", "from", "to", "via", "access", "exit", "timeMode",
            "leg", "query", "place", "pin", "noticeId", "shownFare", "expectedFare", "version", "featureIds"];
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool ValidCategory(string kind, string? area) => kind switch
    {
        "information" => area is not null && InformationAreas.Contains(area),
        "bug" or "suggestion" => area is null || FeatureAreas.Contains(area),
        _ => false
    };

    public static bool ValidContext(Dictionary<string, string> context) => context.Count <= 18 &&
        context.All(field => field.Key == "tripReplay"
            ? field.Value is { Length: <= 1600 } && field.Value.StartsWith("/trip/new?", StringComparison.Ordinal)
            : ContextFields.Contains(field.Key) && field.Value is { Length: > 0 and <= 400 });

    public static string HashCode(Guid code) => Convert.ToHexString(SHA256.HashData(code.ToByteArray()));
    public static bool IsDuplicate(DbUpdateException error) => error.InnerException is SqlException { Number: 2601 or 2627 };

    public static async Task<FeedbackPage<FeedbackSummary>> Page(IQueryable<FeedbackReport> query, int offset,
        CancellationToken cancellationToken)
    {
        var rows = await query.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
            .Skip(offset).Take(PageSize + 1)
            .Select(r => new FeedbackSummary(r.Id, r.Kind, r.Area,
                r.Description.Length > 120 ? r.Description.Substring(0, 120) : r.Description,
                r.CreatedAtUtc, r.ReadAtUtc, r.Replies.Count))
            .ToArrayAsync(cancellationToken);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public static FeedbackDetails Details(FeedbackReport report) => new(report.Id, report.Kind, report.Area,
        report.Description, JsonSerializer.Deserialize<Dictionary<string, string>>(report.ContextJson, JsonOptions)!,
        report.CreatedAtUtc, report.ReadAtUtc, report.Replies.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id)
            .Select(r => new FeedbackMessage(r.Message, r.CreatedAtUtc)).ToArray());
}
