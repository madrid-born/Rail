using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;

namespace Rail.Maui.WinUI;

internal static class GoogleBrowserReturn
{
    private static AppInstance? activationOwner;
    private static string? pendingSession;
    private static long expiresAt;

    public static void Listen(string sessionId)
    {
        if (activationOwner is null && AppInfo.Current.PackagingModel == AppPackagingModel.Unpackaged)
            ActivationRegistrationManager.RegisterForProtocolActivation(AuthenticationBridge.GoogleCallbackScheme, "", "Rail", "");
        var owner = AppInstance.FindOrRegisterForKey(Key(sessionId));
        if (!owner.IsCurrent)
            throw new InvalidOperationException("Another Rail window owns this Google sign-in.");
        if (activationOwner is not null) activationOwner.Activated -= OnActivated;
        activationOwner = owner;
        activationOwner.Activated += OnActivated;
        pendingSession = sessionId;
        expiresAt = Environment.TickCount64 + (long)TimeSpan.FromMinutes(5).TotalMilliseconds;
    }

    public static async Task<bool> ForwardActivationAsync()
    {
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        if (ReadSession(activation) is not { } sessionId) return false;
        var owner = AppInstance.GetInstances().FirstOrDefault(instance => instance.Key == Key(sessionId));
        if (owner is { IsCurrent: false })
        {
            AllowSetForegroundWindow(owner.ProcessId);
            await owner.RedirectActivationToAsync(activation);
        }
        return true;
    }

    private static void OnActivated(object? sender, AppActivationArguments activation)
    {
        var sessionId = ReadSession(activation);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (sessionId is null || pendingSession != sessionId || Environment.TickCount64 >= expiresAt) return;
            pendingSession = null;
            if (Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window)
                return;
            if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
                presenter.Restore();
            window.Activate();
            SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        });
    }

    private static string Key(string sessionId) => $"Rail.Google.{sessionId}";

    private static string? ReadSession(AppActivationArguments activation)
    {
        const string prefix = "/complete/";
        if (activation.Kind != ExtendedActivationKind.Protocol || activation.Data is not IProtocolActivatedEventArgs args ||
            args.Uri.Scheme != AuthenticationBridge.GoogleCallbackScheme || args.Uri.Host != "google" ||
            !args.Uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
            return null;
        var id = args.Uri.AbsolutePath[prefix.Length..];
        return AuthenticationBridge.IsGoogleSessionId(id) ? id : null;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr windowHandle);
}
