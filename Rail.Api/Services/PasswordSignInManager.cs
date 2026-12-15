using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Rail.Api.Models;

namespace Rail.Api.Services;

public sealed class PasswordSignInManager(
    UserManager<ApplicationUser> users,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<ApplicationUser> principalFactory,
    IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(users, contextAccessor, principalFactory, options, logger, schemes, confirmation)
{
    private bool checkingCredentials;
    private ClaimsPrincipal? verifiedPrincipal;

    public async Task<ClaimsPrincipal?> VerifyAsync(ApplicationUser user, string password, string? code, string? recoveryCode)
    {
        checkingCredentials = true;
        AuthenticationScheme = IdentityConstants.BearerScheme;
        try
        {
            var result = await PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);
            if (result.RequiresTwoFactor)
            {
                if (!string.IsNullOrWhiteSpace(code))
                    result = await TwoFactorAuthenticatorSignInAsync(code, isPersistent: false, rememberClient: false);
                else if (!string.IsNullOrWhiteSpace(recoveryCode))
                    result = await TwoFactorRecoveryCodeSignInAsync(recoveryCode);
            }
            return result.Succeeded ? verifiedPrincipal : null;
        }
        finally
        {
            checkingCredentials = false;
            verifiedPrincipal = null;
        }
    }

    public override async Task SignInWithClaimsAsync(ApplicationUser user, AuthenticationProperties? properties,
        IEnumerable<Claim> additionalClaims)
    {
        if (!checkingCredentials)
        {
            await base.SignInWithClaimsAsync(user, properties, additionalClaims);
            return;
        }

        // Identity completes its credential and lockout checks before Rail issues any tokens.
        var principal = await CreateUserPrincipalAsync(user);
        principal.Identities.First().AddClaims(additionalClaims);
        verifiedPrincipal = principal;
    }
}
