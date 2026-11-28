using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;

namespace Rail.Api.Services;

public sealed class AppNotices(AppDbContext db)
{
    public const string AdminRole = "Admin";
    public const string DashboardRole = "Dashboard";
    public const string AdminPolicy = "ManageAppNotices";
    public const string DashboardPolicy = "ReadAppNotices";
    public const string AccountPolicy = "AppNoticeAccount";

    public IQueryable<AppNotice> Eligible(AppPlatform platform, string? userId, DateTimeOffset now)
    {
        var active = db.AppNotices.AsNoTracking().Where(n => n.Enabled && n.ArchivedAtUtc == null &&
            (n.StartsAtUtc == null || n.StartsAtUtc <= now) && (n.EndsAtUtc == null || n.EndsAtUtc > now) &&
            (n.Platform == null || n.Platform == platform));

        return userId is null
            ? active.Where(n => n.Audience == AppNoticeAudience.Everyone || n.Audience == AppNoticeAudience.Guests)
            : active.Where(n => n.Audience == AppNoticeAudience.Everyone || n.Audience == AppNoticeAudience.SignedIn ||
                (n.Audience == AppNoticeAudience.SelectedUsers && n.Recipients.Any(r => r.UserId == userId)));
    }

    public async Task<AppNoticesResponse> GetAsync(AppPlatform platform, Version version, string? userId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var eligible = await Eligible(platform, userId, now)
            .Where(n => n.DisplayRule != AppNoticeDisplayRule.OncePerAccount ||
                !n.Dismissals.Any(d => d.UserId == userId))
            .OrderByDescending(n => n.Priority).ThenByDescending(n => n.CreatedAtUtc).ThenBy(n => n.Id)
            .Select(n => new AppNoticeInfo(n.Id, n.Kind, n.Title, n.Message, n.DisplayRule,
                n.ActionLabel, n.ActionUrl, n.TargetVersion, n.MinimumSupportedVersion))
            .ToArrayAsync(cancellationToken);

        // Overlapping mandatory releases must enforce the strictest supported version.
        var required = eligible.Where(n => n.Kind == AppNoticeKind.MandatoryUpdate)
            .Select(n => new { Notice = n, Minimum = Version.Parse(n.MinimumSupportedVersion!) })
            .Where(n => version < n.Minimum)
            .OrderByDescending(n => n.Minimum).ThenByDescending(n => Version.Parse(n.Notice.TargetVersion!))
            .Select(n => n.Notice).FirstOrDefault();

        if (required is not null)
            return new AppNoticesResponse(required, []);

        var optional = eligible.Where(n => n.Kind == AppNoticeKind.OptionalUpdate)
            .Select(n => new { Notice = n, Target = Version.Parse(n.TargetVersion!) })
            .Where(n => version < n.Target).MaxBy(n => n.Target)?.Notice;
        var notices = eligible.Where(n => n.Kind is AppNoticeKind.Announcement or AppNoticeKind.Offer || n == optional);
        return new AppNoticesResponse(null, notices.ToArray());
    }

    public static Expression<Func<AppNotice, NoticeWithStatus>> WithStatusAt(DateTimeOffset now) =>
        n => new NoticeWithStatus
        {
            Notice = n,
            Status = n.ArchivedAtUtc != null ? AppNoticeStatus.Archived :
                !n.Enabled ? AppNoticeStatus.Disabled :
                n.EndsAtUtc <= now ? AppNoticeStatus.Expired :
                n.StartsAtUtc > now ? AppNoticeStatus.Scheduled : AppNoticeStatus.Active
        };

    public sealed class NoticeWithStatus
    {
        public AppNotice Notice { get; init; } = null!;
        public AppNoticeStatus Status { get; init; }
    }
}

public sealed record AppNoticesResponse(AppNoticeInfo? RequiredUpdate, AppNoticeInfo[] Notices);
public sealed record AppNoticeInfo(Guid Id, AppNoticeKind Kind, string Title, string Message,
    AppNoticeDisplayRule? DisplayRule, string? ActionLabel, string? ActionUrl,
    string? TargetVersion, string? MinimumSupportedVersion);
