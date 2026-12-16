using Microsoft.Maui.Devices.Sensors;

namespace Rail.Maui;

// Only these narrowly scoped methods are exposed to the bundled HybridWebView.
public sealed class AuthenticationBridge
{
    internal const string GoogleCallbackScheme = "rail-app-auth";

    public string? TakePendingStationLink() => StationLinks.TakePendingPath();

    public Task<bool> ShareStationLink(string address, string title)
    {
        if (StationLinks.GetStationPath(address) is null)
            throw new ArgumentException("Invalid station link.", nameof(address));

        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
#if WINDOWS
            await Clipboard.Default.SetTextAsync(address);
            return true;
#elif ANDROID
            if (Platform.CurrentActivity is not { } activity)
                throw new InvalidOperationException("Android activity is unavailable.");
            using var intent = new Android.Content.Intent(Android.Content.Intent.ActionSend);
            intent.SetType("text/plain");
            intent.PutExtra(Android.Content.Intent.ExtraText, address);
            using var chooser = Android.Content.Intent.CreateChooser(intent, title);
            activity.StartActivity(chooser);
            return false;
#else
            await Share.Default.RequestAsync(new ShareTextRequest { Uri = address, Title = title });
            return false;
#endif
        });
    }
#if !WINDOWS
    private CancellationTokenSource? googleAuthentication;
    private string? googleSessionId;
#endif

    private static readonly Services.PackagedMapArchive MapArchive = new(
        () => FileSystem.Current.OpenAppPackageFileAsync("rail-pages/maps/tehran-region.pmtiles"),
        () => FileSystem.Current.OpenAppPackageFileAsync("rail-pages/maps/archive.sha256"),
        Path.Combine(FileSystem.Current.AppDataDirectory, "offline-maps"));

    // This fixed archive is the only file exposed to JavaScript. Never accept a path.
    public Task<string> ReadMapBytes(long offset, int length) => MapArchive.ReadBase64Async(offset, length);

    public Task<string?> ReadCurrentLocation() => MainThread.InvokeOnMainThreadAsync<string?>(async () =>
    {
        try
        {
            if (!Geolocation.Default.IsEnabled) return "disabled";
            var request = new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10));
            var location = await Geolocation.Default.GetLocationAsync(request);
            return location is null ? null : FormattableString.Invariant($"{location.Longitude},{location.Latitude}");
        }
        catch (FeatureNotEnabledException) { return "disabled"; }
        catch (PermissionException) { return "permission-denied"; }
    });

    public Task<bool> OpenLocationSettings() =>
#if ANDROID
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (Platform.CurrentActivity is not { } activity) return false;
            using var intent = new Android.Content.Intent(Android.Provider.Settings.ActionLocationSourceSettings);
            activity.StartActivity(intent);
            return true;
        });
#elif WINDOWS
        MainThread.InvokeOnMainThreadAsync(async () =>
            await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:privacy-location")));
#else
        Task.FromResult(false);
#endif

    private const string SessionKey = "rail.auth.session.v1";
    // Stable OS preferences survive normal in-place app updates, independently of WebView data.
    private const string MapPreferencesKey = "rail.map.preferences";

    public string? ReadMapPreferences() => Preferences.Default.Get<string?>(MapPreferencesKey, null);

    public void WriteMapPreferences(string preferences) => Preferences.Default.Set(MapPreferencesKey, preferences);

    private const string AppNoticePreferencesKey = "rail.app-notices.v1";

    public string? ReadAppNoticeClient()
    {
        var device = DeviceInfo.Current.Platform;
        var platform = device == DevicePlatform.WinUI ? "Windows" :
            device == DevicePlatform.Android ? "Android" :
            device == DevicePlatform.iOS ? "Ios" :
            device == DevicePlatform.MacCatalyst ? "MacCatalyst" : null;
        if (platform is null) return null;
        return $"{platform}:{AppInfo.Current.VersionString}";
    }

    public string? ReadAppNoticePreferences() => Preferences.Default.Get<string?>(AppNoticePreferencesKey, null);

    public void WriteAppNoticePreferences(string preferences) => Preferences.Default.Set(AppNoticePreferencesKey, preferences);

    public Task<bool> OpenAppNoticeLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            return Task.FromResult(false);
        return MainThread.InvokeOnMainThreadAsync(() => Browser.Default.OpenAsync(uri, BrowserLaunchMode.External));
    }

    public Task<string?> ReadSession() => SecureStorage.Default.GetAsync(SessionKey);

    public string? ReadInstallationPublicKey() =>
#if ANDROID
        InstallationSigningKey.ReadPublicKey();
#else
        null;
#endif

    public string? SignInstallationTicket(string ticket) =>
#if ANDROID
        InstallationSigningKey.Sign(ticket);
#else
        null;
#endif

    public async Task WriteSession(string? session)
    {
        if (session is null) SecureStorage.Default.Remove(SessionKey);
        else await SecureStorage.Default.SetAsync(SessionKey, session);
    }

    public Task OpenAuthenticationBrowser(string address)
    {
        var uri = ValidateAuthenticationAddress(address);
        return MainThread.InvokeOnMainThreadAsync(async () =>
            await Browser.Default.OpenAsync(uri, BrowserLaunchMode.External));
    }

    public Task<bool> OpenGoogleSignIn(string address, string sessionId)
    {
        var uri = ValidateAuthenticationAddress(address);
        if (!IsGoogleSessionId(sessionId) || !uri.Query.Equals($"?sessionId={sessionId}", StringComparison.Ordinal))
            throw new ArgumentException("Invalid Google sign-in session.", nameof(sessionId));

        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
#if WINDOWS
            WinUI.GoogleBrowserReturn.Listen(sessionId);
            return await Browser.Default.OpenAsync(uri, BrowserLaunchMode.External);
#else
            googleAuthentication?.Cancel();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            googleAuthentication = cancellation;
            googleSessionId = sessionId;
            try
            {
                await Microsoft.Maui.Authentication.WebAuthenticator.Default.AuthenticateAsync(
                    new Microsoft.Maui.Authentication.WebAuthenticatorOptions
                    {
                        Url = uri,
                        CallbackUrl = new Uri($"{GoogleCallbackScheme}://google/complete/{sessionId}")
                    }, cancellation.Token);
                return true;
            }
            catch (OperationCanceledException) { return false; }
            finally
            {
                if (googleAuthentication == cancellation)
                {
                    googleAuthentication = null;
                    googleSessionId = null;
                }
            }
#endif
        });
    }

    public Task CloseGoogleSignIn(string sessionId) =>
#if WINDOWS
        Task.CompletedTask;
#else
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (googleSessionId == sessionId) googleAuthentication?.Cancel();
        });
#endif

    internal static bool IsGoogleSessionId(string? id) =>
        id is { Length: 43 } && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static Uri ValidateAuthenticationAddress(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.AbsolutePath.Equals("/api/Authentication/google", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid authentication address.", nameof(address));
        return uri;
    }
}
