using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Rail.Api.Controllers;

[ApiController]
[AllowAnonymous]
public sealed class StationLinksController(IConfiguration configuration) : ControllerBase
{
    private const string ApplicationId = "com.companyname.rail.maui";
    private const string LinkPath = "/open/stations/";

    [HttpGet(LinkPath + "{stationId}")]
    public IActionResult OpenStation([RegularExpression("[A-Za-z0-9_-]{1,64}")] string stationId,
        [FromQuery, Range(1, 255)] byte? lineId)
    {
        if (!Uri.TryCreate(configuration["StationLinks:WebAppUrl"], UriKind.Absolute, out var webApp) ||
            webApp.Scheme != Uri.UriSchemeHttps || webApp.UserInfo.Length != 0 ||
            webApp.Query.Length != 0 || webApp.Fragment.Length != 0)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "نسخهٔ وب ایستگاه در دسترس نیست.");

        var link = new UriBuilder(webApp)
        {
            Fragment = $"/stations/{stationId}" + (lineId is { } line
                ? "?lineId=" + line.ToString(CultureInfo.InvariantCulture) : "")
        };
        return Redirect(link.Uri.AbsoluteUri);
    }

    [HttpGet("/.well-known/assetlinks.json")]
    public IActionResult AndroidAssociation()
    {
        var fingerprints = configuration.GetSection("StationLinks:AndroidFingerprints").Get<string[]>();
        if (fingerprints is not { Length: > 0 }) return NotFound();
        return Ok(new[]
        {
            new
            {
                relation = new[] { "delegate_permission/common.handle_all_urls" },
                target = new { @namespace = "android_app", package_name = ApplicationId, sha256_cert_fingerprints = fingerprints }
            }
        });
    }

    [HttpGet("/.well-known/apple-app-site-association")]
    public IActionResult AppleAssociation()
    {
        var appId = configuration["StationLinks:AppleAppId"];
        if (string.IsNullOrWhiteSpace(appId)) return NotFound();
        var details = new[] { new { appIDs = new[] { appId }, components = new[] { new Dictionary<string, string> { ["/"] = LinkPath + "*" } } } };
        return Ok(new { applinks = new { details } });
    }
}
