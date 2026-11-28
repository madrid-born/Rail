using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/app/notices")]
public sealed class AppController(AppDbContext db, AppNotices notices, UserManager<ApplicationUser> users,
    TimeProvider clock) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<AppNoticesResponse>> GetNotices([FromQuery] AppNoticeClient client,
        CancellationToken cancellationToken)
    {
        if (!AppVersion.TryParse(client.Version, out var version))
        {
            ModelState.AddModelError(nameof(client.Version), AppVersion.ValidationMessage);
            return ValidationProblem(ModelState);
        }

        string? userId = null;
        if (Request.Headers.ContainsKey("Authorization"))
        {
            var authentication = await HttpContext.AuthenticateAsync(IdentityConstants.BearerScheme);
            if (!authentication.Succeeded || authentication.Principal is null)
                return Unauthorized();

            var user = await users.GetUserAsync(authentication.Principal);
            if (user is null)
                return Unauthorized();

            userId = user.Id;
        }

        return await notices.GetAsync(client.Platform!.Value, version, userId, clock.GetUtcNow(), cancellationToken);
    }

    [Authorize(Policy = AppNotices.AccountPolicy)]
    [HttpPut("{id:guid}/dismissal")]
    public async Task<IActionResult> Dismiss(Guid id, [FromQuery] AppNoticeClient client,
        CancellationToken cancellationToken)
    {
        if (!AppVersion.TryParse(client.Version, out _))
        {
            ModelState.AddModelError(nameof(client.Version), AppVersion.ValidationMessage);
            return ValidationProblem(ModelState);
        }

        var user = await users.GetUserAsync(User);
        if (user is null)
            return Unauthorized();

        var recorded = db.AppNoticeDismissals.Where(d => d.NoticeId == id && d.UserId == user.Id);
        if (await recorded.AnyAsync(cancellationToken))
            return NoContent();

        var now = clock.GetUtcNow();
        var notice = await notices.Eligible(client.Platform!.Value, user.Id, now)
            .Where(n => n.Id == id).Select(n => new { n.DisplayRule }).SingleOrDefaultAsync(cancellationToken);
        if (notice is null)
            return NotFound();
        if (notice.DisplayRule != AppNoticeDisplayRule.OncePerAccount)
            return Problem(statusCode: 409, detail: "This notice has no account-wide dismissal.");

        db.AppNoticeDismissals.Add(new AppNoticeDismissal { NoticeId = id, UserId = user.Id, DismissedAtUtc = now });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // A concurrent request already recorded the same dismissal.
            return NoContent();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 })
        {
            return NotFound();
        }

        return NoContent();
    }
}
