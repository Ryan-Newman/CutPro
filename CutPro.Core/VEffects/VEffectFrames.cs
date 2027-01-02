using System.Diagnostics;
using SkiaSharp;

namespace CutPro;

public interface IVEffectFrameSource
{
    SKBitmap? Frame(string path, double seconds, int width, int height);
}

/// <summary>Decodes real video frames with ffmpeg. Used by preview, export and golden tests.</summary>
public sealed class FfmpegFrameSource : IVEffectFrameSource
{
    readonly Dictionary<string, SKBitmap> cache = new(StringComparer.Ordinal);

    public SKBitmap? Frame(string path, double seconds, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || width < 2 || height < 2) return null;
        string key = path + "|" + seconds.ToString("0.000") + "|" + width + "x" + height;
        if (cache.TryGetValue(key, out var hit)) return hit;
        var bgra = FrameGrab.Bgra(path, Math.Max(0, seconds), width, height);
        if (bgra == null) return null;
        var bmp = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), bgra.Length);
        cache[key] = bmp;
        return bmp;
    }

    public static string? FindTestClip()
    {
        string[] roots =
        [
            Path.Combine(AppContext.BaseDirectory, "tests", "veffects"),
            Path.Combine(Directory.GetCurrentDirectory(), "tests", "veffects"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "tests", "veffects")),
            "/workspace/tests/veffects",
        ];
        foreach (var root in roots)
        {
            var p = Path.Combine(root, "short-portrait.mp4");
            if (File.Exists(p)) return p;
        }
        return null;
    }
}

public static class VEffectPixels
{
    public static byte[] Bgra(SKBitmap bmp)
    {
        var buf = new byte[bmp.Width * bmp.Height * 4];
        var ptr = bmp.GetPixels();
        System.Runtime.InteropServices.Marshal.Copy(ptr, buf, 0, buf.Length);
        return buf;
    }

    public static SKBitmap FromBgra(byte[] bgra, int w, int h)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), Math.Min(bgra.Length, w * h * 4));
        return bmp;
    }

    public static void SavePng(SKBitmap bmp, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }

    public static double MeanAbsDiff(SKBitmap a, SKBitmap b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 255;
        double sum = 0;
        int n = a.Width * a.Height;
        for (int y = 0; y < a.Height; y++)
        for (int x = 0; x < a.Width; x++)
        {
            var pa = a.GetPixel(x, y);
            var pb = b.GetPixel(x, y);
            sum += Math.Abs(pa.Red - pb.Red) + Math.Abs(pa.Green - pb.Green) + Math.Abs(pa.Blue - pb.Blue);
        }
        return sum / (n * 3.0);
    }

    public static int CountNear(SKBitmap bmp, SKColor target, int tol)
    {
        int n = 0;
        for (int y = 0; y < bmp.Height; y++)
        for (int x = 0; x < bmp.Width; x++)
        {
            var p = bmp.GetPixel(x, y);
            if (Math.Abs(p.Red - target.Red) <= tol && Math.Abs(p.Green - target.Green) <= tol && Math.Abs(p.Blue - target.Blue) <= tol)
                n++;
        }
        return n;
    }
}
