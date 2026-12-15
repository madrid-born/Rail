namespace Rail.Api.Models;

public sealed class AccountSession
{
    public required string UserId { get; init; }
    public string? SessionId { get; set; }
    public string? SecurityStamp { get; set; }
    public string? LastInstallationKey { get; set; }
    public DateTimeOffset? StartedAtUtc { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public DateTimeOffset? LoginWindowEndsAtUtc { get; set; }
    public bool ReloginUsed { get; set; }
    public Guid Revision { get; set; }
}
