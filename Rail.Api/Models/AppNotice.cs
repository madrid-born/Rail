using System.Text.Json.Serialization;

namespace Rail.Api.Models;

[JsonConverter(typeof(JsonStringEnumConverter<AppNoticeKind>))]
public enum AppNoticeKind { Announcement, Offer, OptionalUpdate, MandatoryUpdate }

[JsonConverter(typeof(JsonStringEnumConverter<AppNoticeAudience>))]
public enum AppNoticeAudience { Everyone, Guests, SignedIn, SelectedUsers }

[JsonConverter(typeof(JsonStringEnumConverter<AppNoticeDisplayRule>))]
public enum AppNoticeDisplayRule { EveryLaunch, OncePerDevice, OncePerAccount }

[JsonConverter(typeof(JsonStringEnumConverter<AppPlatform>))]
public enum AppPlatform { Android, Windows, Ios, MacCatalyst }

[JsonConverter(typeof(JsonStringEnumConverter<AppNoticeStatus>))]
public enum AppNoticeStatus { Disabled, Scheduled, Active, Expired, Archived }

public sealed class AppNotice
{
    public Guid Id { get; set; }
    public Guid Revision { get; set; }
    public AppNoticeKind Kind { get; set; }
    public AppNoticeAudience Audience { get; set; }
    public AppNoticeDisplayRule? DisplayRule { get; set; }
    public AppPlatform? Platform { get; set; }
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string? ActionLabel { get; set; }
    public string? ActionUrl { get; set; }
    public string? TargetVersion { get; set; }
    public string? MinimumSupportedVersion { get; set; }
    public int Priority { get; set; }
    public bool Enabled { get; set; }
    public DateTimeOffset? StartsAtUtc { get; set; }
    public DateTimeOffset? EndsAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset? ArchivedAtUtc { get; set; }
    public ICollection<AppNoticeRecipient> Recipients { get; set; } = [];
    public ICollection<AppNoticeDismissal> Dismissals { get; set; } = [];
}

public sealed class AppNoticeRecipient
{
    public Guid NoticeId { get; set; }
    public string UserId { get; set; } = null!;
}

public sealed class AppNoticeDismissal
{
    public Guid NoticeId { get; set; }
    public string UserId { get; set; } = null!;
    public DateTimeOffset DismissedAtUtc { get; set; }
}
