using Foundation;

#if RAIL_IOS_PUSH
using UIKit;
#endif

namespace Rail.Maui;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

#if RAIL_IOS_PUSH
    private readonly IosPushNotifications push = new();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        if (!base.FinishedLaunching(application, launchOptions))
            return false;

        push.Start(application);
        return true;
    }

    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken) =>
        push.Registered(deviceToken);

    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void FailedToRegisterForRemoteNotifications(UIApplication application, NSError error) =>
        push.RegistrationFailed(error);
#endif
}
