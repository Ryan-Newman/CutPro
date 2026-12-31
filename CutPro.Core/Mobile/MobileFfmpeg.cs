using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace CutPro;

/// <summary>Probe, thumbnail and export helpers that call ffmpeg/ffprobe when those programs exist (desktop, CI, optional sideload).</summary>
public static class MobileFfmpeg
{
    public static async Task<MobileMedia?> ProbeAsync(string path, string? thumbDir = null, CancellationToken ct = default)
    {
        var tools = FfmpegLocator.Find();
        if (tools.Ffprobe == null || !File.Exists(path)) return ProbeByExtension(path);
        var psi = new ProcessStartInfo(tools.Ffprobe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path })
            psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi);
        if (proc == null) return ProbeByExtension(path);
        string json = await proc.StandardOutput.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            var root = doc.RootElement;
            var media = new MobileMedia { Path = path, Name = Path.GetFileName(path) };
            double duration = 0;
            if (root.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("duration", out var d))
                double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out duration);
            bool hasVideo = false, hasAudio = false;
            int w = 0, h = 0;
            if (root.TryGetProperty("streams", out var streams))
            {
                foreach (var s in streams.EnumerateArray())
                {
                    string type = s.TryGetProperty("codec_type", out var ctEl) ? ctEl.GetString() ?? "" : "";
                    if (type == "video")
                    {
                        hasVideo = true;
                        w = s.TryGetProperty("width", out var ww) ? ww.GetInt32() : w;
                        h = s.TryGetProperty("height", out var hh) ? hh.GetInt32() : h;
                    }
                    if (type == "audio") hasAudio = true;
                }
            }
            media.Duration = duration;
            media.Width = w;
            media.Height = h;
            media.HasAudio = hasAudio;
            media.Kind = !hasVideo ? MobileMediaKind.Audio : duration < 0.05 && IsImage(path) ? MobileMediaKind.Image : IsImage(path) ? MobileMediaKind.Image : MobileMediaKind.Video;
            if (media.Kind == MobileMediaKind.Image && media.Duration <= 0) media.Duration = 3;
            if (thumbDir != null && tools.Ffmpeg != null && media.Kind != MobileMediaKind.Audio)
            {
                Directory.CreateDirectory(thumbDir);
                media.ThumbnailPath = Path.Combine(thumbDir, media.Id + ".jpg");
                await RunAsync(tools.Ffmpeg, new[] { "-y", "-v", "error", "-ss", "0.2", "-i", path, "-frames:v", "1", "-vf", "scale=320:-2", media.ThumbnailPath }, ct);
            }
            return media;
        }
        catch
        {
            return ProbeByExtension(path);
        }
    }

    public static MobileMedia ProbeByExtension(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        bool image = ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".heic";
        bool audio = ext is ".mp3" or ".wav" or ".aac" or ".m4a" or ".flac" or ".ogg" or ".opus";
        return new MobileMedia
        {
            Path = path,
            Name = Path.GetFileName(path),
            Kind = image ? MobileMediaKind.Image : audio ? MobileMediaKind.Audio : MobileMediaKind.Video,
            Duration = image ? 3 : 0,
            HasAudio = audio || !image,
        };
    }

    public static bool IsImage(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".heic";
    }

    public static async Task ExportAsync(MobileProject project, string outputPath, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var tools = FfmpegLocator.Find();
        if (tools.Ffmpeg == null) throw new InvalidOperationException("ffmpeg was not found on this device.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        string? font = FindFont();
        bool burnText = await HasFilterAsync(tools.Ffmpeg, "drawtext", ct);
        var plan = MobileExportPlan.Build(project, outputPath, font, burnText);
        progress?.Report(0.05);
        await RunAsync(tools.Ffmpeg, plan.Arguments, ct);
        progress?.Report(1);
        if (!File.Exists(outputPath) || new FileInfo(outputPath).Length < 32)
            throw new InvalidOperationException("ffmpeg export produced no file.");
    }

    public static async Task<byte[]?> GrabRgbAsync(string ffmpeg, string path, double seconds, int width, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(ffmpeg) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-v", "error", "-ss", seconds.ToString("0.###", CultureInfo.InvariantCulture), "-i", path, "-frames:v", "1", "-vf", $"scale={width}:-2", "-f", "rawvideo", "-pix_fmt", "rgb24", "pipe:1" })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return null;
        using var ms = new MemoryStream();
        await p.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        await p.WaitForExitAsync(ct);
        return ms.Length > 0 ? ms.ToArray() : null;
    }

    public static string? FindFont()
    {
        string[] candidates =
        {
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
            "/System/Library/Fonts/Supplemental/Arial.ttf",
            "C:\\Windows\\Fonts\\arial.ttf",
            "/system/fonts/Roboto-Regular.ttf",
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public static async Task<bool> HasFilterAsync(string ffmpeg, string name, CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo(ffmpeg) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-filters");
            using var p = Process.Start(psi);
            if (p == null) return false;
            string output = await p.StandardOutput.ReadToEndAsync(ct) + await p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            return output.Contains(" " + name + " ", StringComparison.Ordinal) || output.Contains(name, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    static async Task RunAsync(string exe, IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start " + exe);
        string err = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? $"{exe} exited {p.ExitCode}" : err.Trim());
    }
}
