namespace CutPro.Mobile;

/// <summary>Safety net for tap handlers. The screen fixes still have to stand on their own.</summary>
public static class UiGuard
{
    public static Exception? LastError { get; private set; }
    public static Action<Exception>? Present;

    public static void Clear() => LastError = null;

    public static void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) { Report(ex); }
    }

    public static async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Report(ex); }
    }

    public static void Report(Exception ex)
    {
        LastError = ex;
        try
        {
            string path = Path.Combine(FileSystem.AppDataDirectory, "ui-error.log");
            File.AppendAllText(path, DateTime.UtcNow.ToString("o") + "\n" + ex + "\n\n");
        }
        catch { }
        try
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try { Present?.Invoke(ex); }
                catch { }
            });
        }
        catch { }
    }

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Report(ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Report(e.Exception);
            e.SetObserved();
        };
    }
}
