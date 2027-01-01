namespace CutPro.Mobile;

public static partial class Notify
{
    public static Task ReadyAsync(string title, string body) => ReadyNativeAsync(title, body);
    private static partial Task ReadyNativeAsync(string title, string body);
}
