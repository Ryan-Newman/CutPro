using Avalonia.Platform.Storage;

namespace CutPro.Desktop;

/// <summary>Files opened from Finder, the Dock, or the command line, held until first-run windows close.</summary>
sealed class DesktopOpenQueue
{
    readonly List<string> pending = [];
    int blockers;

    public bool Blocked => blockers > 0;
    public IReadOnlyList<string> Pending => pending;

    public void Block() => blockers++;

    public void Unblock()
    {
        if (blockers > 0) blockers--;
    }

    public void Offer(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        if (!pending.Contains(path, StringComparer.Ordinal))
            pending.Add(path);
    }

    public List<string> TakeReady()
    {
        if (Blocked || pending.Count == 0) return [];
        var ready = pending.ToList();
        pending.Clear();
        return ready;
    }

    public static string? LocalPath(IStorageItem item)
    {
        try
        {
            var local = item.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(local)) return local;
        }
        catch { }
        try
        {
            if (item.Path.IsFile) return item.Path.LocalPath;
        }
        catch { }
        return null;
    }

    public static bool IsMedia(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".mov", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".m4v", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".mkv", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".avi", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".webm", StringComparison.OrdinalIgnoreCase);
    }

    public static double ProbeDuration(string path)
    {
        var fp = CutPro.FfmpegLocator.Find().Ffprobe;
        if (fp == null) return 1;
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(fp)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in new[] { "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path })
                psi.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return 1;
            string text = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(15000);
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dur) && dur > 0)
                return dur;
        }
        catch { }
        return 1;
    }
}
