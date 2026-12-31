namespace CutPro;

/// <summary>Host / OS facts for the cross-platform scaffold and diagnostics.</summary>
public static class RuntimeHost
{
    public static string OsLabel =>
        OperatingSystem.IsAndroid() ? "Android" :
        OperatingSystem.IsIOS() ? "iOS" :
        OperatingSystem.IsWindows() ? "Windows" :
        OperatingSystem.IsMacOS() ? "macOS" :
        OperatingSystem.IsLinux() ? "Linux" : "Other";

    public static string Framework => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;

    public static string Arch => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();

    /// <summary>True when this process can host the shipping WPF editor (Windows only today).</summary>
    public static bool ShippingEditorAvailable => OperatingSystem.IsWindows();

    public static string Summary()
    {
        var tools = FfmpegLocator.Find();
        return $"{AppInfo.Name} {AppInfo.Version} · {OsLabel}/{Arch} · {Framework}"
            + $" · ffmpeg={(tools.Ffmpeg ?? "not found")}"
            + $" · editor={(ShippingEditorAvailable ? "WPF CutPro.exe" : OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ? "V-Edit Mobile" : "scaffold only (Avalonia Desktop)")}";
    }
}
