namespace CutPro;

/// <summary>
/// Cross-platform application data roots. The Windows WPF app historically used
/// <c>%APPDATA%\CutPro</c> and <c>%LOCALAPPDATA%\CutPro</c>; this helper keeps those paths on Windows
/// and maps to XDG / macOS Application Support elsewhere so a non-Windows shell can store settings
/// without inventing a second layout.
/// </summary>
public static class AppPaths
{
    public const string ProductFolder = "CutPro";

    /// <summary>Roaming-style settings (themes, presets, accounts). Windows: %APPDATA%\CutPro.</summary>
    public static string Roaming
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductFolder);
            if (OperatingSystem.IsMacOS())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", ProductFolder);
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductFolder);
            // Linux / other: XDG_CONFIG_HOME or ~/.config
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (!string.IsNullOrWhiteSpace(xdg))
                return Path.Combine(xdg, ProductFolder);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", ProductFolder);
        }
    }

    /// <summary>Local caches (scrub, audio, models, textures). Windows: %LOCALAPPDATA%\CutPro.</summary>
    public static string Local
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductFolder);
            if (OperatingSystem.IsMacOS())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", ProductFolder);
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductFolder, "cache");
            var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            if (!string.IsNullOrWhiteSpace(xdg))
                return Path.Combine(xdg, ProductFolder);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", ProductFolder);
        }
    }

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Roaming);
        Directory.CreateDirectory(Local);
    }
}
