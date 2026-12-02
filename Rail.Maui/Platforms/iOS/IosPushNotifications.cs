#if RAIL_IOS_PUSH
using System.Diagnostics;
using Firebase.CloudMessaging;
using Foundation;
using UIKit;
using UserNotifications;

namespace Rail.Maui;

internal sealed class IosPushNotifications : UNUserNotificationCenterDelegate, IMessagingDelegate
{
    private const string Topic = "rail-announcements-ios";
    private bool checkingPermission;
    private bool registeringWithApns;
    private bool hasApnsToken;
    private string? subscribingToken;
    private string? subscribedToken;
    private NSObject? activationObserver;

    public void Start(UIApplication application)
    {
        Firebase.Core.App.Configure();
        Messaging.SharedInstance.Delegate = this;
        UNUserNotificationCenter.Current.Delegate = this;
        activationObserver = UIApplication.Notifications.ObserveDidBecomeActive(
            (_, _) => CheckPermission(application));
        CheckPermission(application);
    }

    private void CheckPermission(UIApplication application)
    {
        if (checkingPermission)
            return;

        checkingPermission = true;
        var center = UNUserNotificationCenter.Current;
        center.GetNotificationSettings(settings => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (settings.AuthorizationStatus == UNAuthorizationStatus.NotDetermined)
            {
                center.RequestAuthorization(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound,
                    (granted, error) => MainThread.BeginInvokeOnMainThread(() =>
                    {
                        checkingPermission = false;
                        if (error != null)
                            Trace.TraceWarning("Rail notification permission request failed ({0}:{1}).", error.Domain, error.Code);
                        if (granted)
                            RegisterOrSubscribe(application);
                    }));
                return;
            }

            checkingPermission = false;
            if (settings.AuthorizationStatus == UNAuthorizationStatus.Authorized)
                RegisterOrSubscribe(application);
        }));
    }

    private void RegisterOrSubscribe(UIApplication application)
    {
        if (hasApnsToken)
        {
            SubscribeIfReady();
        }
        else if (!registeringWithApns)
        {
            registeringWithApns = true;
            application.RegisterForRemoteNotifications();
        }
    }

    public void Registered(NSData deviceToken)
    {
        registeringWithApns = false;
        Messaging.SharedInstance.ApnsToken = deviceToken;
        hasApnsToken = true;
        SubscribeIfReady();
    }

    public void RegistrationFailed(NSError error)
    {
        registeringWithApns = false;
        Trace.TraceWarning("Rail APNs registration failed ({0}:{1}).", error.Domain, error.Code);
    }

    [Export("messaging:didReceiveRegistrationToken:")]
    public void DidReceiveRegistrationToken(Messaging messaging, string? token) =>
        MainThread.BeginInvokeOnMainThread(SubscribeIfReady);

    private void SubscribeIfReady()
    {
        if (!hasApnsToken)
            return;

        var messaging = Messaging.SharedInstance;
        var token = messaging.FcmToken;
        if (string.IsNullOrEmpty(token) || subscribingToken != null || token == subscribedToken)
            return;

        subscribingToken = token;
        messaging.Subscribe(Topic, error => MainThread.BeginInvokeOnMainThread(() =>
        {
            subscribingToken = null;
            if (error == null)
                subscribedToken = token;
            else
                Trace.TraceWarning("Rail iOS push subscription failed ({0}:{1}).", error.Domain, error.Code);

            if (messaging.FcmToken != token)
                SubscribeIfReady();
        }));
    }

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification,
        Action<UNNotificationPresentationOptions> completionHandler) =>
        completionHandler(UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List |
                          UNNotificationPresentationOptions.Sound);

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response,
        Action completionHandler) =>
        completionHandler();
}
#endif
