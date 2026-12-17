namespace CutPro;

/// <summary>Finds <c>ffmpeg</c> / <c>ffprobe</c> on PATH (and common install locations) on any OS.</summary>
public static class FfmpegLocator
{
    public sealed record Tools(string? Ffmpeg, string? Ffprobe)
    {
        public bool Ok => !string.IsNullOrEmpty(Ffmpeg) && !string.IsNullOrEmpty(Ffprobe);
    }

    public static Tools Find()
    {
        string? ffmpeg = FindExe("ffmpeg");
        string? ffprobe = FindExe("ffprobe");
        return new Tools(ffmpeg, ffprobe);
    }

    public static string? FindExe(string name)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        var sep = OperatingSystem.IsWindows() ? ';' : ':';
        var exts = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat", "" } : new[] { "" };
        foreach (var dir in pathEnv.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var ext in exts)
            {
                var candidate = Path.Combine(dir, name + ext);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        }
        // Common non-PATH installs (optional; never required)
        if (OperatingSystem.IsMacOS())
        {
            foreach (var dir in new[] { "/opt/homebrew/bin", "/usr/local/bin" })
            {
                var c = Path.Combine(dir, name);
                if (File.Exists(c)) return c;
            }
        }
        if (OperatingSystem.IsLinux())
        {
            foreach (var dir in new[] { "/usr/bin", "/usr/local/bin", "/snap/bin" })
            {
                var c = Path.Combine(dir, name);
                if (File.Exists(c)) return c;
            }
        }
        return null;
    }
}
