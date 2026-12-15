#if RAIL_ANDROID_PUSH
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Firebase;
using Firebase.Messaging;
using AndroidApplication = Android.App.Application;

namespace Rail.Maui;

internal static class AndroidPushNotifications
{
    private const string Topic = "rail-announcements-android";
    private const string LegacyPreferenceKey = "rail.push-notifications.android";
    private const string PermissionRequestedKey = "rail.push-notification-permission-requested";
    private const string ChannelId = "rail_announcements";
    private static Context AppContext => AndroidApplication.Context;
    private static bool initialized;

    public static async Task InitializeAsync()
    {
        if (initialized || FirebaseApp.InitializeApp(AppContext) is null) return;
        initialized = true;

        EnsureChannel();
        Subscribe();
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) ||
            Preferences.Default.Get(PermissionRequestedKey, false)) return;

        var previouslyConfigured = Preferences.Default.ContainsKey(LegacyPreferenceKey) ||
            await Permissions.CheckStatusAsync<Permissions.PostNotifications>() == PermissionStatus.Granted ||
            Permissions.ShouldShowRationale<Permissions.PostNotifications>();
        if (!previouslyConfigured) await Permissions.RequestAsync<Permissions.PostNotifications>();
        Preferences.Default.Set(PermissionRequestedKey, true);
    }

    public static void Subscribe()
    {
        FirebaseMessaging.Instance.SubscribeToTopic(Topic);
    }

    public static void Show(string title, string message, string? messageId)
    {
        if (!CanPost()) return;
        EnsureChannel();
        using var intent = new Intent(AppContext, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        using var contentIntent = PendingIntent.GetActivity(AppContext, 0, intent, PendingIntentFlags.Immutable);
        using var style = new NotificationCompat.BigTextStyle();
        style.BigText(message);
        using var builder = new NotificationCompat.Builder(AppContext, ChannelId);
        // The IDE's Android resource designer can omit the drawable group.
        var icon = AppContext.Resources?.GetIdentifier("rail_notification", "drawable", AppContext.PackageName) ?? 0;
        builder.SetSmallIcon(icon != 0 ? icon : global::Android.Resource.Drawable.StatNotifyMore);
        builder.SetContentTitle(title);
        builder.SetContentText(message);
        builder.SetStyle(style);
        builder.SetContentIntent(contentIntent);
        builder.SetAutoCancel(true);
        using var notification = builder.Build();
        using var manager = NotificationManagerCompat.From(AppContext);
        if (notification is null || manager is null) return;
        try { manager.Notify(messageId ?? Guid.NewGuid().ToString(), 0, notification); }
        catch (Java.Lang.SecurityException) { /* Android permission may have changed since the check. */ }
    }

    private static bool CanPost()
    {
        using var compat = NotificationManagerCompat.From(AppContext);
        if (compat?.AreNotificationsEnabled() != true) return false;
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return true;
        var manager = AppContext.GetSystemService(Context.NotificationService) as NotificationManager;
        return manager?.GetNotificationChannel(ChannelId)?.Importance != NotificationImportance.None;
    }

    private static void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        if (AppContext.GetSystemService(Context.NotificationService) is not NotificationManager manager) return;
        using var channel = new NotificationChannel(ChannelId, "اعلان‌های ریل", NotificationImportance.Default);
        manager.CreateNotificationChannel(channel);
    }
}

[Service(Exported = false)]
[IntentFilter(new[] { "com.google.firebase.MESSAGING_EVENT" })]
public sealed class RailFirebaseMessagingService : FirebaseMessagingService
{
    public override void OnNewToken(string token) => AndroidPushNotifications.Subscribe();

    public override void OnMessageReceived(RemoteMessage message)
    {
        if (!message.Data.TryGetValue("title", out var title) || string.IsNullOrWhiteSpace(title) ||
            !message.Data.TryGetValue("message", out var body) || string.IsNullOrWhiteSpace(body))
            return;
        AndroidPushNotifications.Show(title, body, message.MessageId);
    }
}
#endif
