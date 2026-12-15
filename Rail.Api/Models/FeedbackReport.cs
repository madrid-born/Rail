namespace Rail.Api.Models;

public sealed class FeedbackReport
{
    public Guid Id { get; set; }
    public string? ReporterId { get; set; }
    public ApplicationUser? Reporter { get; set; }
    public string? GuestCodeHash { get; set; }
    public string? GuestEmail { get; set; }
    public string Kind { get; set; } = null!;
    public string? Area { get; set; }
    public string Description { get; set; } = null!;
    public string ContextJson { get; set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ReadAtUtc { get; set; }
    public string? ReadById { get; set; }
    public ICollection<FeedbackReply> Replies { get; set; } = [];
}

public sealed class FeedbackReply
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public string? AuthorId { get; set; }
    public string Message { get; set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string? EmailStatus { get; set; }
}
