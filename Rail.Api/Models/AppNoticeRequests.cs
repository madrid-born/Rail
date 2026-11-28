using System.ComponentModel.DataAnnotations;

namespace Rail.Api.Models;

public sealed class SaveAppNoticeRequest : IValidatableObject
{
    [Required, EnumDataType(typeof(AppNoticeKind))]
    public AppNoticeKind? Kind { get; init; }

    [Required, EnumDataType(typeof(AppNoticeAudience))]
    public AppNoticeAudience? Audience { get; init; }

    [EnumDataType(typeof(AppNoticeDisplayRule))]
    public AppNoticeDisplayRule? DisplayRule { get; init; }

    [EnumDataType(typeof(AppPlatform))]
    public AppPlatform? Platform { get; init; }

    [Required, StringLength(160)] public string Title { get; init; } = "";
    [Required, StringLength(4000)] public string Message { get; init; } = "";
    [StringLength(80)] public string? ActionLabel { get; init; }
    [StringLength(2048)] public string? ActionUrl { get; init; }
    [StringLength(43)] public string? TargetVersion { get; init; }
    [StringLength(43)] public string? MinimumSupportedVersion { get; init; }
    [Required, MaxLength(500)] public string[] TargetUserIds { get; init; } = [];
    public int Priority { get; init; }
    public bool Enabled { get; init; }
    public DateTimeOffset? StartsAtUtc { get; init; }
    public DateTimeOffset? EndsAtUtc { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartsAtUtc >= EndsAtUtc)
            yield return new ValidationResult("The end must follow the start.", [nameof(EndsAtUtc)]);

        if (TargetUserIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 450))
            yield return new ValidationResult("Supply valid account IDs.", [nameof(TargetUserIds)]);

        if ((Audience == AppNoticeAudience.SelectedUsers) != (TargetUserIds.Length > 0))
            yield return new ValidationResult("Supply account IDs only for the SelectedUsers audience, which needs at least one.",
                [nameof(TargetUserIds)]);

        if (ActionUrl is not null && (!Uri.TryCreate(ActionUrl.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)))
            yield return new ValidationResult("Supply an absolute HTTPS URL.", [nameof(ActionUrl)]);

        var isUpdate = Kind is AppNoticeKind.OptionalUpdate or AppNoticeKind.MandatoryUpdate;
        if (!isUpdate)
        {
            if (DisplayRule is null)
                yield return new ValidationResult("Choose a display rule.", [nameof(DisplayRule)]);
            if (DisplayRule == AppNoticeDisplayRule.OncePerAccount && Audience is not
                (AppNoticeAudience.SignedIn or AppNoticeAudience.SelectedUsers))
                yield return new ValidationResult("OncePerAccount requires a signed-in audience.", [nameof(DisplayRule)]);
            if (ActionUrl is null && !string.IsNullOrWhiteSpace(ActionLabel))
                yield return new ValidationResult("Supply a URL for the action label.", [nameof(ActionUrl)]);
            if (ActionUrl is not null && string.IsNullOrWhiteSpace(ActionLabel))
                yield return new ValidationResult("Supply a label for the action URL.", [nameof(ActionLabel)]);
            if (TargetVersion is not null || MinimumSupportedVersion is not null)
                yield return new ValidationResult("Update versions apply to update notices.",
                    [nameof(TargetVersion), nameof(MinimumSupportedVersion)]);
            yield break;
        }

        if (Audience != AppNoticeAudience.Everyone)
            yield return new ValidationResult("Updates must be available to guests and signed-in users.", [nameof(Audience)]);
        if (Platform is null)
            yield return new ValidationResult("Choose a platform for the update.", [nameof(Platform)]);
        if (DisplayRule is not null)
            yield return new ValidationResult("The update kind determines its display behavior.", [nameof(DisplayRule)]);
        if (string.IsNullOrWhiteSpace(ActionUrl))
            yield return new ValidationResult("Supply an HTTPS update URL.", [nameof(ActionUrl)]);

        var validTarget = AppVersion.TryParse(TargetVersion, out var target);
        if (!validTarget)
            yield return new ValidationResult(AppVersion.ValidationMessage, [nameof(TargetVersion)]);

        if (Kind == AppNoticeKind.MandatoryUpdate)
        {
            if (!AppVersion.TryParse(MinimumSupportedVersion, out var minimum))
                yield return new ValidationResult(AppVersion.ValidationMessage, [nameof(MinimumSupportedVersion)]);
            else if (validTarget && minimum > target)
                yield return new ValidationResult("The minimum version must be at most the target version.",
                    [nameof(MinimumSupportedVersion)]);
        }
        else if (MinimumSupportedVersion is not null)
        {
            yield return new ValidationResult("A minimum supported version applies to mandatory updates.",
                [nameof(MinimumSupportedVersion)]);
        }
    }

    internal void Apply(AppNotice notice, string[] userIds, DateTimeOffset now)
    {
        notice.Kind = Kind!.Value;
        notice.Audience = Audience!.Value;
        notice.DisplayRule = DisplayRule;
        notice.Platform = Platform;
        notice.Title = Title.Trim();
        notice.Message = Message.Trim();
        notice.ActionLabel = string.IsNullOrWhiteSpace(ActionLabel) ? null : ActionLabel.Trim();
        notice.ActionUrl = ActionUrl?.Trim();
        notice.TargetVersion = AppVersion.Normalize(TargetVersion);
        notice.MinimumSupportedVersion = AppVersion.Normalize(MinimumSupportedVersion);
        notice.Priority = Priority;
        notice.Enabled = Enabled;
        notice.StartsAtUtc = StartsAtUtc?.ToUniversalTime();
        notice.EndsAtUtc = EndsAtUtc?.ToUniversalTime();
        notice.UpdatedAtUtc = now;
        notice.Revision = Guid.NewGuid();

        foreach (var recipient in notice.Recipients.Where(r => !userIds.Contains(r.UserId)).ToArray())
            notice.Recipients.Remove(recipient);
        foreach (var userId in userIds.Except(notice.Recipients.Select(r => r.UserId)))
            notice.Recipients.Add(new AppNoticeRecipient { NoticeId = notice.Id, UserId = userId });
    }
}

public sealed class AppNoticeClient
{
    [Required, EnumDataType(typeof(AppPlatform))]
    public AppPlatform? Platform { get; init; }

    [Required, StringLength(43), RegularExpression(AppVersion.Pattern, ErrorMessage = AppVersion.ValidationMessage)]
    public string Version { get; init; } = "";
}

internal static class AppVersion
{
    public const string Pattern = @"^[0-9]+(?:\.[0-9]+){1,3}$";
    public const string ValidationMessage = "Use a version with two to four numeric components, such as 1.2.0.";

    public static bool TryParse(string? input, out Version version)
    {
        if (input is not null && input.All(c => char.IsAsciiDigit(c) || c == '.') &&
            Version.TryParse(input, out var parsed))
        {
            version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
            return true;
        }

        version = null!;
        return false;
    }

    public static string? Normalize(string? input) => TryParse(input, out var version) ? version.ToString() : null;
}
