using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.DashboardPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/dashboard/notices")]
public sealed class DashboardController(AppDbContext db, UserManager<ApplicationUser> users, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardNoticePage>> List([FromQuery] DashboardNoticeQuery query,
        CancellationToken cancellationToken)
    {
        var rows = db.AppNotices.AsNoTracking().Select(AppNotices.WithStatusAt(clock.GetUtcNow()));
        if (query.Status is { } status)
            rows = rows.Where(row => row.Status == status);
        if (query.Kind is { } kind)
            rows = rows.Where(row => row.Notice.Kind == kind);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            rows = rows.Where(row => row.Notice.Title.Contains(search) || row.Notice.Message.Contains(search));
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows.OrderByDescending(row => row.Notice.CreatedAtUtc).ThenBy(row => row.Notice.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(row => new DashboardNoticeSummary(row.Notice.Id, row.Notice.Revision, row.Notice.Kind,
                row.Notice.Title, row.Notice.Audience, row.Notice.Platform, row.Status, row.Notice.Priority,
                row.Notice.StartsAtUtc, row.Notice.EndsAtUtc, row.Notice.CreatedAtUtc, row.Notice.UpdatedAtUtc,
                row.Notice.Recipients.Count, row.Notice.Dismissals.Count))
            .ToArrayAsync(cancellationToken);
        return new DashboardNoticePage(query.Page, query.PageSize, total, items);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<DashboardNoticeDetails>> GetNotice(Guid id, CancellationToken cancellationToken)
    {
        var result = await db.AppNotices.AsNoTracking().Where(n => n.Id == id)
            .Select(AppNotices.WithStatusAt(clock.GetUtcNow()))
            .Select(row => new DashboardNoticeDetails(row.Notice.Id, row.Notice.Revision, row.Notice.Kind,
                row.Notice.Audience, row.Notice.DisplayRule, row.Notice.Platform, row.Notice.Title, row.Notice.Message,
                row.Notice.ActionLabel, row.Notice.ActionUrl, row.Notice.TargetVersion, row.Notice.MinimumSupportedVersion,
                row.Notice.Priority, row.Notice.Enabled, row.Status, row.Notice.StartsAtUtc, row.Notice.EndsAtUtc,
                row.Notice.CreatedAtUtc, row.Notice.UpdatedAtUtc, row.Notice.ArchivedAtUtc,
                row.Notice.Recipients.OrderBy(r => r.UserId).Select(r => r.UserId).ToArray(), row.Notice.Dismissals.Count))
            .SingleOrDefaultAsync(cancellationToken);

        return result is null ? NotFound() : result;
    }

    [HttpGet("summary")]
    public async Task<Dictionary<AppNoticeStatus, int>> Summary(CancellationToken cancellationToken)
    {
        var counts = await db.AppNotices.AsNoTracking().Select(AppNotices.WithStatusAt(clock.GetUtcNow()))
            .GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status, group => group.Count, cancellationToken);
        return Enum.GetValues<AppNoticeStatus>().ToDictionary(status => status, status => counts.GetValueOrDefault(status));
    }

    [Authorize(Policy = AppNotices.AdminPolicy)]
    [HttpGet("recipients")]
    public async Task<ActionResult<NoticeRecipientOption[]>> SearchRecipients(
        [FromQuery, Required, StringLength(256, MinimumLength = 3)] string search, CancellationToken cancellationToken)
    {
        search = search.Trim();
        if (search.Length < 3)
        {
            ModelState.AddModelError(nameof(search), "Enter at least three characters.");
            return ValidationProblem(ModelState);
        }

        var emailPrefix = users.NormalizeEmail(search);
        return await db.Users.AsNoTracking()
            .Where(u => u.Id == search || (u.NormalizedEmail != null && u.NormalizedEmail.StartsWith(emailPrefix!)))
            .OrderBy(u => u.NormalizedEmail).ThenBy(u => u.Id).Take(25)
            .Select(u => new NoticeRecipientOption(u.Id, u.Email))
            .ToArrayAsync(cancellationToken);
    }
}

public sealed class DashboardNoticeQuery
{
    [EnumDataType(typeof(AppNoticeStatus))] public AppNoticeStatus? Status { get; init; }
    [EnumDataType(typeof(AppNoticeKind))] public AppNoticeKind? Kind { get; init; }
    [StringLength(160)] public string? Search { get; init; }
    [Range(1, 1000000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 25;
}

public sealed record DashboardNoticePage(int Page, int PageSize, int Total, DashboardNoticeSummary[] Items);
public sealed record NoticeRecipientOption(string Id, string? Email);

public sealed record DashboardNoticeSummary(Guid Id, Guid Revision, AppNoticeKind Kind, string Title,
    AppNoticeAudience Audience, AppPlatform? Platform, AppNoticeStatus Status, int Priority,
    DateTimeOffset? StartsAtUtc, DateTimeOffset? EndsAtUtc, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    int RecipientCount, int AccountDismissalCount);

public sealed record DashboardNoticeDetails(Guid Id, Guid Revision, AppNoticeKind Kind, AppNoticeAudience Audience,
    AppNoticeDisplayRule? DisplayRule, AppPlatform? Platform, string Title, string Message, string? ActionLabel,
    string? ActionUrl, string? TargetVersion, string? MinimumSupportedVersion, int Priority, bool Enabled,
    AppNoticeStatus Status, DateTimeOffset? StartsAtUtc, DateTimeOffset? EndsAtUtc, DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc, DateTimeOffset? ArchivedAtUtc, string[] TargetUserIds, int AccountDismissalCount);
