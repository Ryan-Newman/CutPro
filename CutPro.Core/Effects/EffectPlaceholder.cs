using System.Diagnostics;
using SkiaSharp;

namespace CutPro;

/// <summary>Neutral Black and Gold frame used when the timeline has no user clip. Not sample footage.</summary>
public static class EffectPlaceholder
{
    public const string Hint = "Add a clip to preview on your video";

    static string? clip;

    public static byte[] StillBgra(int width, int height)
    {
        width = Math.Max(2, width);
        height = Math.Max(2, height);
        using var bmp = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bmp);
        using var paint = new SKPaint { IsAntialias = true };
        paint.Shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0),
            new SKPoint(width, height),
            [new SKColor(0x0D, 0x0B, 0x08), new SKColor(0x3A, 0x2E, 0x14), new SKColor(0xF2, 0xC9, 0x4C)],
            [0f, 0.62f, 1f],
            SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, paint);
        return VEffectPixels.Bgra(bmp);
    }

    /// <summary>A short gradient clip in the temp folder, so effect previews can animate without sample media.</summary>
    public static string? ClipPath()
    {
        if (clip != null && File.Exists(clip)) return clip;
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "vedit-placeholder");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(dir, "black-gold.png");
            string mp4 = Path.Combine(dir, "black-gold.mp4");
            if (!File.Exists(png) || new FileInfo(png).Length < 32)
            {
                var bgra = StillBgra(640, 360);
                using var bmp = new SKBitmap(640, 360, SKColorType.Bgra8888, SKAlphaType.Opaque);
                System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), bgra.Length);
                using var data = bmp.Encode(SKEncodedImageFormat.Png, 90);
                using var fs = File.Create(png);
                data.SaveTo(fs);
            }
            if (!File.Exists(mp4) || new FileInfo(mp4).Length < 1000)
            {
                var ff = FfmpegLocator.Find().Ffmpeg;
                if (ff == null) return File.Exists(png) ? png : null;
                var psi = new ProcessStartInfo(ff) { UseShellExecute = false, RedirectStandardError = true };
                // Card previews read the clean picture after 26s on the test Short, so the placeholder has to be at least that long.
                foreach (var a in new[] { "-y", "-v", "error", "-loop", "1", "-i", png, "-t", "36", "-vf", "fps=30,format=yuv420p", "-an" })
                    psi.ArgumentList.Add(a);
                foreach (var a in EncodeArgs(ff)) psi.ArgumentList.Add(a);
                psi.ArgumentList.Add(mp4);
                using var p = Process.Start(psi);
                p?.StandardError.ReadToEnd();
                p?.WaitForExit(20000);
            }
            clip = File.Exists(mp4) && new FileInfo(mp4).Length > 1000 ? mp4 : png;
            return clip;
        }
        catch
        {
            return null;
        }
    }

    static string[] EncodeArgs(string ffmpeg)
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
}
