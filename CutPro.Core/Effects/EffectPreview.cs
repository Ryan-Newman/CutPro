using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace CutPro;

/// <summary>One preview frame of a library item on the user's clip. Native items use Skia; gaps use the ffmpeg template.</summary>
public static class EffectPreview
{
    public static byte[]? Bgra(EffectDef item, string clipPath, double time, int width, int height, string? clipB = null)
    {
        if (string.IsNullOrWhiteSpace(clipPath) || !File.Exists(clipPath) || width < 2 || height < 2) return null;
        width &= ~1;
        height &= ~1;
        try
        {
            if (item.VeffectStatus == "native" && LoadVeffect(item) is { } doc)
                return Native(doc, clipPath, clipB ?? clipPath, time, width, height);
            return Ffmpeg(item, clipPath, clipB ?? clipPath, time, width, height);
        }
        catch
        {
            return FrameGrab.Bgra(clipPath, time, width, height);
        }
    }

    public static double SampleTime(EffectDef item)
    {
        if (item.VeffectStatus == "native" && EffectLibrary.LoadVeffect(item.Id) is { } doc)
            return Math.Clamp(doc.Canvas.Duration * 0.45, 0.05, Math.Max(0.05, doc.Canvas.Duration - 0.05));
        if (item.Inputs == 2) return 1.5;
        if (item.Category is "title" or "text-animation" or "sticker" or "caption-style") return 1.2;
        return 1.0;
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
        // Fit the composition into the card so titles and lower thirds stay visible.
        double scale = Math.Min(width / (double)doc.Canvas.W, height / (double)doc.Canvas.H);
        int rw = Math.Max(2, (int)Math.Round(doc.Canvas.W * scale)) & ~1;
        int rh = Math.Max(2, (int)Math.Round(doc.Canvas.H * scale)) & ~1;
        using var bmp = VEffectExport.PreviewFrame(doc, sources, time, rw, rh);
        var full = VEffectPixels.Bgra(bmp);
        var fit = new byte[width * height * 4];
        for (int i = 0; i < fit.Length; i += 4) { fit[i] = 8; fit[i + 1] = 8; fit[i + 2] = 8; fit[i + 3] = 255; }
        int x0 = Math.Max(0, (width - rw) / 2);
        int y0 = Math.Max(0, (height - rh) / 2);
        int copyW = Math.Min(rw, width);
        int copyH = Math.Min(rh, height);
        for (int y = 0; y < copyH; y++)
            Buffer.BlockCopy(full, y * rw * 4, fit, ((y0 + y) * width + x0) * 4, copyW * 4);
        return fit;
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

        // Input -ss resets timestamps and would miss effect windows. Decode from the start and take the sample frame.
        // -vf cannot follow -filter_complex, so the scale lives in the graph.
        string scaled = graph.Contains("[v]")
            ? graph + $";[v]scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:black[vout]"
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
}
