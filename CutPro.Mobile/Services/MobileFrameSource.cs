using CutPro;
using SkiaSharp;

namespace CutPro.Mobile;

/// <summary>Decodes real clip frames with the platform media APIs. Phones do not ship ffmpeg.</summary>
public sealed class MobileFrameSource : IVEffectFrameSource
{
    readonly Dictionary<string, SKBitmap> cache = new(StringComparer.Ordinal);

    public SKBitmap? Frame(string path, double seconds, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        string key = path + "|" + seconds.ToString("0.00") + "|" + width + "x" + height;
        if (cache.TryGetValue(key, out var hit)) return hit;
        try
        {
            var rgb = PlatformMedia.GrabRgbAsync(path, Math.Max(0, seconds), width).GetAwaiter().GetResult();
            if (rgb == null) return FfmpegFrameSourceFallback(path, seconds, width, height);
            var bmp = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(SKColors.Black);
            using var src = RgbBitmap(rgb.Value);
            float scale = Math.Min(width / (float)src.Width, height / (float)src.Height);
            float dw = src.Width * scale, dh = src.Height * scale;
            canvas.DrawBitmap(src, new SKRect((width - dw) / 2, (height - dh) / 2, (width + dw) / 2, (height + dh) / 2));
            cache[key] = bmp;
            return bmp;
        }
        catch
        {
            return FfmpegFrameSourceFallback(path, seconds, width, height);
        }
    }

    static SKBitmap? FfmpegFrameSourceFallback(string path, double seconds, int width, int height)
        => new FfmpegFrameSource().Frame(path, seconds, width, height);

    static SKBitmap RgbBitmap(RgbFrame frame)
    {
        var bmp = new SKBitmap(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        for (int y = 0; y < frame.Height; y++)
        for (int x = 0; x < frame.Width; x++)
        {
            int i = y * frame.Stride + x * frame.Channels;
            bmp.SetPixel(x, y, new SKColor(frame.Pixels[i], frame.Pixels[i + 1], frame.Pixels[i + 2]));
        }
        return bmp;
    }
}
