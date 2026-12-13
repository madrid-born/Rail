using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;

namespace Rail.Maui;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "https", DataHost = StationLinks.Host, DataPathPrefix = StationLinks.Prefix, AutoVerify = true)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) OpenStationIntent(Intent);

        // MAUI already lays out edge to edge. Older Android versions also need
        // permission to draw into the screen area around a display cutout.
        if (OperatingSystem.IsAndroidVersionAtLeast(28) &&
            !OperatingSystem.IsAndroidVersionAtLeast(35) &&
            Window is { Attributes: { } attributes } window)
        {
            attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            window.Attributes = attributes;
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenStationIntent(intent);
    }

    private static void OpenStationIntent(Intent? intent)
    {
        if (intent?.Action == Intent.ActionView) StationLinks.Receive(intent.DataString);
    }

    protected override void OnResume()
    {
        base.OnResume();
        HideNavigationBar();
#if RAIL_ANDROID_PUSH
        _ = InitializeNotificationsAsync();
#endif
    }

#if RAIL_ANDROID_PUSH
    private static async Task InitializeNotificationsAsync()
    {
        try { await AndroidPushNotifications.InitializeAsync(); }
        catch (Exception error)
        {
            Android.Util.Log.Warn("RailPush", "Push initialization failed: " + error.GetType().Name);
        }
    }
#endif

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);

        if (hasFocus)
            HideNavigationBar();
    }

    private void HideNavigationBar()
    {
        if (Window is not { } window ||
            WindowCompat.GetInsetsController(window, window.DecorView) is not { } controller)
            return;

        // A swipe reveals the navigation bar over the app without changing its layout.
        controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
        controller.Hide(WindowInsetsCompat.Type.NavigationBars());
    }
}
