using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;

namespace Rail.Api.Services;

public static class GoogleAuthentication
{
    public static void Configure(GoogleOptions options, IConfiguration configuration)
    {
        options.ClientId = configuration["Authentication:Google:ClientId"]!;
        options.ClientSecret = configuration["Authentication:Google:ClientSecret"]!;
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = "/signin-google";
        options.SaveTokens = false;
        options.RemoteAuthenticationTimeout = GoogleLoginSessions.Lifetime;
        // The default /oauth2/v3/userinfo endpoint uses the OpenID Connect field name.
        options.ClaimActions.MapJsonKey("rail:google-email-verified", "email_verified");
        options.Events.OnTicketReceived = async context =>
        {
            var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
            var verified = bool.TryParse(context.Principal?.FindFirstValue("rail:google-email-verified"), out var value) && value;
            string? id = null;
            context.Properties?.Items.TryGetValue(GoogleLoginSessions.PropertyKey, out id);
            var returnToApp = context.HttpContext.RequestServices.GetRequiredService<GoogleLoginSessions>().Complete(id,
                !string.IsNullOrWhiteSpace(subject) && !string.IsNullOrWhiteSpace(email)
                    ? new GoogleAccount(subject, email, verified, context.Principal?.FindFirstValue(ClaimTypes.Name)) : null);
            // Do not issue an Identity cookie or put Rail tokens in the browser URL.
            context.HandleResponse();
            await WriteCompletion(context.Response, id, returnToApp, succeeded: true);
        };
        options.Events.OnRemoteFailure = async context =>
        {
            string? id = null;
            context.Properties?.Items.TryGetValue(GoogleLoginSessions.PropertyKey, out id);
            var returnToApp = context.HttpContext.RequestServices.GetRequiredService<GoogleLoginSessions>().Complete(id, null);
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await WriteCompletion(context.Response, id, returnToApp, succeeded: false);
        };
    }

    private static Task WriteCompletion(HttpResponse response, string? sessionId, bool? returnToApp, bool succeeded)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        var message = succeeded ? "Google verification completed. Return to Rail to finish signing in."
            : "Google sign-in was cancelled or failed. Return to Rail and try again.";
        if (sessionId is null || returnToApp is null)
        {
            response.ContentType = "text/plain; charset=utf-8";
            return response.WriteAsync(message);
        }

        var callback = $"rail-app-auth://google/complete/{Uri.EscapeDataString(sessionId)}";
        var returnLink = returnToApp.Value
            ? $"""<a id="return-to-rail" href="{HtmlEncoder.Default.Encode(callback)}">Open Rail</a>"""
            : "";
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        response.Headers.ContentSecurityPolicy = $"default-src 'none'; script-src 'nonce-{nonce}'; base-uri 'none'; frame-ancestors 'none'";
        response.ContentType = "text/html; charset=utf-8";
        return response.WriteAsync($$"""
            <!doctype html>
            <html lang="en">
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Return to Rail</title>
            <p>{{HtmlEncoder.Default.Encode(message)}}</p>
            {{returnLink}}
            <script nonce="{{nonce}}">
              const returnLink = document.getElementById('return-to-rail');
              const closeIfAllowed = () => setTimeout(() => window.close(), 2000);
              if (returnLink) {
                returnLink.addEventListener('click', closeIfAllowed);
                window.location.href = returnLink.href;
                closeIfAllowed();
              } else {
                window.close();
              }
            </script>
            </html>
            """);
    }
}
