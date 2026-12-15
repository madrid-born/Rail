using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Rail.Api.Models;

namespace Rail.Api.Services;

public sealed class AccountSessions(AppDbContext db, TimeProvider clock,
    IOptions<IdentityOptions> identityOptions, IOptionsMonitor<BearerTokenOptions> bearerOptions)
{
    public const string SessionClaim = "sid";
    public static readonly TimeSpan LoginWindow = TimeSpan.FromHours(2);

    public Task<AccountSession?> FindAsync(string userId, CancellationToken cancellationToken) =>
        db.AccountSessions.AsNoTracking().SingleOrDefaultAsync(state => state.UserId == userId, cancellationToken);

    public Task<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var claims = identityOptions.Value.ClaimsIdentity;
        var userId = principal.FindFirstValue(claims.UserIdClaimType);
        var stamp = principal.FindFirstValue(claims.SecurityStampClaimType);
        var sessionId = principal.FindFirstValue(SessionClaim);
        if (userId is null || stamp is null) return Task.FromResult(false);

        var now = clock.GetUtcNow();
        // A pre-upgrade token remains usable until this account gets a managed session or logs out.
        return db.Users.AnyAsync(user => user.Id == userId && user.SecurityStamp == stamp &&
            (sessionId == null
                ? !db.AccountSessions.Any(state => state.UserId == userId)
                : db.AccountSessions.Any(state => state.UserId == userId && state.SessionId == sessionId &&
                    state.SecurityStamp == stamp && state.ExpiresAtUtc > now)), cancellationToken);
    }

    public static bool IsActive(AccountSession state, ApplicationUser user, DateTimeOffset now) =>
        state.SessionId is not null && state.StartedAtUtc is not null && state.ExpiresAtUtc > now &&
        state.SecurityStamp == user.SecurityStamp;

    public async Task<string?> StartAsync(ApplicationUser user, AccountSession? previous, string? installationKey,
        DateTimeOffset now, bool useRelogin, CancellationToken cancellationToken)
    {
        var state = previous ?? new AccountSession { UserId = user.Id };
        var originalExpiry = state.ExpiresAtUtc;
        state.SessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        state.SecurityStamp = user.SecurityStamp;
        state.LastInstallationKey = installationKey;
        state.StartedAtUtc = now;
        if (!useRelogin) state.LoginWindowEndsAtUtc = now + LoginWindow;
        state.ReloginUsed = useRelogin;
        state.ExpiresAtUtc = now + RefreshLifetime;
        return await SaveAsync(state, previous is null, changedSession: true, originalExpiry, cancellationToken)
            ? state.SessionId : null;
    }

    public async Task<bool> RenewAsync(ApplicationUser user, string sessionId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var state = await FindAsync(user.Id, cancellationToken);
            var now = clock.GetUtcNow();
            if (state is null || state.SessionId != sessionId || !IsActive(state, user, now)) return false;
            if (state.ExpiresAtUtc >= now + RefreshLifetime) return true;
            var originalExpiry = state.ExpiresAtUtc;
            state.ExpiresAtUtc = now + RefreshLifetime;
            if (await SaveAsync(state, isNew: false, changedSession: false, originalExpiry, cancellationToken)) return true;
        }
        return false;
    }

    public async Task RevokeAsync(string userId, string? sessionId, CancellationToken cancellationToken)
    {
        while (true)
        {
            var previous = await FindAsync(userId, cancellationToken);
            if (previous is null && sessionId is not null || previous is not null &&
                (sessionId is null || previous.SessionId != sessionId)) return;

            var state = previous ?? new AccountSession { UserId = userId };
            var originalExpiry = state.ExpiresAtUtc;
            state.SessionId = null;
            state.SecurityStamp = null;
            state.ExpiresAtUtc = null;
            if (await SaveAsync(state, previous is null, changedSession: true, originalExpiry, cancellationToken)) return;
        }
    }

    private TimeSpan RefreshLifetime => bearerOptions.Get(IdentityConstants.BearerScheme).RefreshTokenExpiration;

    private async Task<bool> SaveAsync(AccountSession state, bool isNew, bool changedSession,
        DateTimeOffset? originalExpiry, CancellationToken cancellationToken)
    {
        // Track the original concurrency values before writing the new revision and expiration.
        var entry = db.Entry(state);
        var originalRevision = state.Revision;
        if (changedSession) state.Revision = Guid.NewGuid();
        entry.State = isNew ? EntityState.Added : EntityState.Modified;
        if (!isNew)
        {
            entry.Property(value => value.Revision).OriginalValue = originalRevision;
            entry.Property(value => value.ExpiresAtUtc).OriginalValue = originalExpiry;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) { return false; }
        catch (DbUpdateException error) when (isNew && error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return false;
        }
        finally { entry.State = EntityState.Detached; }
    }
}
