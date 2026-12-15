using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>
/// V-Edit app mark (H6b): black tile, gold plate, black V with outer film sprockets and a gold cross cut-out.
/// Title bar uses the vector; <c>CutPro.exe --makeicon dir</c> writes the multi-size .ico.
/// Design space: 256 × 256.
/// </summary>
public static class IconArt
{
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush S(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
    static LinearGradientBrush L(double x0, double y0, double x1, double y1, params (string c, double o)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(x0, y0), EndPoint = new Point(x1, y1) };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(C(c), o));
        b.Freeze(); return b;
    }
    static Geometry R(double x, double y, double w, double h, double r = 0) => new RectangleGeometry(new Rect(x, y, w, h), r, r);

    /// <summary>The logo for a target pixel size (≤ 40: simplified sprocket count).</summary>
    public static Drawing Logo(int px) => px <= 40 ? Simple(px) : Full(px >= 64);

    static Drawing Full(bool details)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawGeometry(S("#0A0A0A"), null, R(0, 0, 256, 256, 48));
            var gold = L(0.15, 0.1, 0.9, 0.95, ("#E8C84A", 0), ("#D4AF37", 0.5), ("#B8860B", 1));
            dc.DrawGeometry(gold, null, R(34, 34, 188, 188, 34));
            dc.PushTransform(new TranslateTransform(0, 2));
            DrawFilmV(dc, gold, details);
            dc.Pop();
        }
        g.Freeze();
        return g;
    }

    /// <summary>H6b: black V, gold cross cut-out, film sprockets on the outer edges only.</summary>
    static void DrawFilmV(DrawingContext dc, Brush gold, bool details)
    {
        Geometry left = Geometry.Parse("M72,62 L122,62 L136,198 L90,198 Z");
        Geometry right = Geometry.Parse("M134,62 L184,62 L166,198 L120,198 Z");
        Geometry v = new CombinedGeometry(GeometryCombineMode.Union, left, right);
        Geometry cross = new CombinedGeometry(GeometryCombineMode.Union,
            R(120, 100, 16, 58, 2), R(104, 120, 48, 16, 2));
        v = new CombinedGeometry(GeometryCombineMode.Exclude, v, cross);
        dc.DrawGeometry(S("#0A0A0A"), null, v);

        int n = details ? 5 : 3;
        double s = details ? 7.5 : 9;
        double gap = details ? 20 : 26;
        for (int i = 0; i < n; i++)
        {
            double y = 72 + i * gap;
            double t = i / Math.Max(1.0, n - 1.0);
            // Outer film edges only (H6b)
            dc.DrawGeometry(gold, null, R(76 + t * 12, y, s, s, 1.4));
            dc.DrawGeometry(gold, null, R(172 - t * 12, y, s, s, 1.4));
        }
    }

    static Drawing Simple(int px)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawGeometry(S("#0A0A0A"), null, R(0, 0, 256, 256, 48));
            var gold = L(0.15, 0.1, 0.9, 0.95, ("#E8C84A", 0), ("#D4AF37", 0.5), ("#B8860B", 1));
            dc.DrawGeometry(gold, null, R(28, 28, 200, 200, 36));
            DrawFilmV(dc, gold, details: px >= 32);
        }
        g.Freeze();
        return g;
    }

    public static DrawingImage Image(int px) { var d = new DrawingImage(Logo(px)); d.Freeze(); return d; }

    public static BitmapSource Render(int px)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) { dc.PushTransform(new ScaleTransform(px / 256.0, px / 256.0)); dc.DrawDrawing(Logo(px)); }
        var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); rtb.Freeze();
        return rtb;
    }

    public static void WriteIco(string path, int[] sizes)
    {
        var pngs = sizes.Select(s =>
        {
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(Render(s)));
            using var ms = new MemoryStream(); enc.Save(ms); return ms.ToArray();
        }).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset); offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        WriteIco(Path.Combine(dir, "CutPro.ico"), sizes);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(S("#1F1F1F"), null, new Rect(0, 0, 900, 300));
            dc.DrawRectangle(S("#F3F3F3"), null, new Rect(0, 300, 900, 300));
            for (int row = 0; row < 2; row++)
            {
                double x = 16;
                foreach (var s in sizes)
                {
                    dc.DrawImage(Render(s), new Rect(x, row * 300 + 280 - s, s, s));
                    x += s + 14;
                }
            }
        }
        var rtb = new RenderTargetBitmap(900, 600, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var f = File.Create(Path.Combine(dir, "icon_sheet.png"))) enc.Save(f);
        var big = new PngBitmapEncoder(); big.Frames.Add(BitmapFrame.Create(Render(512)));
        using (var f = File.Create(Path.Combine(dir, "icon_512.png"))) big.Save(f);
    }
}
