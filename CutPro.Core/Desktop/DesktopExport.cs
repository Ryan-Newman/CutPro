using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>ffmpeg export of the Avalonia edit session. WPF keeps its own exporter.</summary>
public static class DesktopExport
{
    public sealed record Result(bool Ok, string Path, string Detail);

    public static Result Run(EditSession session, string outputPath, int width = 1280, int height = 720)
        => Run(session, outputPath, width, height, vertical: false, faceX: 0.5);

    public static Result RunVertical(EditSession session, string outputPath, double faceX = 0.5)
        => Run(session, outputPath, 1080, 1920, vertical: true, faceX: faceX);

    public static Result Run(EditSession session, string outputPath, int width, int height, bool vertical, double faceX)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null) return new Result(false, outputPath, "ffmpeg was not found.");
        var clips = session.Clips.Where(c => c.Track == 0 && c.Path.Length > 0 && File.Exists(c.Path)).OrderBy(c => c.Start).ToList();
        if (clips.Count == 0) return new Result(false, outputPath, "No picture clip has media to export.");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        var args = new List<string> { "-y", "-v", "error", "-nostdin" };
        var filters = new StringBuilder();
        for (int i = 0; i < clips.Count; i++)
        {
            var c = clips[i];
            args.Add("-ss");
            args.Add(F(c.In));
            args.Add("-t");
            args.Add(F(c.Dur));
            args.Add("-i");
            args.Add(c.Path);
            if (vertical)
            {
                // Fit the source to 16:9, then crop a 9:16 window that follows the face.
                double cropX = DesktopFeatures.CropX(faceX, 1280, 720);
                filters.Append(CultureInfo.InvariantCulture,
                    $"[{i}:v]scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,crop=405:720:{F(cropX)}:0,scale={width}:{height},setsar=1,fps=30[v{i}];");
            }
            else
            {
                filters.Append(CultureInfo.InvariantCulture,
                    $"[{i}:v]scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30[v{i}];");
            }
            filters.Append(CultureInfo.InvariantCulture, $"[{i}:a]aformat=sample_rates=48000:channel_layouts=stereo[a{i}];");
        }
        for (int i = 0; i < clips.Count; i++) filters.Append($"[v{i}][a{i}]");
        filters.Append($"concat=n={clips.Count}:v=1:a=1[v][a]");
        args.AddRange(["-filter_complex", filters.ToString(), "-map", "[v]", "-map", "[a]", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", outputPath]);

        var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return new Result(false, outputPath, "ffmpeg did not start.");
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit(120000);
        bool ok = p.ExitCode == 0 && File.Exists(outputPath) && new FileInfo(outputPath).Length > 1000;
        return new Result(ok, outputPath, ok ? $"{new FileInfo(outputPath).Length} bytes" : err.Trim());
    }

    public static IReadOnlyList<AutoClipCandidate> PlanSample(double mediaDuration = 180)
    {
        var lines = new (double t, string text, int score)[]
        {
            (12.5, "When the storm doesn't stop", 92),
            (52.0, "Peace isn't the absence of wind", 87),
            (90.0, "Mark 4:39 Peace, be still", 84),
            (140.0, "Your boat is not too small", 78),
        };
        return AutoClipPlan.Plan(lines, mediaDuration, 30, 60, 6);
    }

    public static string SampleSrt()
    {
        var cues = new[]
        {
            new CaptionCue(0, 2.4, "When the storm doesn't stop"),
            new CaptionCue(2.4, 5.0, "Peace isn't the absence of wind"),
            new CaptionCue(5.0, 7.2, "Quiet! Be still!"),
        };
        return CaptionIo.ToSrt(cues);
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var plan = PlanSample();
        One("Auto Clip plan returns ranked Shorts", plan.Count >= 2 && plan[0].Score >= plan[^1].Score, $"n={plan.Count}");
        string srt = SampleSrt();
        One("caption export writes SRT cues", srt.Contains("-->") && CaptionIo.Parse(srt).Count == 3);

        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null)
        {
            check("desktop export skipped (no ffmpeg)", true, "");
            return fail;
        }

        var dir = Path.Combine(Path.GetTempPath(), "vedit-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var src = Path.Combine(dir, "src.mp4");
        var dst = Path.Combine(dir, "out.mp4");
        try
        {
            var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=0x3D5A8A:s=320x180:d=1:r=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1", "-shortest", "-pix_fmt", "yuv420p", src })
                psi.ArgumentList.Add(a);
            using (var p = Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
            var session = new EditSession();
            session.Clips.Add(new EditClip { Name = "src", Path = src, Track = 0, Start = 0, In = 0, Dur = 1, MediaDuration = 1 });
            var result = Run(session, dst, 320, 180);
            One("desktop export writes an mp4", result.Ok, result.Detail);
            var tall = Path.Combine(dir, "tall.mp4");
            var vertical = RunVertical(session, tall, 0.5);
            One("9:16 reframe export writes an mp4", vertical.Ok, vertical.Detail);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
        return fail;
    }

    static string F(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);
}
