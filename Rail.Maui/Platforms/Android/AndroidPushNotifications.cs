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
    private const string PreferenceKey = "rail.push-notifications.android";
    private const string ChannelId = "rail_announcements";
    private static Context AppContext => AndroidApplication.Context;
    private static bool Enabled => Preferences.Default.Get(PreferenceKey, false);

    public static string? ReadStatus()
    {
        if (FirebaseApp.InitializeApp(AppContext) is null) return null;
        if (!Enabled) return "disabled";
        return CanPost() ? "enabled" : "enabled-blocked";
    }

    public static async Task<string?> SetEnabledAsync(bool enabled)
    {
        if (FirebaseApp.InitializeApp(AppContext) is null) return null;
        if (!enabled)
        {
            Preferences.Default.Set(PreferenceKey, false);
            FirebaseMessaging.Instance.UnsubscribeFromTopic(Topic);
            return "disabled";
        }

        EnsureChannel();
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            await Permissions.RequestAsync<Permissions.PostNotifications>() != PermissionStatus.Granted)
            return "blocked";
        if (!CanPost()) return "blocked";

        FirebaseMessaging.Instance.SubscribeToTopic(Topic);
        Preferences.Default.Set(PreferenceKey, true);
        return "enabled";
    }

    public static void RestoreTopic()
    {
        if (Enabled) FirebaseMessaging.Instance.SubscribeToTopic(Topic);
    }

    public static void Show(string title, string message, string? messageId)
    {
        if (!Enabled || !CanPost()) return;
        EnsureChannel();
        using var intent = new Intent(AppContext, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        using var contentIntent = PendingIntent.GetActivity(AppContext, 0, intent, PendingIntentFlags.Immutable);
        using var style = new NotificationCompat.BigTextStyle();
        style.BigText(message);
        using var builder = new NotificationCompat.Builder(AppContext, ChannelId);
        builder.SetSmallIcon(Android.Resource.Drawable.IcDialogInfo);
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
    public override void OnNewToken(string token) => AndroidPushNotifications.RestoreTopic();

    public override void OnMessageReceived(RemoteMessage message)
    {
        if (!message.Data.TryGetValue("title", out var title) || string.IsNullOrWhiteSpace(title) ||
            !message.Data.TryGetValue("message", out var body) || string.IsNullOrWhiteSpace(body))
            return;
        AndroidPushNotifications.Show(title, body, message.MessageId);
    }
}
#endif
