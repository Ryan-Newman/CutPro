using UserNotifications;

namespace CutPro.Mobile;

public static partial class Notify
{
    private static async partial Task ReadyNativeAsync(string title, string body)
    {
        var center = UNUserNotificationCenter.Current;
        await center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
        var content = new UNMutableNotificationContent { Title = title, Body = body, Sound = UNNotificationSound.Default };
        var trigger = UNTimeIntervalNotificationTrigger.CreateTrigger(0.4, false);
        var req = UNNotificationRequest.FromIdentifier(Guid.NewGuid().ToString("N"), content, trigger);
        await center.AddNotificationRequestAsync(req);
    }
}
