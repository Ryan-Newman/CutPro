using CutPro;
using SkiaSharp;

namespace CutPro.Mobile;

/// <summary>Card preview of a library item on a frame grabbed from the phone's clip.</summary>
static class MobileEffectPreview
{
    public static Task<byte[]?> PlaceholderPngAsync(EffectDef item, double seconds, int width)
    {
        int height = Math.Max(2, (int)Math.Round(width * 9 / 16.0));
        var bgra = EffectPlaceholder.StillBgra(width, height);
        var rgb = new byte[width * height * 3];
        for (int i = 0, o = 0; i + 3 < bgra.Length; i += 4)
        {
            rgb[o++] = bgra[i + 2];
            rgb[o++] = bgra[i + 1];
            rgb[o++] = bgra[i];
        }
        return Task.FromResult(PngFromFrame(item, new RgbFrame(rgb, width, height, width * 3, 3), seconds, width));
    }

    public static async Task<byte[]?> PngAsync(EffectDef item, string clipPath, double seconds, int width)
    {
        var frame = await PlatformMedia.GrabRgbAsync(clipPath, seconds, width);
        if (frame == null) return null;
        return PngFromFrame(item, frame.Value, seconds, width);
    }

    static byte[]? PngFromFrame(EffectDef item, RgbFrame frame, double seconds, int width)
    {
        using var still = FromRgb(frame);
        SKBitmap picture = still;
        SKBitmap? composed = null;
        try
        {
            if (item.VeffectStatus == "native" && EffectLibrary.LoadVeffect(item.Id) is { } doc)
            {
                string stillPath = Path.Combine(FileSystem.CacheDirectory, "fx-still.png");
                using (var data = still.Encode(SKEncodedImageFormat.Png, 90))
                using (var fs = File.Create(stillPath))
                    data.SaveTo(fs);
                var sources = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["clip"] = stillPath,
                    ["clipA"] = stillPath,
                    ["clipB"] = stillPath,
                };
                int height = Math.Max(2, (int)Math.Round(width * 9 / 16.0));
                composed = new VEffectCompositor(new StillFrameSource(), sources).Render(doc, seconds, width, height);
                picture = composed;
            }
            using var png = picture.Encode(SKEncodedImageFormat.Png, 90);
            return png.ToArray();
        }
        finally
        {
            composed?.Dispose();
        }
    }

    static SKBitmap FromRgb(RgbFrame frame)
    {
        var bmp = new SKBitmap(frame.Width, frame.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var px = new byte[frame.Width * frame.Height * 4];
        for (int y = 0; y < frame.Height; y++)
        {
            int src = y * frame.Stride;
            int dst = y * frame.Width * 4;
            for (int x = 0; x < frame.Width; x++)
            {
                px[dst++] = frame.Pixels[src];
                px[dst++] = frame.Pixels[src + 1];
                px[dst++] = frame.Pixels[src + 2];
                px[dst++] = 255;
                src += frame.Channels;
            }
        }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        return bmp;
    }

    sealed class StillFrameSource : IVEffectFrameSource
    {
        public SKBitmap? Frame(string path, double seconds, int width, int height)
        {
            if (!File.Exists(path)) return null;
            using var src = SKBitmap.Decode(path);
            if (src == null) return null;
            return src.Resize(new SKImageInfo(width, height), SKFilterQuality.Medium) ?? src.Copy();
        }
    }
}
