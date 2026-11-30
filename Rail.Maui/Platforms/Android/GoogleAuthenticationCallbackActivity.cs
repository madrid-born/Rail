using Android.App;
using Android.Content;
using Android.Content.PM;
using Microsoft.Maui.Authentication;

namespace Rail.Maui;

[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = AuthenticationBridge.GoogleCallbackScheme, DataHost = "google", DataPathPrefix = "/complete/")]
public sealed class GoogleAuthenticationCallbackActivity : WebAuthenticatorCallbackActivity
{
}
