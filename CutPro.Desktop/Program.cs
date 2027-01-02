using System;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;

namespace CutPro.Desktop;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!args.Any(a => a is "--selftest" or "--core-check" or "--layoutshot" or "--open-check" or "--veffectshot"))
            Velopack.VelopackApp.Build().Run();

        if (args.Any(a => a is "--selftest" or "--core-check"))
        {
            int core = CutPro.CoreSelfTest.Run();
            if (args.Contains("--core-check")) return core;
            int ui = EditSelfTest.Run();
            return core == 0 && ui == 0 ? 0 : 1;
        }

        if (args.Length >= 1 && args[0] == "--layoutshot")
        {
            var dir = args.ElementAtOrDefault(1) ?? Path.Combine(Path.GetTempPath(), "vedit-layoutshot");
            return LayoutShot.Run(dir);
        }

        if (args.Length >= 1 && args[0] == "--veffectshot")
        {
            var dir = args.ElementAtOrDefault(1) ?? Path.Combine(Path.GetTempPath(), "vedit-veffectshot");
            return StudioModeWindow.Capture(dir);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    public static AppBuilder BuildHeadlessApp()
        => AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
}

static class LayoutShot
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        BuildHeadless();
        int n = 0;
        foreach (var mac in new[] { false, true })
        foreach (var layout in Enum.GetValues<CutPro.DesktopLayoutKind>())
        foreach (var screen in Enum.GetValues<CutPro.DesktopScreen>())
        {
            var settings = new DesktopSettings { Layout = CutPro.DesktopTokens.StoreLayout(layout), LayoutChosen = true, Theme = "Black & Gold", Mode = "Dark" };
            var win = new MainWindow(settings, mac, screenshot: true);
            win.ApplyShot(layout, screen, CutPro.DesktopThemeMode.Dark, mac, 1280, 800);
            win.Show();
            var bmp = win.CaptureRenderedFrame();
            if (bmp == null) { Console.Error.WriteLine("no frame"); return 1; }
            string plat = mac ? "mac" : "win";
            string name = $"{plat}-{CutPro.DesktopTokens.LayoutLetter(layout)}-{screen}.png";
            bmp.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
            win.Close();
            n++;
        }
        Console.WriteLine($"wrote {n} shots to {dir}");
        return n == 36 ? 0 : 1;
    }

    static void BuildHeadless()
    {
        Program.BuildHeadlessApp().SetupWithoutStarting();
    }
}
