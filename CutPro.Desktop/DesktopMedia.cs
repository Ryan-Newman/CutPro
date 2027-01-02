using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CutPro;

namespace CutPro.Desktop;

sealed record DesktopMediaInfo(string Path, string Name, double Duration, int Width, int Height, string? ThumbnailPath)
{
    public string DurationLabel
    {
        get
        {
            int total = Math.Max(0, (int)Math.Round(Duration));
            return $"{total / 60}:{total % 60:00}";
        }
    }

    public string ResolutionLabel => Width > 0 && Height > 0 ? $"{Width}×{Height}" : "Resolution unknown";
}

/// <summary>Duration, display size, and a real frame grab for an imported video.</summary>
static class DesktopMedia
{
    public static DesktopMediaInfo Probe(string path)
    {
        string name = Path.GetFileName(path);
        double duration = 1;
        int width = 0, height = 0;
        var fp = FfmpegLocator.Find().Ffprobe;
        if (fp != null)
        {
            try
            {
                var psi = Start(fp);
                foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path })
                    psi.ArgumentList.Add(a);
                using var p = Process.Start(psi);
                if (p != null)
                {
                    string json = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(20000);
                    if (json.Length > 0)
                        ReadProbe(json, ref duration, ref width, ref height);
                }
            }
            catch { }
        }
        if (duration <= 0) duration = DesktopOpenQueue.ProbeDuration(path);
        string? thumb = WriteThumbnail(path, duration);
        if (thumb != null) thumb = MatchDisplayAspect(thumb, width, height);
        return new DesktopMediaInfo(path, name, duration, width, height, thumb);
    }

    public static string? WriteThumbnail(string path, double duration)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null || !File.Exists(path)) return null;
        try
        {
            string dir = Path.Combine(AppPaths.Local, "DesktopThumbs");
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, ThumbName(path) + ".png");
            double at = duration > 1.2 ? Math.Min(1.0, duration * 0.15) : Math.Max(0, duration * 0.3);
            var psi = Start(ff);
            foreach (var a in new[]
            {
                "-y", "-v", "error", "-nostdin",
                "-i", path,
                // Seek after the input so ffmpeg still applies the display rotation.
                "-ss", at.ToString("0.###", CultureInfo.InvariantCulture),
                "-frames:v", "1",
                "-vf", "scale=320:320:force_original_aspect_ratio=decrease",
                dest,
            })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return null;
            p.StandardError.ReadToEnd();
            p.WaitForExit(20000);
            return File.Exists(dest) && new FileInfo(dest).Length > 200 ? dest : null;
        }
        catch { return null; }
    }

    public static (int Width, int Height) ImageSize(string png)
    {
        var fp = FfmpegLocator.Find().Ffprobe;
        if (fp == null || !File.Exists(png)) return (0, 0);
        try
        {
            var psi = Start(fp);
            foreach (var a in new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height", "-of", "csv=p=0", png })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return (0, 0);
            string text = p.StandardOutput.ReadToEnd().Trim();
            p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            var parts = text.Split(',');
            if (parts.Length >= 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h))
                return (w, h);
        }
        catch { }
        return (0, 0);
    }

    static string MatchDisplayAspect(string png, int displayW, int displayH)
    {
        if (displayW < 2 || displayH < 2) return png;
        var (w, h) = ImageSize(png);
        if (w < 2 || h < 2) return png;
        bool displayPortrait = displayH > displayW;
        bool thumbPortrait = h > w;
        if (displayPortrait == thumbPortrait) return png;
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null) return png;
        string rotated = Path.Combine(Path.GetDirectoryName(png)!, Path.GetFileNameWithoutExtension(png) + "-display.png");
        try
        {
            var psi = Start(ff);
            // A phone clip can report portrait display size while the decoded frame is still sideways.
            string turn = displayPortrait ? "transpose=1" : "transpose=2";
            foreach (var a in new[] { "-y", "-v", "error", "-i", png, "-vf", turn, rotated })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return png;
            p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return File.Exists(rotated) ? rotated : png;
        }
        catch { return png; }
    }

    public static int CountColors(string png, int limit = 4000)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null || !File.Exists(png)) return 0;
        try
        {
            var psi = Start(ff);
            foreach (var a in new[] { "-v", "error", "-i", png, "-vf", "scale=80:45", "-f", "rawvideo", "-pix_fmt", "rgb24", "-" })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return 0;
            using var ms = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(ms);
            p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            var buf = ms.ToArray();
            var seen = new HashSet<int>();
            for (int i = 0; i + 2 < buf.Length && seen.Count < limit; i += 3)
                seen.Add(buf[i] | (buf[i + 1] << 8) | (buf[i + 2] << 16));
            return seen.Count;
        }
        catch { return 0; }
    }

    static void ReadProbe(string json, ref double duration, ref int width, ref int height)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("format", out var format)
            && format.TryGetProperty("duration", out var durEl)
            && double.TryParse(durEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var dur)
            && dur > 0)
            duration = dur;
        if (!root.TryGetProperty("streams", out var streams)) return;
        foreach (var stream in streams.EnumerateArray())
        {
            if (!stream.TryGetProperty("codec_type", out var kind) || kind.GetString() != "video") continue;
            if (stream.TryGetProperty("width", out var w)) width = w.GetInt32();
            if (stream.TryGetProperty("height", out var h)) height = h.GetInt32();
            int rotation = 0;
            if (stream.TryGetProperty("tags", out var tags) && tags.TryGetProperty("rotate", out var rot)
                && int.TryParse(rot.GetString(), out var tagged))
                rotation = tagged;
            if (stream.TryGetProperty("side_data_list", out var sides))
            {
                foreach (var side in sides.EnumerateArray())
                {
                    if (side.TryGetProperty("rotation", out var r))
                        rotation = r.GetInt32();
                }
            }
            if (Math.Abs(rotation) % 180 == 90)
                (width, height) = (height, width);
            break;
        }
    }

    static string ThumbName(string path)
    {
        var info = new FileInfo(path);
        string key = "v2|" + path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
    }

    static ProcessStartInfo Start(string exe) => new(exe)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
}
