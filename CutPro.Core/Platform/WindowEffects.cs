using System.Runtime.InteropServices;

namespace CutPro;

public static class WindowEffectsFactory
{
    public static IWindowEffects Create() =>
        OperatingSystem.IsWindows() ? new WindowsWindowEffects() :
        OperatingSystem.IsMacOS() ? new MacWindowEffects() :
        new NullWindowEffects();
}

public sealed class NullWindowEffects : IWindowEffects
{
    public string Backend => "none";
    public bool ReduceTransparency => false;
    public bool ReduceMotion => false;
    public void ApplyChrome(nint windowHandle, bool dark) { }
}

/// <summary>Windows 11 Mica via DwmSetWindowAttribute. Safe no-op when the handle is zero or DWM rejects the attribute.</summary>
public sealed class WindowsWindowEffects : IWindowEffects
{
    const int DwmwaUseImmersiveDarkMode = 20;
    const int DwmwaSystemBackdropType = 38;
    const int DwmsbtMainWindow = 2; // Mica

    public string Backend => "dwm-mica";
    public bool ReduceTransparency => false;
    public bool ReduceMotion => false;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public void ApplyChrome(nint windowHandle, bool dark)
    {
        if (!OperatingSystem.IsWindows() || windowHandle == 0) return;
        int useDark = dark ? 1 : 0;
        DwmSetWindowAttribute(windowHandle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        int mica = DwmsbtMainWindow;
        DwmSetWindowAttribute(windowHandle, DwmwaSystemBackdropType, ref mica, sizeof(int));
    }
}

/// <summary>macOS vibrancy is applied by Avalonia's native chrome; this records the platform and accessibility flags.</summary>
public sealed class MacWindowEffects : IWindowEffects
{
    public string Backend => "macos-vibrancy";
    public bool ReduceTransparency => ReadDefaults("reduceTransparency");
    public bool ReduceMotion => ReadDefaults("reduceMotion");
    public void ApplyChrome(nint windowHandle, bool dark) { }

    static bool ReadDefaults(string key)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("defaults", $"read com.apple.universalaccess {key}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return false;
            string o = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(2000);
            return o is "1" or "true";
        }
        catch { return false; }
    }
}
