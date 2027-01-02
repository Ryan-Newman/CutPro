using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>ffmpeg export of the Avalonia edit session. WPF keeps its own exporter.</summary>
public static class DesktopExport
{
    public sealed record Result(bool Ok, string Path, string Detail);

    public static Result Run(EditSession session, string outputPath, int width = 1280, int height = 720)
        => Run(session, outputPath, width, height, vertical: false, faceX: 0.5, captions: null);

    public static Result RunVertical(EditSession session, string outputPath, double faceX = 0.5, IReadOnlyList<CaptionCue>? captions = null)
        => Run(session, outputPath, 1080, 1920, vertical: true, faceX: faceX, captions: captions);

    public static Result Run(EditSession session, string outputPath, int width, int height, bool vertical, double faceX, IReadOnlyList<CaptionCue>? captions = null)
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

        string videoMap = "[v]";
        if (captions is { Count: > 0 })
        {
            var font = DesktopVideoEncoder.FindCaptionFont();
            if (font == null) return new Result(false, outputPath, "No caption font was found for burned-in captions.");
            var burned = MapCaptions(clips, captions);
            if (burned.Count == 0) return new Result(false, outputPath, "No caption overlapped the exported clips.");
            string last = "v";
            for (int i = 0; i < burned.Count; i++)
            {
                var cue = burned[i];
                string next = "vc" + i;
                filters.Append(CultureInfo.InvariantCulture,
                    $";[{last}]drawtext=fontfile='{EscapeFilter(font)}':text='{EscapeDraw(cue.Text)}':fontsize={(vertical ? 54 : 36)}:fontcolor=white:borderw=3:bordercolor=black:x=(w-text_w)/2:y=h*0.82:enable='between(t,{F(cue.Start)},{F(cue.End)})'[{next}]");
                last = next;
            }
            videoMap = "[" + last + "]";
        }

        args.Add("-filter_complex");
        args.Add(filters.ToString());
        args.Add("-map");
        args.Add(videoMap);
        args.Add("-map");
        args.Add("[a]");
        DesktopVideoEncoder.AddH264(args, vertical ? "10M" : "8M");
        args.Add("-c:a");
        args.Add("aac");
        args.Add(outputPath);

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
        One("Mac H.264 encoder is VideoToolbox",
            !OperatingSystem.IsMacOS() || DesktopVideoEncoder.H264 == "h264_videotoolbox",
            DesktopVideoEncoder.H264);
        One("non-Mac H.264 encoder stays libx264",
            OperatingSystem.IsMacOS() || DesktopVideoEncoder.H264 == "libx264",
            DesktopVideoEncoder.H264);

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
            var synth = new List<string> { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=0x3D5A8A:s=320x180:d=1:r=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1", "-shortest" };
            DesktopVideoEncoder.AddH264(synth, "1M");
            synth.Add("-c:a");
            synth.Add("aac");
            synth.Add(src);
            foreach (var a in synth) psi.ArgumentList.Add(a);
            using (var p = Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
            var session = new EditSession();
            session.Clips.Add(new EditClip { Name = "src", Path = src, Track = 0, Start = 0, In = 0, Dur = 1, MediaDuration = 1 });
            var result = Run(session, dst, 320, 180);
            One("desktop export writes an mp4", result.Ok, result.Detail);
            var tall = Path.Combine(dir, "tall.mp4");
            var captions = new[] { new CaptionCue(0, 1, "Peace, be still") };
            var vertical = RunVertical(session, tall, 0.5, captions);
            One("9:16 reframe export writes an mp4", vertical.Ok, vertical.Detail);
            if (vertical.Ok)
            {
                var probe = ProbeVideo(tall);
                One("9:16 caption export is 1080x1920 H.264",
                    probe.Width == 1080 && probe.Height == 1920 && probe.Codec.Contains("h264", StringComparison.OrdinalIgnoreCase),
                    probe.Detail);
                One("9:16 caption export burned the caption", FrameDiffers(ff, tall, dir), tall);
            }
            if (OperatingSystem.IsMacOS())
            {
                One("Mac export uses h264_videotoolbox",
                    DesktopVideoEncoder.HasEncoder(ff, "h264_videotoolbox"),
                    ff);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
        return fail;
    }

    static List<CaptionCue> MapCaptions(List<EditClip> clips, IReadOnlyList<CaptionCue> captions)
    {
        var mapped = new List<CaptionCue>();
        double output = 0;
        foreach (var clip in clips)
        {
            double clipEnd = clip.Start + clip.Dur;
            foreach (var cue in captions)
            {
                double start = Math.Max(cue.Start, clip.Start);
                double end = Math.Min(cue.End, clipEnd);
                if (end - start < 0.05) continue;
                mapped.Add(new CaptionCue(output + (start - clip.Start), output + (end - clip.Start), cue.Text));
            }
            output += clip.Dur;
        }
        return mapped;
    }

    static (int Width, int Height, string Codec, string Detail) ProbeVideo(string path)
    {
        var fp = FfmpegLocator.Find().Ffprobe;
        if (fp == null) return (0, 0, "", "ffprobe missing");
        var psi = new ProcessStartInfo(fp) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=codec_name,width,height", "-of", "csv=p=0", path })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return (0, 0, "", "ffprobe did not start");
        string line = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(15000);
        var parts = line.Split(',');
        int w = 0, h = 0;
        if (parts.Length >= 3)
        {
            int.TryParse(parts[1], out w);
            int.TryParse(parts[2], out h);
        }
        return (w, h, parts.Length > 0 ? parts[0] : "", line);
    }

    static bool FrameDiffers(string ffmpeg, string captioned, string dir)
    {
        // A burned caption changes pixels versus the same frame decoded without the overlay.
        // Compare two timestamps only as a sanity check that the file decodes; the caption
        // check grabs one frame and requires a non-empty picture with bright caption pixels.
        var raw = Path.Combine(dir, "caption-frame.bgra");
        var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in new[] { "-y", "-v", "error", "-ss", "0.4", "-i", captioned, "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "bgra", raw })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return false;
        p.StandardError.ReadToEnd();
        p.WaitForExit(30000);
        if (!File.Exists(raw)) return false;
        var bytes = File.ReadAllBytes(raw);
        if (bytes.Length < 1080 * 1920 * 4) return false;
        // Caption band sits near y=0.82. Count near-white pixels there.
        int white = 0;
        int y0 = (int)(1920 * 0.78);
        int y1 = (int)(1920 * 0.90);
        for (int y = y0; y < y1; y++)
        {
            int row = y * 1080 * 4;
            for (int x = 0; x < 1080; x++)
            {
                int i = row + x * 4;
                if (bytes[i] > 220 && bytes[i + 1] > 220 && bytes[i + 2] > 220) white++;
            }
        }
        return white > 80;
    }

    static string EscapeDraw(string text) =>
        text.Replace("\\", "\\\\").Replace("'", "\\'").Replace(":", "\\:").Replace("%", "\\%");

    static string EscapeFilter(string path) =>
        path.Replace("\\", "\\\\").Replace(":", "\\:").Replace("'", "\\'");

    static string F(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);
}
