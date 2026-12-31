using System.Runtime.InteropServices;

namespace CutPro;

public static class NativeLibraryLoader
{
    public static INativeLibrary Create() => new RuntimeNativeLibrary();
}

/// <summary>Loads VST3 / audio natives through the runtime loader (LoadLibrary, dlopen, dyld).</summary>
public sealed class RuntimeNativeLibrary : INativeLibrary
{
    public string Backend => OperatingSystem.IsWindows() ? "kernel32" : OperatingSystem.IsMacOS() ? "dyld" : "dlopen";

    public nint Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return 0;
        return NativeLibrary.TryLoad(path, out var handle) ? handle : 0;
    }

    public nint Symbol(nint handle, string name)
    {
        if (handle == 0 || string.IsNullOrEmpty(name)) return 0;
        return NativeLibrary.TryGetExport(handle, name, out var addr) ? addr : 0;
    }

    public void Free(nint handle)
    {
        if (handle != 0) NativeLibrary.Free(handle);
    }

    /// <summary>Resolve the binary inside a VST3 bundle on this OS.</summary>
    public static string? Vst3ModulePath(string bundleOrDll)
    {
        if (string.IsNullOrWhiteSpace(bundleOrDll)) return null;
        if (File.Exists(bundleOrDll) && !Directory.Exists(bundleOrDll)) return bundleOrDll;
        if (!Directory.Exists(bundleOrDll)) return null;
        string name = Path.GetFileName(bundleOrDll);
        string[] arches = OperatingSystem.IsWindows()
            ? ["x86_64-win", "arm64-win", "x86-win"]
            : OperatingSystem.IsMacOS()
                ? ["MacOS", "macOS"]
                : ["x86_64-linux", "aarch64-linux"];
        foreach (var arch in arches)
        {
            var dir = Path.Combine(bundleOrDll, "Contents", arch);
            var named = Path.Combine(dir, name);
            if (File.Exists(named)) return named;
            if (!Directory.Exists(dir)) continue;
            var hit = Directory.EnumerateFiles(dir).FirstOrDefault(f =>
                f.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".so", StringComparison.OrdinalIgnoreCase) ||
                !Path.HasExtension(f));
            if (hit != null) return hit;
        }
        return Directory.EnumerateFiles(bundleOrDll, "*", SearchOption.AllDirectories)
            .FirstOrDefault(f => f.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
    }
}
