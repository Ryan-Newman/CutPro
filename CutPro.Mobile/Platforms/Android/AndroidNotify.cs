using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;

namespace CutPro.Mobile;

public static partial class Notify
{
    const string Channel = "vedit.autoclip";

    private static partial Task ReadyNativeAsync(string title, string body)
    {
        var ctx = Android.App.Application.Context;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var mgr = (NotificationManager)ctx.GetSystemService(Context.NotificationService)!;
            mgr.CreateNotificationChannel(new NotificationChannel(Channel, "Auto Clip", NotificationImportance.Default));
        }
        var builder = new NotificationCompat.Builder(ctx, Channel)
            .SetContentTitle(title)
            .SetContentText(body)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetAutoCancel(true);
        NotificationManagerCompat.From(ctx).Notify(42, builder.Build());
        return Task.CompletedTask;
    }
}
