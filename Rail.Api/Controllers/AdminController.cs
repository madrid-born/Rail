using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/notices")]
public sealed class AdminController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("/api/admin/rail-data/schema")]
    public async Task<ActionResult<RailDataSchemaReport>> CheckRailDataSchema(
        [FromServices] RailDataComparison comparison, CancellationToken cancellationToken)
    {
        try
        {
            return await comparison.CheckSchemaAsync(cancellationToken);
        }
        catch (RailDataSourceException)
        {
            return Problem(statusCode: 502, detail: "The RailData snapshot could not be read from GitHub.");
        }
    }

    [HttpGet("/api/admin/rail-data/differences")]
    public async Task<ActionResult<RailDataDifferenceReport>> CheckRailDataDifferences(
        [FromServices] RailDataComparison comparison,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await comparison.CompareAsync(offset, limit, cancellationToken);
        }
        catch (RailDataSourceException)
        {
            return Problem(statusCode: 502, detail: "The RailData snapshot could not be read from GitHub.");
        }
    }

    [HttpPost("/api/admin/rail-data/replace")]
    public async Task<ActionResult<RailDataReplaceReport>> ReplaceRailData(
        [FromServices] RailDataComparison comparison, CancellationToken cancellationToken)
    {
        try
        {
            var result = await comparison.ReplaceAsync(cancellationToken);
            if (!result.Schema.Compatible) return Conflict(result.Schema);
            return result;
        }
        catch (RailDataSourceException)
        {
            return Problem(statusCode: 502, detail: "The RailData snapshot could not be read from GitHub.");
        }
        catch (RailDataImportConflictException exception)
        {
            return Problem(statusCode: 409, detail: exception.Message);
        }
        catch (SqlException exception) when (exception.Number is 515 or 547 or 2601 or 2627)
        {
            return Problem(statusCode: 409, detail: "The replacement conflicts with a database constraint. "
                + "Check the snapshot and any app records that refer to a removed station or line.");
        }
    }

    [HttpPost]
    public async Task<ActionResult<SavedAppNotice>> Create(SaveAppNoticeRequest request, CancellationToken cancellationToken)
    {
        var recipientIds = await ResolveRecipients(request, cancellationToken);
        if (recipientIds is null)
            return ValidationProblem(ModelState);

        var now = clock.GetUtcNow();
        var notice = new AppNotice { Id = Guid.NewGuid(), CreatedAtUtc = now };
        request.Apply(notice, recipientIds, now);
        db.AppNotices.Add(notice);

        if (!await TrySave(cancellationToken))
            return Problem(statusCode: 409, detail: "An account changed while saving. Verify the selected account IDs.");

        return CreatedAtAction(nameof(DashboardController.GetNotice), "Dashboard", new { id = notice.Id },
            new SavedAppNotice(notice.Id, notice.Revision));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<SavedAppNotice>> Update(Guid id, [FromQuery, Required] Guid? revision,
        SaveAppNoticeRequest request, CancellationToken cancellationToken)
    {
        var notice = await db.AppNotices.Include(n => n.Recipients)
            .SingleOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notice is null)
            return NotFound();
        if (notice.ArchivedAtUtc is not null)
            return Problem(statusCode: 409, detail: "Archived notices cannot be edited.");
        if (notice.Revision != revision)
            return RevisionConflict();

        var recipientIds = await ResolveRecipients(request, cancellationToken);
        if (recipientIds is null)
            return ValidationProblem(ModelState);

        request.Apply(notice, recipientIds, clock.GetUtcNow());
        if (!await TrySave(cancellationToken))
            return RevisionConflict();

        return new SavedAppNotice(notice.Id, notice.Revision);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Archive(Guid id, [FromQuery, Required] Guid? revision,
        CancellationToken cancellationToken)
    {
        var notice = await db.AppNotices.FindAsync([id], cancellationToken);
        if (notice is null)
            return NotFound();
        if (notice.ArchivedAtUtc is not null)
            return NoContent();
        if (notice.Revision != revision)
            return RevisionConflict();

        notice.UpdatedAtUtc = clock.GetUtcNow();
        notice.ArchivedAtUtc = notice.UpdatedAtUtc;
        notice.Enabled = false;
        notice.Revision = Guid.NewGuid();
        if (!await TrySave(cancellationToken))
            return RevisionConflict();

        return NoContent();
    }

    private ObjectResult RevisionConflict() =>
        Problem(statusCode: 409, detail: "The notice or its audience changed. Reload it before saving.");

    private async Task<string[]?> ResolveRecipients(SaveAppNoticeRequest request, CancellationToken cancellationToken)
    {
        if (request.TargetUserIds.Length == 0)
            return [];

        var requested = request.TargetUserIds.Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToArray();
        var found = await db.Users.Where(u => requested.Contains(u.Id)).Select(u => u.Id).ToArrayAsync(cancellationToken);
        var known = found.ToHashSet(StringComparer.Ordinal);
        if (requested.All(known.Contains))
            return found;

        ModelState.AddModelError(nameof(request.TargetUserIds), "One or more account IDs do not exist.");
        return null;
    }

    private async Task<bool> TrySave(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 or 2601 or 2627 })
        {
            return false;
        }
    }
}

public sealed record SavedAppNotice(Guid Id, Guid Revision);
