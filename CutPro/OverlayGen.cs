using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>Procedural overlays V-Edit owns: light leaks, bokeh, particles, dust, frames, stickers. Cached as MOV with alpha.</summary>
static class OverlayGen
{
    public static string Dir => Path.Combine(AppPaths.Local, "Overlays");

    public static string Ensure(EffectsItem item)
    {
        Directory.CreateDirectory(Dir);
        string path = Path.Combine(Dir, item.EngineId + ".mov");
        if (File.Exists(path) && new FileInfo(path).Length > 200) return path;
        var ff = Exporter.FindFfmpeg();
        if (ff == null) return path;
        int w = 1280, h = 720, fps = 30, frames = Math.Max(15, (int)Math.Round(Math.Max(1, item.Dur) * fps));
        var psi = new ProcessStartInfo(ff, $"-y -v error -f rawvideo -pix_fmt bgra -s {w}x{h} -r {fps} -i - -c:v qtrle -pix_fmt argb \"{path}\"")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
        };
        using var p = Process.Start(psi)!;
        var buf = new byte[w * h * 4];
        for (int f = 0; f < frames; f++)
        {
            Draw(item, buf, w, h, f / (double)Math.Max(1, frames - 1), f);
            p.StandardInput.BaseStream.Write(buf, 0, buf.Length);
        }
        p.StandardInput.Close();
        p.WaitForExit(30_000);
        return path;
    }

    public static BitmapSource Poster(EffectsItem item, int w = 166, int h = 93)
    {
        var buf = new byte[w * h * 4];
        Draw(item, buf, w, h, 0.45, 4);
        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, w, h), buf, w * 4, 0);
        bmp.Freeze();
        return bmp;
    }

    static void Draw(EffectsItem item, byte[] buf, int w, int h, double t, int frame)
    {
        Array.Clear(buf);
        var rng = new Random(item.EngineId.GetHashCode() + frame);
        switch (item.Overlay)
        {
            case OverlayKind.LightLeak:
                Blob(buf, w, h, w * (0.55 + 0.2 * Math.Sin(t * 6)), h * 0.28, w * 0.38, 255, 200, 80, 180);
                Blob(buf, w, h, w * 0.8, h * (0.2 + 0.1 * t), w * 0.22, 255, 120, 40, 120);
                break;
            case OverlayKind.Bokeh:
                for (int i = 0; i < 9; i++)
                    Blob(buf, w, h, w * ((i * 0.11 + t * 0.05) % 1), h * ((i * 0.17 + 0.1) % 1), 18 + i * 4, 255, 210, 90, 90);
                break;
            case OverlayKind.Particles:
                for (int i = 0; i < 40; i++)
                {
                    double x = (rng.NextDouble() * w + t * 40) % w;
                    double y = (rng.NextDouble() * h - t * 80 + h) % h;
                    Blob(buf, w, h, x, y, 2 + rng.Next(3), 255, 248, 220, 160);
                }
                break;
            case OverlayKind.Dust:
                for (int i = 0; i < 18; i++)
                    Line(buf, w, h, rng.Next(w), rng.Next(h), rng.Next(w), rng.Next(h), 220);
                break;
            case OverlayKind.Frame:
                RectStroke(buf, w, h, (int)(w * 0.06), (int)(h * 0.08), (int)(w * 0.88), (int)(h * 0.84), 255, 210, 90, 220);
                break;
            case OverlayKind.Heart:
                Blob(buf, w, h, w * 0.82, h * 0.22, 22, 255, 110, 180, 220);
                break;
            case OverlayKind.Cross:
                FillRect(buf, w, h, (int)(w * 0.78), (int)(h * 0.12), 10, 48, 255, 210, 90, 230);
                FillRect(buf, w, h, (int)(w * 0.74), (int)(h * 0.20), 28, 10, 255, 210, 90, 230);
                break;
            case OverlayKind.Haze:
                for (int y = h / 2; y < h; y++)
                {
                    int a = (int)(90 * (y - h / 2) / (h / 2.0));
                    for (int x = 0; x < w; x++) Put(buf, w, x, y, 220, 220, 230, a);
                }
                break;
            case OverlayKind.Flare:
                Blob(buf, w, h, w * 0.25, h * 0.3, 40, 255, 255, 255, 200);
                Blob(buf, w, h, w * 0.25, h * 0.3, 90, 140, 200, 255, 70);
                break;
        }
    }

    static void Blob(byte[] buf, int w, int h, double cx, double cy, double r, byte R, byte G, byte B, int A)
    {
        int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(w - 1, (int)(cx + r));
        int y0 = Math.Max(0, (int)(cy - r)), y1 = Math.Min(h - 1, (int)(cy + r));
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / r;
            if (d >= 1) continue;
            int a = (int)(A * (1 - d) * (1 - d));
            Put(buf, w, x, y, R, G, B, a);
        }
    }

    static void Line(byte[] buf, int w, int h, int x0, int y0, int x1, int y1, int a)
    {
        int n = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        for (int i = 0; i <= n; i++)
        {
            int x = x0 + (x1 - x0) * i / Math.Max(1, n);
            int y = y0 + (y1 - y0) * i / Math.Max(1, n);
            if ((uint)x < (uint)w && (uint)y < (uint)h) Put(buf, w, x, y, 244, 238, 223, a);
        }
    }

    static void RectStroke(byte[] buf, int w, int h, int x, int y, int rw, int rh, byte R, byte G, byte B, int A)
    {
        for (int i = 0; i < rw; i++) { Put(buf, w, x + i, y, R, G, B, A); Put(buf, w, x + i, y + rh, R, G, B, A); }
        for (int i = 0; i < rh; i++) { Put(buf, w, x, y + i, R, G, B, A); Put(buf, w, x + rw, y + i, R, G, B, A); }
    }

    static void FillRect(byte[] buf, int w, int h, int x, int y, int rw, int rh, byte R, byte G, byte B, int A)
    {
        for (int yy = y; yy < y + rh; yy++)
        for (int xx = x; xx < x + rw; xx++)
            if ((uint)xx < (uint)w && (uint)yy < (uint)h) Put(buf, w, xx, yy, R, G, B, A);
    }

    static void Put(byte[] buf, int w, int x, int y, byte R, byte G, byte B, int A)
    {
        int i = (y * w + x) * 4;
        int oa = buf[i + 3];
        int na = Math.Min(255, A + oa * (255 - A) / 255);
        buf[i] = B; buf[i + 1] = G; buf[i + 2] = R; buf[i + 3] = (byte)na;
    }
}
