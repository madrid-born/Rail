using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/feedback")]
public sealed class AdminFeedbackController(AppDbContext db, UserManager<ApplicationUser> users,
    IdentityEmailSender email, ILogger<AdminFeedbackController> logger, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<FeedbackPage<FeedbackSummary>>> List([Range(0, 100000)] int offset,
        string status = "new", string? kind = null, string? area = null, CancellationToken cancellationToken = default)
    {
        if (status is not ("new" or "read" or "all") || (kind is not null && kind is not ("bug" or "suggestion" or "information")))
            return BadRequest();
        IQueryable<FeedbackReport> query = db.FeedbackReports;
        if (status == "new") query = query.Where(r => r.ReadAtUtc == null);
        if (status == "read") query = query.Where(r => r.ReadAtUtc != null);
        if (kind is not null) query = query.Where(r => r.Kind == kind);
        if (area is not null) query = query.Where(r => r.Area == area);
        return await FeedbackData.Page(query, offset, cancellationToken);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminFeedbackDetails>> Details(Guid id, CancellationToken cancellationToken)
    {
        var report = await db.FeedbackReports.AsNoTracking().Include(r => r.Reporter).Include(r => r.Replies)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (report is null) return NotFound();
        var account = report.Reporter;
        var displayName = account is null ? null : await db.UserClaims.AsNoTracking()
            .Where(c => c.UserId == account.Id && c.ClaimType == "rail:display-name")
            .OrderByDescending(c => c.Id).Select(c => c.ClaimValue).FirstOrDefaultAsync(cancellationToken);
        var replies = report.Replies.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id)
            .Select(r => new AdminFeedbackReply(r.Message, r.CreatedAtUtc, r.AuthorId, r.EmailStatus)).ToArray();
        return new AdminFeedbackDetails(FeedbackData.Details(report), report.GuestCodeHash != null, report.GuestEmail,
            account is null ? null : new FeedbackReporter(account.Id, account.UserName, displayName, account.Email),
            report.ReadById, replies);
    }

    [HttpPut("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var report = await db.FeedbackReports.FindAsync([id], cancellationToken);
        if (report is null) return NotFound();
        if (report.ReadAtUtc is not null) return NoContent();
        report.ReadAtUtc = clock.GetUtcNow();
        report.ReadById = users.GetUserId(User);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            // Another admin can acknowledge the report while this request is in flight.
            if (!await db.FeedbackReports.AnyAsync(r => r.Id == id, cancellationToken)) return NotFound();
        }
        return NoContent();
    }

    [HttpPost("{id:guid}/replies")]
    [RequestSizeLimit(32768)]
    public async Task<IActionResult> Reply(Guid id, WriteFeedbackReply request, CancellationToken cancellationToken)
    {
        var message = request.Message.Trim();
        if (request.Id == Guid.Empty || message.Length == 0) return BadRequest();
        var report = await db.FeedbackReports.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (report is null) return NotFound();
        if (report.ReporterId is null && report.GuestCodeHash is null) return Conflict();

        var reply = new FeedbackReply
        {
            Id = request.Id,
            ReportId = id,
            AuthorId = users.GetUserId(User),
            Message = message,
            CreatedAtUtc = clock.GetUtcNow(),
            EmailStatus = report.GuestEmail is null ? null : "unconfirmed"
        };
        db.FeedbackReplies.Add(reply);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (FeedbackData.IsDuplicate(error))
        {
            return await db.FeedbackReplies.AnyAsync(r => r.Id == request.Id && r.ReportId == id &&
                r.AuthorId == reply.AuthorId && r.Message == message, cancellationToken) ? NoContent() : Conflict();
        }

        // The reply is already visible via the receipt. The optional email only alerts the
        // address supplied by the guest, which has not been verified.
        if (report.GuestEmail is not null)
        {
            try
            {
                await email.SendFeedbackNotificationAsync(report.GuestEmail, id);
                reply.EmailStatus = "sent";
            }
            catch (Exception error)
            {
                logger.LogWarning("Feedback reply email was not confirmed for report {ReportId}. Error type: {ErrorType}",
                    id, error.GetType().Name);
            }
            if (reply.EmailStatus == "sent") await db.SaveChangesAsync(CancellationToken.None);
        }
        return NoContent();
    }
}

public sealed record WriteFeedbackReply(Guid Id, [Required, StringLength(4000)] string Message);
public sealed record FeedbackReporter(string Id, string? UserName, string? DisplayName, string? Email);
public sealed record AdminFeedbackReply(string Message, DateTimeOffset CreatedAtUtc, string? AuthorId, string? EmailStatus);
public sealed record AdminFeedbackDetails(FeedbackDetails Report, bool IsGuest, string? GuestEmail,
    FeedbackReporter? Reporter, string? ReadById, AdminFeedbackReply[] Replies);
