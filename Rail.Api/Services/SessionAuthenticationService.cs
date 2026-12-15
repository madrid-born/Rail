using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Rail.Api.Services;

public sealed class SessionAuthenticationService(IAuthenticationSchemeProvider schemes,
    IAuthenticationHandlerProvider handlers, IClaimsTransformation claims, IOptions<AuthenticationOptions> options,
    AccountSessions sessions) : AuthenticationService(schemes, handlers, claims, options)
{
    private AuthenticateResult? validatedBearer;

    public override async Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
    {
        // Identity's composite scheme forwards to the bearer scheme for access tokens.
        if (scheme == IdentityConstants.BearerScheme && validatedBearer is not null) return validatedBearer;
        var result = await base.AuthenticateAsync(context, scheme);
        if (scheme != IdentityConstants.BearerScheme) return result;

        if (result.Succeeded && !await sessions.IsCurrentAsync(result.Principal!, context.RequestAborted))
            result = AuthenticateResult.Fail("The Rail session is no longer active.");
        return validatedBearer = result;
    }
}
