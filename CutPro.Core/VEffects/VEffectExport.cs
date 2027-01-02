using System.Diagnostics;
using System.Globalization;
using SkiaSharp;

namespace CutPro;

/// <summary>Exports a composition by decoding real frames, running the shared compositor, and encoding with ffmpeg.</summary>
public static class VEffectExport
{
    public sealed record Result(bool Ok, string Path, string Detail, int Frames);

    public static Result Run(VEffectDoc doc, IReadOnlyDictionary<string, string> sources, string outputPath, int? width = null, int? height = null)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null) return new Result(false, outputPath, "ffmpeg was not found.", 0);
        int w = width ?? doc.Canvas.W;
        int h = height ?? doc.Canvas.H;
        w &= ~1; h &= ~1;
        double fps = doc.Canvas.Fps <= 0 ? 30 : doc.Canvas.Fps;
        int frames = Math.Max(1, (int)Math.Round(doc.Canvas.Duration * fps));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);

        var compositor = new VEffectCompositor(new FfmpegFrameSource(), sources);
        var psi = new ProcessStartInfo(ff)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[]
        {
            "-y", "-v", "error", "-nostdin",
            "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{w}x{h}", "-r", fps.ToString("0.###", CultureInfo.InvariantCulture),
            "-i", "-",
        })
            psi.ArgumentList.Add(a);

        string? audio = sources.Values.FirstOrDefault(File.Exists);
        if (audio != null)
        {
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(audio);
            psi.ArgumentList.Add("-map");
            psi.ArgumentList.Add("0:v");
            psi.ArgumentList.Add("-map");
            psi.ArgumentList.Add("1:a?");
            psi.ArgumentList.Add("-shortest");
        }
        foreach (var a in new[] { "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-movflags", "+faststart", outputPath })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi);
        if (p == null) return new Result(false, outputPath, "Could not start ffmpeg.", 0);
        try
        {
            var stdin = p.StandardInput.BaseStream;
            for (int i = 0; i < frames; i++)
            {
                double t = i / fps;
                using var bmp = compositor.Render(doc, t, w, h);
                var buf = VEffectPixels.Bgra(bmp);
                stdin.Write(buf, 0, buf.Length);
            }
            stdin.Flush();
            p.StandardInput.Close();
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit(120000);
            if (p.ExitCode != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length < 32)
                return new Result(false, outputPath, string.IsNullOrWhiteSpace(err) ? "ffmpeg export failed." : err.Trim(), frames);
            return new Result(true, outputPath, "ok", frames);
        }
        catch (Exception ex)
        {
            try { p.Kill(true); } catch { }
            return new Result(false, outputPath, ex.Message, 0);
        }
    }

    public static SKBitmap PreviewFrame(VEffectDoc doc, IReadOnlyDictionary<string, string> sources, double time, int width, int height)
        => new VEffectCompositor(new FfmpegFrameSource(), sources).Render(doc, time, width, height);
}
