#if !IOS && !ANDROID
namespace CutPro.Mobile;

public static partial class Notify
{
    private static partial Task ReadyNativeAsync(string title, string body) => Task.CompletedTask;
}
#endif
