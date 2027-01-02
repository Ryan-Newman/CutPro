using SkiaSharp;

namespace CutPro;

/// <summary>Applies a layer effects stack with Skia image filters. Unknown types are skipped.</summary>
public static class VEffectFxApply
{
    public static void Apply(SKBitmap bmp, List<VEffectFx> effects, double time)
    {
        foreach (var fx in effects)
        {
            switch (fx.Type)
            {
                case "blur":
                    Blur(bmp, (float)Math.Max(0.5, fx.Radius > 0 ? fx.Radius : fx.Amount * 8));
                    break;
                case "invert":
                    Invert(bmp);
                    break;
                case "vignette":
                    Vignette(bmp, fx.Amount <= 0 ? 0.6 : fx.Amount);
                    break;
                case "pixelate":
                    Pixelate(bmp, Math.Max(2, (int)(fx.Amount <= 1 ? 12 : fx.Amount)));
                    break;
                case "rgbSplit":
                    Split(bmp, (int)Math.Max(1, fx.X != 0 ? fx.X : fx.Amount * 8));
                    break;
                case "glow":
                    Blur(bmp, (float)Math.Max(1, fx.Radius > 0 ? fx.Radius : 6));
                    break;
                case "noise":
                    Noise(bmp, fx.Amount <= 0 ? 0.2 : fx.Amount, time);
                    break;
                case "sharpen":
                    Sharpen(bmp);
                    break;
            }
        }
    }

    static void Blur(SKBitmap bmp, float sigma)
    {
        using var copy = bmp.Copy();
        using var canvas = new SKCanvas(bmp);
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma) };
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(copy, 0, 0, paint);
    }

    static void Invert(SKBitmap bmp)
    {
        for (int y = 0; y < bmp.Height; y++)
        for (int x = 0; x < bmp.Width; x++)
        {
            var p = bmp.GetPixel(x, y);
            bmp.SetPixel(x, y, new SKColor((byte)(255 - p.Red), (byte)(255 - p.Green), (byte)(255 - p.Blue), p.Alpha));
        }
    }

    static void Vignette(SKBitmap bmp, double amount)
    {
        float cx = bmp.Width / 2f, cy = bmp.Height / 2f;
        float max = MathF.Sqrt(cx * cx + cy * cy);
        for (int y = 0; y < bmp.Height; y++)
        for (int x = 0; x < bmp.Width; x++)
        {
            float d = MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / max;
            float k = (float)Math.Clamp(1 - amount * d * d, 0, 1);
            var p = bmp.GetPixel(x, y);
            bmp.SetPixel(x, y, new SKColor((byte)(p.Red * k), (byte)(p.Green * k), (byte)(p.Blue * k), p.Alpha));
        }
    }

    static void Pixelate(SKBitmap bmp, int cell)
    {
        for (int y = 0; y < bmp.Height; y += cell)
        for (int x = 0; x < bmp.Width; x += cell)
        {
            var p = bmp.GetPixel(Math.Min(x, bmp.Width - 1), Math.Min(y, bmp.Height - 1));
            for (int yy = y; yy < Math.Min(bmp.Height, y + cell); yy++)
            for (int xx = x; xx < Math.Min(bmp.Width, x + cell); xx++)
                bmp.SetPixel(xx, yy, p);
        }
    }

    static void Split(SKBitmap bmp, int dx)
    {
        using var copy = bmp.Copy();
        for (int y = 0; y < bmp.Height; y++)
        for (int x = 0; x < bmp.Width; x++)
        {
            var c = copy.GetPixel(x, y);
            var r = copy.GetPixel(Math.Clamp(x + dx, 0, bmp.Width - 1), y);
            var b = copy.GetPixel(Math.Clamp(x - dx, 0, bmp.Width - 1), y);
            bmp.SetPixel(x, y, new SKColor(r.Red, c.Green, b.Blue, c.Alpha));
        }
    }

    static void Noise(SKBitmap bmp, double amount, double time)
    {
        var rng = new Random(unchecked((int)(time * 1000)));
        int n = (int)(bmp.Width * bmp.Height * 0.02 * amount);
        for (int i = 0; i < n; i++)
        {
            int x = rng.Next(bmp.Width), y = rng.Next(bmp.Height);
            var p = bmp.GetPixel(x, y);
            int d = rng.Next(-40, 41);
            bmp.SetPixel(x, y, new SKColor(
                (byte)Math.Clamp(p.Red + d, 0, 255),
                (byte)Math.Clamp(p.Green + d, 0, 255),
                (byte)Math.Clamp(p.Blue + d, 0, 255),
                p.Alpha));
        }
    }

    static void Sharpen(SKBitmap bmp)
    {
        using var copy = bmp.Copy();
        for (int y = 1; y < bmp.Height - 1; y++)
        for (int x = 1; x < bmp.Width - 1; x++)
        {
            var c = copy.GetPixel(x, y);
            var l = copy.GetPixel(x - 1, y);
            bmp.SetPixel(x, y, new SKColor(
                (byte)Math.Clamp(c.Red + (c.Red - l.Red) / 2, 0, 255),
                (byte)Math.Clamp(c.Green + (c.Green - l.Green) / 2, 0, 255),
                (byte)Math.Clamp(c.Blue + (c.Blue - l.Blue) / 2, 0, 255),
                c.Alpha));
        }
    }
}
