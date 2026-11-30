using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Authorize(Policy = AppNotices.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/push-notifications")]
public sealed class PushNotificationsController(FcmPushSender sender, ILogger<PushNotificationsController> logger) : ControllerBase
{
    [HttpGet("status")]
    public ActionResult<PushStatus> GetStatus() => new PushStatus(sender.Configured);

    [HttpPost]
    public async Task<ActionResult<SentPush>> Send(SendPushRequest request, CancellationToken cancellationToken)
    {
        if (!sender.Configured)
            return Problem(statusCode: 503, detail: "Android push is not configured.");

        try
        {
            var id = await sender.SendAsync(request.Title.Trim(), request.Message.Trim(), cancellationToken);
            logger.LogInformation("Android push {MessageId} accepted for admin {AdminId}.", id,
                User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value);
            return Accepted(new SentPush(id));
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
            error is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException
                or HttpRequestException or JsonException or OperationCanceledException or TokenResponseException)
        {
            logger.LogWarning("Android push did not return a provider acknowledgment ({ErrorType}).", error.GetType().Name);
            return Problem(statusCode: 502, detail: "The push request was not confirmed by Firebase.");
        }
    }
}

public sealed record SendPushRequest([Required, StringLength(80)] string Title, [Required, StringLength(240)] string Message);
public sealed record PushStatus(bool Configured);
public sealed record SentPush(string MessageId);
