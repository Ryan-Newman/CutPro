using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CutPro;

public sealed class EffectRenderRow
{
    public string Id { get; set; } = "";
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public double Sec { get; set; }
}

/// <summary>Renders every library item on a real clip and fails on ffmpeg errors or blank frames.</summary>
public static class EffectRenderCheck
{
    public const int W = 540, H = 960, Fps = 30;
    public const double Clip = 3.0;

    public static int Run(string clipPath, string workDir, TextWriter log, string? ffmpeg = null, string? idPrefix = null)
    {
        ffmpeg ??= FfmpegLocator.Find().Ffmpeg ?? "ffmpeg";
        Directory.CreateDirectory(workDir);
        string a = Path.Combine(workDir, "a.mp4");
        string b = Path.Combine(workDir, "b.mp4");
        Prep(ffmpeg, clipPath, a, 1.0);
        Prep(ffmpeg, clipPath, b, 8.0);
        string lutDir = Path.Combine(workDir, "luts");
        Directory.CreateDirectory(lutDir);
        foreach (var it in EffectLibrary.All.Where(i => i.Category == "color-look" && i.LutOps is { } ops && ops.ValueKind == JsonValueKind.Array))
            LookLut.WriteCubeFile(Path.Combine(lutDir, it.Id + ".cube"), it.Name, it.LutOps!.Value);

        int fail = 0, pass = 0;
        var rows = new List<EffectRenderRow>();
        foreach (var it in EffectLibrary.All)
        {
            if (!string.IsNullOrEmpty(idPrefix) && !it.Id.StartsWith(idPrefix, StringComparison.Ordinal)) continue;
            var row = RenderOne(ffmpeg, it, a, b, lutDir, workDir);
            rows.Add(row);
            if (row.Ok) { pass++; log.WriteLine($"  OK  {it.Id} ({row.Sec:0.00}s)"); }
            else { fail++; log.WriteLine($"FAIL  {it.Id}: {row.Error}"); }
        }
        File.WriteAllText(Path.Combine(workDir, "validation.json"), JsonSerializer.Serialize(rows, EffectJson.Options));
        log.WriteLine($"effects render: {pass} passed, {fail} failed, {pass + fail} items");
        return fail;
    }

    static void Prep(string ffmpeg, string src, string dest, double ss)
    {
        List<string> Args(string[] encode)
        {
            var args = new List<string>
            {
                "-y", "-v", "error", "-ss", ss.ToString(CultureInfo.InvariantCulture), "-t", Clip.ToString(CultureInfo.InvariantCulture),
                "-i", src, "-vf", $"scale={W}:{H}:force_original_aspect_ratio=increase,crop={W}:{H},fps={Fps}",
                "-an",
            };
            args.AddRange(encode);
            args.Add(dest);
            return args;
        }
        var (code, err) = Exec(ffmpeg, Args(EncodeArgs(ffmpeg)), Path.GetDirectoryName(dest)!);
        if ((code != 0 || !string.IsNullOrWhiteSpace(err)) && UseMpeg4Fallback(ffmpeg))
            (code, err) = Exec(ffmpeg, Args(EncodeMpeg4), Path.GetDirectoryName(dest)!);
        if (code != 0 || !string.IsNullOrWhiteSpace(err))
            throw new InvalidOperationException("Could not prepare test clip: " + err);
    }

    static EffectRenderRow RenderOne(string ffmpeg, EffectDef it, string a, string b, string lutDir, string workDir)
    {
        var row = new EffectRenderRow { Id = it.Id };
        var lint = EffectTemplate.Lint(it);
        if (lint.Count > 0) { row.Error = lint[0].Message; return row; }

        string tf1 = Path.Combine(workDir, it.Id + "-1.txt");
        string tf2 = Path.Combine(workDir, it.Id + "-2.txt");
        var sample = it.SampleText ?? it.Texts?.Select(t => t.Default).ToArray() ?? ["PEACE, BE STILL", "Mark 4:39 KJV"];
        File.WriteAllText(tf1, sample.ElementAtOrDefault(0) is { Length: > 0 } s0 ? s0 : "PEACE, BE STILL");
        File.WriteAllText(tf2, sample.ElementAtOrDefault(1) is { Length: > 0 } s1 ? s1 : "Mark 4:39 KJV");

        string graph;
        Dictionary<string, string> vals;
        try
        {
            vals = EffectTemplate.Defaults(it, W, H, Fps, Clip, lutDir, tf1, tf2);
            string tmpl = it.IsGenerated
                ? EffectGenerators.Build(it, File.ReadAllText(tf1),
                    it.Params.FirstOrDefault(p => p.Key == "cps")?.DefaultNumber(22) ?? 22,
                    it.Params.FirstOrDefault(p => p.Key == "wps")?.DefaultNumber(3) ?? 3)
                : it.Ffmpeg;
            graph = EffectTemplate.Substitute(tmpl, vals);
        }
        catch (Exception ex)
        {
            row.Error = ex.Message;
            return row;
        }

        string outp = Path.Combine(workDir, it.Id + ".mp4");
        var args = new List<string> { "-y", "-v", "error", "-i", a };
        if (it.Inputs == 2) { args.Add("-i"); args.Add(b); }
        args.AddRange(["-filter_complex", graph, "-map", "[v]", "-t", Clip.ToString(CultureInfo.InvariantCulture)]);
        int encodeAt = args.Count;
        args.AddRange(EncodeArgs(ffmpeg));
        args.Add(outp);
        var sw = Stopwatch.StartNew();
        var (code, err) = Exec(ffmpeg, args, workDir);
        if ((code != 0 || !string.IsNullOrWhiteSpace(err)) && UseMpeg4Fallback(ffmpeg))
        {
            args.RemoveRange(encodeAt, args.Count - encodeAt);
            args.AddRange(EncodeMpeg4);
            args.Add(outp);
            (code, err) = Exec(ffmpeg, args, workDir);
        }
        row.Sec = sw.Elapsed.TotalSeconds;
        if (code != 0 || !string.IsNullOrWhiteSpace(err))
        {
            row.Error = string.IsNullOrWhiteSpace(err) ? "exit " + code : err.Trim();
            if (row.Error.Length > 400) row.Error = row.Error[^400..];
            return row;
        }

        double[] ts;
        if (it.Inputs == 2 && vals.TryGetValue("D", out var ds) && vals.TryGetValue("OFF", out var offs))
        {
            double d = double.Parse(ds, CultureInfo.InvariantCulture);
            double off = double.Parse(offs, CultureInfo.InvariantCulture);
            ts = [off + d * 0.3, off + d * 0.5, off + d * 0.7];
        }
        else if (it.Category is "title" or "text-animation" or "sticker")
        {
            double at = double.Parse(vals["AT"], CultureInfo.InvariantCulture);
            double len = Math.Min(double.Parse(vals["LEN"], CultureInfo.InvariantCulture), 2.4);
            ts = [at + len * 0.3, at + len * 0.6, at + len * 0.9];
        }
        else if (it.Category == "effect" && vals.ContainsKey("LEN") && vals.ContainsKey("AT"))
        {
            double at = double.Parse(vals["AT"], CultureInfo.InvariantCulture);
            double len = Math.Min(double.Parse(vals["LEN"], CultureInfo.InvariantCulture), 2.4);
            ts = [Math.Min(Clip - 0.1, at + len * 0.1), Math.Min(Clip - 0.1, at + len * 0.4), Math.Min(Clip - 0.1, at + len * 0.8)];
        }
        else ts = [0.8, 1.5, 2.4];

        bool any = FramesDiffer(ffmpeg, it, vals, ts, a, b, tm => Frame(ffmpeg, outp, tm));
        // MPEG-4, used only when CI cannot open VideoToolbox, can wash out fine grain.
        // If the encoded frames look unchanged, judge the filter itself.
        if (!any) any = FramesDiffer(ffmpeg, it, vals, ts, a, b, tm => RawFrame(ffmpeg, it, graph, a, b, tm));
        row.Ok = any;
        if (!row.Ok) row.Error = "frame check failed (blank, flat, or unchanged)";
        return row;
    }

    static bool FramesDiffer(string ffmpeg, EffectDef it, Dictionary<string, string> vals, double[] ts, string a, string b, Func<double, byte[]> output)
    {
        foreach (var tm in ts)
        {
            var o = output(tm);
            var src = Frame(ffmpeg, a, tm);
            double diff = Mad(o, src);
            if (it.Inputs == 2)
            {
                double off = vals.TryGetValue("OFF", out var ov) ? double.Parse(ov, CultureInfo.InvariantCulture) : 0;
                diff = Math.Min(diff, Mad(o, Frame(ffmpeg, b, Math.Max(0, tm - off))));
            }
            var (mean, sd) = Stats(o);
            if (diff > 0.6 && mean > 12 && sd > 6) return true;
        }
        return false;
    }

    static byte[] RawFrame(string ffmpeg, EffectDef it, string graph, string a, string b, double t)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("-v"); psi.ArgumentList.Add("error");
        psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(a);
        if (it.Inputs == 2) { psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(b); }
        string scaled = graph.Contains("[v]")
            ? graph + ";[v]scale=270:480[chk]"
            : graph;
        psi.ArgumentList.Add("-filter_complex"); psi.ArgumentList.Add(scaled);
        psi.ArgumentList.Add("-map"); psi.ArgumentList.Add(graph.Contains("[v]") ? "[chk]" : "[v]");
        psi.ArgumentList.Add("-ss"); psi.ArgumentList.Add(t.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("-frames:v"); psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-f"); psi.ArgumentList.Add("rawvideo");
        psi.ArgumentList.Add("-pix_fmt"); psi.ArgumentList.Add("rgb24");
        psi.ArgumentList.Add("-");
        using var p = Process.Start(psi)!;
        using var ms = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(ms);
        p.WaitForExit(15000);
        return ms.ToArray();
    }

    static byte[] Frame(string ffmpeg, string path, double t)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "-v", "error", "-ss", t.ToString(CultureInfo.InvariantCulture), "-i", path, "-frames:v", "1", "-vf", "scale=270:480", "-f", "rawvideo", "-pix_fmt", "rgb24", "-" })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        using var ms = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(ms);
        p.WaitForExit(15000);
        return ms.ToArray();
    }

    static double Mad(byte[] a, byte[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        if (n < 3) return -1;
        double s = 0; int c = 0;
        for (int i = 0; i + 2 < n; i += 3) { s += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]); c += 3; }
        return c == 0 ? -1 : s / c;
    }

    static (double mean, double sd) Stats(byte[] a)
    {
        if (a.Length < 3) return (0, 0);
        double sum = 0; int n = 0;
        for (int i = 0; i + 2 < a.Length; i += 3)
        {
            sum += 0.2126 * a[i] + 0.7152 * a[i + 1] + 0.0722 * a[i + 2];
            n++;
        }
        double m = sum / Math.Max(1, n);
        double v = 0;
        for (int i = 0; i + 2 < a.Length; i += 3)
        {
            double y = 0.2126 * a[i] + 0.7152 * a[i + 1] + 0.0722 * a[i + 2];
            v += (y - m) * (y - m);
        }
        return (m, Math.Sqrt(v / Math.Max(1, n)));
    }

    static string[]? encodeArgs;
    static string? encodeFor;
    static readonly string[] EncodeMpeg4 = ["-c:v", "mpeg4", "-q:v", "3", "-pix_fmt", "yuv420p"];

    /// <summary>LGPL Mac ffmpeg has no libx264. Prefer it when present, otherwise VideoToolbox, then MPEG-4.</summary>
    static string[] EncodeArgs(string ffmpeg)
    {
        if (encodeArgs != null && encodeFor == ffmpeg) return encodeArgs;
        encodeFor = ffmpeg;
        string listing = EncoderListing(ffmpeg);
        if (listing.Contains("libx264", StringComparison.Ordinal))
            encodeArgs = ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"];
        else if (listing.Contains("h264_videotoolbox", StringComparison.Ordinal))
            encodeArgs = ["-c:v", "h264_videotoolbox", "-pix_fmt", "yuv420p"];
        else
            encodeArgs = EncodeMpeg4;
        return encodeArgs;
    }

    /// <summary>GitHub's Mac runners list VideoToolbox, then fail to open the hardware encoder. User exports stay on h264_videotoolbox.</summary>
    static bool UseMpeg4Fallback(string ffmpeg)
    {
        if (!CiEncodeFallback()) return false;
        if (EncodeArgs(ffmpeg).SequenceEqual(EncodeMpeg4)) return false;
        encodeFor = ffmpeg;
        encodeArgs = EncodeMpeg4;
        return true;
    }

    static bool CiEncodeFallback() =>
        string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    static string EncoderListing(string ffmpeg)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-encoders");
        using var p = Process.Start(psi)!;
        string listing = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return listing;
    }

    static (int code, string err) Exec(string ffmpeg, IEnumerable<string> args, string cwd)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            WorkingDirectory = cwd,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit(120000);
        return (p.ExitCode, err);
    }
}
