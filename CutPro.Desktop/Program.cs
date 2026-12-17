using System;
using Avalonia;

namespace CutPro.Desktop;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Headless CI / scripting: no window required.
        if (args.Any(a => a is "--selftest" or "--core-check"))
            return CutPro.CoreSelfTest.Run();

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
