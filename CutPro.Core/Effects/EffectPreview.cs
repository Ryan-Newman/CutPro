using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace CutPro;

/// <summary>One preview frame of a library item on the user's clip. Native items use Skia; gaps use the ffmpeg template.</summary>
public static class EffectPreview
{
    // short-portrait.mp4 burns in a title from about 22.4s to 25.5s. Card clips stay on the clean picture after that.
    public const double CleanStart = 26;
    public const double CleanStartB = 32;

    public static byte[]? Bgra(EffectDef item, string clipPath, double time, int width, int height, string? clipB = null)
    {
        if (string.IsNullOrWhiteSpace(clipPath) || !File.Exists(clipPath) || width < 2 || height < 2) return null;
        width &= ~1;
        height &= ~1;
        try
        {
            var (a, b) = CardSources(clipPath, clipB);
            if (item.VeffectStatus == "native" && LoadVeffect(item) is { } doc)
                return Native(doc, a, b, time, width, height);
            return Ffmpeg(item, a, b, time, width, height);
        }
        catch
        {
            return CardFrame(clipPath, time, width, height);
        }
    }

    public const double PreviewClipDur = 3;

    public static double SampleTime(EffectDef item) => PreviewTime(item, 0.5);

    /// <summary>Map a 0..1 scrub across the moment where the effect is visible. Gap transitions cut at clipDur - duration.</summary>
    public static double PreviewTime(EffectDef item, double unit)
    {
        unit = Math.Clamp(unit, 0, 1);
        if (item.VeffectStatus == "native" && EffectLibrary.LoadVeffect(item.Id) is { } doc)
        {
            double end = Math.Max(0.1, doc.Canvas.Duration);
            if (item.Category is "title" or "text-animation" or "sticker") end = Math.Min(end, 2.0);
            return Math.Clamp(end * unit, 0.05, Math.Max(0.05, doc.Canvas.Duration - 0.05));
        }
        if (item.Inputs == 2)
        {
            double d = item.DurationDefault ?? 0.6;
            double off = Math.Max(0, PreviewClipDur - d);
            return off + d * Math.Clamp(unit, 0.08, 0.92);
        }
        if (item.Category is "title" or "text-animation" or "sticker" or "caption-style") return 0.4 + 1.6 * unit;
        return 0.3 + 1.4 * unit;
    }

    /// <summary>16:9 card sources cropped from the picture band, starting on a frame with no burned-in title text.</summary>
    public static (string A, string B) CardSources(string clipPath, string? clipB = null)
    {
        string a = PrepareCardClip(clipPath, CleanStart, "a");
        string b = PrepareCardClip(clipB ?? clipPath, clipB == null ? CleanStartB : CleanStart, "b");
        return (a, b);
    }

    public static byte[]? CardFrame(string clipPath, double time, int width, int height)
    {
        var (a, _) = CardSources(clipPath, null);
        return FrameGrab.Bgra(a, time, width, height);
    }

    static VEffectDoc? LoadVeffect(EffectDef item) => EffectLibrary.LoadVeffect(item.Id);

    static byte[]? Native(VEffectDoc doc, string clipA, string clipB, double time, int width, int height)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clip"] = clipA,
            ["clipA"] = clipA,
            ["clipB"] = clipB,
        };
        // Render the portrait composition, then take the mockup 16:9 crop so the card is filled, not letterboxed.
        int rh = Math.Max(height, (int)Math.Round(width * doc.Canvas.H / (double)Math.Max(1, doc.Canvas.W))) & ~1;
        int rw = width;
        using var bmp = VEffectExport.PreviewFrame(doc, sources, time, rw, rh);
        var full = VEffectPixels.Bgra(bmp);
        // Card sources are 16:9, so a portrait composition letterboxes them. Crop that picture band.
        int picH = Math.Min(rh, (int)Math.Round(rw * 9 / 16.0)) & ~1;
        int y0 = Math.Max(0, (rh - picH) / 2);
        double textY = doc.Layers.Where(l => l.Type == "text" && l.Transform.Position.Value.Length > 1).Select(l => l.Transform.Position.Value[1]).DefaultIfEmpty(-1).Max();
        if (textY >= 0)
        {
            int anchor = (int)Math.Round(textY / Math.Max(1, doc.Canvas.H) * rh);
            y0 = Math.Clamp(anchor - picH + Math.Max(16, picH / 8), 0, Math.Max(0, rh - picH));
        }
        var band = new byte[rw * picH * 4];
        for (int y = 0; y < picH; y++)
            Buffer.BlockCopy(full, (y0 + y) * rw * 4, band, y * rw * 4, rw * 4);
        if (picH == height && rw == width) return band;
        return ScaleBgra(band, rw, picH, width, height);
    }

    static byte[]? Ffmpeg(EffectDef item, string clipA, string clipB, double time, int width, int height)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null || string.IsNullOrWhiteSpace(item.Ffmpeg) && !item.IsGenerated) return FrameGrab.Bgra(clipA, time, width, height);

        string work = Path.Combine(Path.GetTempPath(), "vedit-effect-preview", item.Id);
        Directory.CreateDirectory(work);
        string lutDir = Path.Combine(work, "luts");
        Directory.CreateDirectory(lutDir);
        if (item.Category == "color-look" && item.LutOps is { ValueKind: JsonValueKind.Array } ops)
            LookLut.WriteCubeFile(Path.Combine(lutDir, item.Id + ".cube"), item.Name, ops);

        string tf1 = Path.Combine(work, "t1.txt");
        string tf2 = Path.Combine(work, "t2.txt");
        var sample = item.SampleText ?? item.Texts?.Select(t => t.Default).ToArray() ?? ["PEACE, BE STILL", "Mark 4:39 KJV"];
        File.WriteAllText(tf1, sample.ElementAtOrDefault(0) is { Length: > 0 } s0 ? s0 : "PEACE, BE STILL");
        File.WriteAllText(tf2, sample.ElementAtOrDefault(1) is { Length: > 0 } s1 ? s1 : "Mark 4:39 KJV");

        var vals = EffectTemplate.Defaults(item, width, height, 30, 3, lutDir, tf1, tf2);
        string tmpl = item.IsGenerated
            ? EffectGenerators.Build(item, File.ReadAllText(tf1),
                item.Params.FirstOrDefault(p => p.Key == "cps")?.DefaultNumber(22) ?? 22,
                item.Params.FirstOrDefault(p => p.Key == "wps")?.DefaultNumber(3) ?? 3)
            : item.Ffmpeg;
        string graph = EffectTemplate.Substitute(tmpl, vals);

        string scaled = graph.Contains("[v]")
            ? graph + $";[v]scale={width}:{height}:force_original_aspect_ratio=increase,crop={width}:{height}[vout]"
            : graph;
        string map = graph.Contains("[v]") ? "[vout]" : "[v]";
        var args = new List<string> { "-v", "error", "-i", clipA };
        if (item.Inputs == 2) { args.Add("-i"); args.Add(clipB); }
        args.AddRange(["-filter_complex", scaled, "-map", map, "-ss", time.ToString("0.###", CultureInfo.InvariantCulture), "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "bgra", "-"]);

        var psi = new ProcessStartInfo(ff)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = work,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return null;
        using var ms = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(ms);
        p.StandardError.ReadToEnd();
        p.WaitForExit(20000);
        var bytes = ms.ToArray();
        return bytes.Length >= width * height * 4 ? bytes : null;
    }

    static byte[] ScaleBgra(byte[] src, int sw, int sh, int dw, int dh)
    {
        using var from = VEffectPixels.FromBgra(src, sw, sh);
        using var to = from.Resize(new SKImageInfo(dw, dh), SKFilterQuality.Medium) ?? from;
        return VEffectPixels.Bgra(to);
    }

    static string[] CardEncodeArgs(string ffmpeg)
    {
        try
        {
            var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-encoders");
            using var p = Process.Start(psi);
            string listing = (p?.StandardOutput.ReadToEnd() ?? "") + (p?.StandardError.ReadToEnd() ?? "");
            p?.WaitForExit(8000);
            if (listing.Contains("libx264", StringComparison.Ordinal))
                return ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"];
            if (listing.Contains("h264_videotoolbox", StringComparison.Ordinal))
                return ["-c:v", "h264_videotoolbox", "-pix_fmt", "yuv420p"];
        }
        catch { }
        return ["-c:v", "mpeg4", "-q:v", "3", "-pix_fmt", "yuv420p"];
    }

    static string PrepareCardClip(string clipPath, double start, string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), "vedit-card-clips");
        Directory.CreateDirectory(dir);
        string dest = Path.Combine(dir, tag + "-" + start.ToString("0", CultureInfo.InvariantCulture) + "-" + Math.Abs(clipPath.GetHashCode()).ToString("x") + ".mp4");
        if (File.Exists(dest) && new FileInfo(dest).Length > 1000) return dest;
        var ff = FfmpegLocator.Find().Ffmpeg ?? "ffmpeg";
        var band = PictureBand(clipPath, start);
        string vf = band == null
            ? "scale=640:360:force_original_aspect_ratio=increase,crop=640:360"
            : $"crop={band.Value.W}:{band.Value.H}:{band.Value.X}:{band.Value.Y},scale=640:360:force_original_aspect_ratio=increase,crop=640:360";
        var psi = new ProcessStartInfo(ff) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var a in new[] { "-y", "-v", "error", "-ss", start.ToString("0.###", CultureInfo.InvariantCulture), "-t", "3.2", "-i", clipPath, "-vf", vf, "-an" })
            psi.ArgumentList.Add(a);
        foreach (var a in CardEncodeArgs(ff)) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add(dest);
        using var p = Process.Start(psi);
        p?.StandardError.ReadToEnd();
        p?.WaitForExit(20000);
        return File.Exists(dest) ? dest : clipPath;
    }

    static (int X, int Y, int W, int H)? PictureBand(string clipPath, double time)
    {
        if (!ProbeSize(clipPath, out int w, out int h)) return null;
        w &= ~1; h &= ~1;
        var frame = FrameGrab.Bgra(clipPath, time, w, h);
        if (frame == null) return null;
        int top = 0, bot = h - 1;
        bool RowLit(int y)
        {
            int lit = 0;
            for (int x = 0; x < w; x += 4)
            {
                int i = (y * w + x) * 4;
                if (frame[i] + frame[i + 1] + frame[i + 2] > 90) lit++;
            }
            return lit > 8;
        }
        while (top < h - 2 && !RowLit(top)) top++;
        while (bot > top + 2 && !RowLit(bot)) bot--;
        int bh = bot - top + 1;
        if (bh > h * 0.85) return null;
        // Exact 16:9 window inside the picture band.
        int cw = w & ~1;
        int ch = Math.Min(bh, (int)Math.Round(cw * 9 / 16.0)) & ~1;
        int y = top + Math.Max(0, (bh - ch) / 2);
        return (0, y, cw, ch);
    }

    static bool ProbeSize(string path, out int w, out int h)
    {
        w = h = 0;
        var probe = FfmpegLocator.Find().Ffprobe;
        if (probe == null) return false;
        var psi = new ProcessStartInfo(probe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height", "-of", "csv=p=0", path })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return false;
        string line = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(8000);
        var parts = line.Split(',');
        return parts.Length >= 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w > 2 && h > 2;
    }
}
