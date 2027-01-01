using System.Diagnostics;

namespace CutPro;

/// <summary>Decodes one video frame to BGRA with ffmpeg. Used by the Avalonia program monitor.</summary>
public static class FrameGrab
{
    public static byte[]? Bgra(string path, double seconds, int width, int height)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null || string.IsNullOrWhiteSpace(path) || !File.Exists(path) || width < 2 || height < 2)
            return null;
        width &= ~1;
        height &= ~1;
        var psi = new ProcessStartInfo(ff)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[]
        {
            "-v", "error", "-nostdin",
            "-ss", seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            "-i", path,
            "-frames:v", "1",
            "-vf", $"scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2",
            "-f", "rawvideo", "-pix_fmt", "bgra", "-",
        })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi);
        if (p == null) return null;
        int need = width * height * 4;
        var buf = new byte[need];
        int got = 0;
        var stdout = p.StandardOutput.BaseStream;
        while (got < need)
        {
            int n = stdout.Read(buf, got, need - got);
            if (n <= 0) break;
            got += n;
        }
        p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return got == need ? buf : null;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null)
        {
            check("FrameGrab skipped (no ffmpeg)", true, "");
            return 0;
        }

        var mp4 = Path.Combine(Path.GetTempPath(), "vedit-frame-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=0xC9A227:s=320x180:d=0.4:r=30", "-pix_fmt", "yuv420p", mp4 })
                psi.ArgumentList.Add(a);
            using (var p = Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
            One("ffmpeg wrote the preview clip", File.Exists(mp4) && new FileInfo(mp4).Length > 100);
            var frame = Bgra(mp4, 0.1, 160, 90);
            One("FrameGrab returns a BGRA frame", frame is { Length: 160 * 90 * 4 });
            if (frame != null)
            {
                // Gold-ish source: blue stays below red after the yuv round trip.
                int i = ((45 * 160) + 80) * 4;
                One("preview pixel is the gold frame", frame[i + 2] > frame[i] && frame[i + 2] > 80, $"b={frame[i]} g={frame[i + 1]} r={frame[i + 2]}");
            }
        }
        finally { try { File.Delete(mp4); } catch { } }
        return fail;
    }
}
