using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Rail.Api.Models;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

public partial class AuthenticationController
{
    [HttpGet("session/status")]
    public IActionResult SessionStatus()
    {
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("session/complete")]
    public async Task<IActionResult> CompleteSession(SessionProofRequest request)
    {
        Response.Headers.CacheControl = "no-store";
        if (!installationTickets.TryVerify(request.Ticket, request.Signature, out var grant, out var key) || grant is null)
            return Unauthorized(new { code = "session_proof_invalid" });

        var token = HttpContext.RequestAborted;
        var user = await users.FindByIdAsync(grant.UserId);
        if (user is null || user.SecurityStamp != grant.SecurityStamp || !await signIn.CanSignInAsync(user) ||
            await users.IsLockedOutAsync(user)) return Unauthorized(new { code = "session_proof_invalid" });

        var state = await accountSessions.FindAsync(user.Id, token);
        if (state?.Revision != grant.Revision) return SessionChanged();

        var now = clock.GetUtcNow();
        var active = state is not null && AccountSessions.IsActive(state, user, now);
        var useRelogin = false;
        if (grant.Takeover)
        {
            if (!active) return SessionChanged();
            var retryAt = state!.StartedAtUtc!.Value + AccountSessions.LoginWindow;
            if (now < retryAt) return ActiveSession(retryAt, request.Ticket);
        }
        else
        {
            if (active) return SessionChanged();
            if (state?.LoginWindowEndsAtUtc > now)
            {
                if (state.ReloginUsed || state.LastInstallationKey != key) return LoginCooldown(state.LoginWindowEndsAtUtc.Value);
                useRelogin = true;
            }
        }

        var sessionId = await accountSessions.StartAsync(user, state, key, now, useRelogin, token);
        if (sessionId is null) return SessionChanged();
        var principal = await signIn.CreateUserPrincipalAsync(user);
        var identity = principal.Identities.First();
        if (grant.AuthenticationMethod is { } method && !identity.HasClaim(ClaimTypes.AuthenticationMethod, method))
            identity.AddClaim(new Claim(ClaimTypes.AuthenticationMethod, method));
        if (grant.AuthenticationReference is { } reference && !identity.HasClaim("amr", reference))
            identity.AddClaim(new Claim("amr", reference));
        return IssueSession(principal, sessionId);
    }

    private async Task<IActionResult> BeginSessionAsync(ApplicationUser user, ClaimsPrincipal principal, string? publicKey)
    {
        Response.Headers.CacheControl = "no-store";
        var key = publicKey is null ? null : InstallationTickets.ReadFingerprint(publicKey);
        if (publicKey is not null && key is null) return BadRequest(new { code = "session_proof_invalid" });

        var token = HttpContext.RequestAborted;
        var state = await accountSessions.FindAsync(user.Id, token);
        var now = clock.GetUtcNow();
        if (state is not null && AccountSessions.IsActive(state, user, now))
        {
            var retryAt = state.StartedAtUtc!.Value + AccountSessions.LoginWindow;
            var ticket = publicKey is not null ?
                installationTickets.Create(user.Id, user.SecurityStamp!, publicKey, state.Revision, principal, retryAt) : null;
            return ActiveSession(retryAt, ticket);
        }

        if (state?.LoginWindowEndsAtUtc > now && (key is null || state.ReloginUsed || state.LastInstallationKey != key))
            return LoginCooldown(state.LoginWindowEndsAtUtc.Value);

        if (publicKey is not null)
        {
            var ticket = installationTickets.Create(user.Id, user.SecurityStamp!, publicKey, state?.Revision, principal);
            return Accepted(new { code = "session_proof_required", ticket });
        }

        var sessionId = await accountSessions.StartAsync(user, state, null, now, false, token);
        return sessionId is null ? SessionChanged() : IssueSession(principal, sessionId);
    }

    private IActionResult IssueSession(ClaimsPrincipal principal, string sessionId)
    {
        Response.Headers.CacheControl = "no-store";
        principal.Identities.First().AddClaim(new Claim(AccountSessions.SessionClaim, sessionId));
        return SignIn(principal, IdentityConstants.BearerScheme);
    }

    private ObjectResult LoginCooldown(DateTimeOffset retryAt) =>
        StatusCode(StatusCodes.Status429TooManyRequests, new { code = "session_login_cooldown", retryAt, serverNow = clock.GetUtcNow() });

    private ConflictObjectResult ActiveSession(DateTimeOffset retryAt, string? ticket) =>
        Conflict(new { code = "session_active", retryAt, ticket, serverNow = clock.GetUtcNow() });

    private ConflictObjectResult SessionChanged() => Conflict(new { code = "session_changed" });
}

public sealed record SessionLoginRequest([Required, EmailAddress] string Email, [Required] string Password,
    string? TwoFactorCode = null, string? TwoFactorRecoveryCode = null,
    [StringLength(160)] string? InstallationPublicKey = null);

public sealed record SessionProofRequest([Required, StringLength(2048)] string Ticket,
    [Required, StringLength(86, MinimumLength = 86)] string Signature);
