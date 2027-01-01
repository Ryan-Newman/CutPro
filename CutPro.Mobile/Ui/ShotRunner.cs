using CutPro;

namespace CutPro.Mobile;

/// <summary>Walks every main screen for CI screenshots. Activated by VEDIT_SHOTS=1.</summary>
public static class ShotRunner
{
    public static bool Active =>
        Environment.GetEnvironmentVariable("VEDIT_SHOTS") == "1"
        || Preferences.Default.Get("vedit.shots", false)
        || LaunchFlag("VEDIT_SHOTS");

    static bool LaunchFlag(string key)
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-" + key || args[i] == key) return true;
                if (args[i].StartsWith(key + "=", StringComparison.Ordinal)) return args[i].EndsWith("1");
            }
        }
        catch { }
        return false;
    }

    static string LaunchValue(string key, string fallback)
    {
        var env = Environment.GetEnvironmentVariable(key);
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (key == "VEDIT_LAYOUT")
        {
            var pref = Preferences.Default.Get("vedit.shotLayout", "");
            if (!string.IsNullOrWhiteSpace(pref)) return pref;
        }
        if (key == "VEDIT_MODE")
        {
            var pref = Preferences.Default.Get("vedit.shotMode", "");
            if (!string.IsNullOrWhiteSpace(pref)) return pref;
        }
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-" + key || args[i] == key) return args[i + 1];
            foreach (var a in args)
                if (a.StartsWith(key + "=", StringComparison.Ordinal)) return a[(key.Length + 1)..];
        }
        catch { }
        return fallback;
    }

    public static string OutDir =>
        Environment.GetEnvironmentVariable("VEDIT_SHOT_DIR")
        ?? Path.Combine(FileSystem.AppDataDirectory, "shots");

    static readonly (AppScreen screen, string name)[] Screens =
    {
        (AppScreen.Home, "home"),
        (AppScreen.Picker, "picker"),
        (AppScreen.Editor, "editor"),
        (AppScreen.Captions, "captions"),
        (AppScreen.ClipSetup, "setup"),
        (AppScreen.Processing, "processing"),
        (AppScreen.Results, "results"),
        (AppScreen.Export, "export"),
    };

    public static void Attach(RootPage page)
    {
        var layout = DesignTokens.ParseLayout(LaunchValue("VEDIT_LAYOUT", Preferences.Default.Get("vedit.shotLayout", "C")));
        var mode = DesignTokens.ParseMode(LaunchValue("VEDIT_MODE", Preferences.Default.Get("vedit.shotMode", "dark")));
        ThemeService.Store.Layout = layout;
        ThemeService.Store.Mode = mode;
        ThemeService.Store.FirstRunDone = layout != MobileLayoutKind.ClipFirst;
        page.VmSet();
    }

    public static async Task RunIfRequested(RootPage page)
    {
        if (!Active) return;
        Directory.CreateDirectory(OutDir);
        var layout = ThemeService.Store.Layout;
        var mode = ThemeService.Store.Mode;
        string prefix = $"{layout}_{mode}";
        foreach (var (screen, name) in Screens)
        {
            RootPage.Vm.ShowGrid = screen == AppScreen.Results && layout != MobileLayoutKind.ClipFirst;
            if (screen == AppScreen.Processing)
            {
                RootPage.Vm.ClipProgress.Fraction = 0.62;
                RootPage.Vm.ClipProgress.Found = RootPage.Vm.Project.Shorts.Take(2).ToList();
            }
            try
            {
                if (screen == AppScreen.Editor)
                    RootPage.Vm.Time = 1.0;
                RootPage.Vm.Go(screen);
                page.Rebuild();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutDir, $"{prefix}_{name}.error.txt"), ex.ToString());
            }
            await Task.Delay(screen is AppScreen.Editor ? 2400 : screen is AppScreen.Captions or AppScreen.Results or AppScreen.Export ? 1800 : 900);
            try
            {
                // Android can hand back an earlier screen until the new layout has painted twice.
                byte[]? stable = await CaptureStableAsync();
                if (stable != null)
                {
                    string path = Path.Combine(OutDir, $"{prefix}_{name}.png");
                    await File.WriteAllBytesAsync(path, stable);
                }
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(OutDir, $"{prefix}_{name}.error.txt"), ex.ToString());
            }
        }
        File.WriteAllText(Path.Combine(OutDir, $"{prefix}_DONE"), "ok");
    }

    static async Task<byte[]?> CaptureStableAsync()
    {
        byte[]? previous = null;
        for (int i = 0; i < 8; i++)
        {
            var shot = await Screenshot.Default.CaptureAsync().WaitAsync(TimeSpan.FromSeconds(8));
            if (shot == null) continue;
            await using var src = await shot.OpenReadAsync();
            using var ms = new MemoryStream();
            await src.CopyToAsync(ms);
            byte[] current = ms.ToArray();
            if (previous != null && previous.AsSpan().SequenceEqual(current))
                return current;
            previous = current;
            await Task.Delay(400);
        }
        return previous;
    }
}

public partial class RootPage
{
    public void VmSet()
    {
        Vm.SetLayout(ThemeService.Store.Layout);
        Vm.SetMode(ThemeService.Store.Mode);
        Rebuild();
    }
}
