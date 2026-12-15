using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>T9f2-style V-Edit lockup: gold lit lettering + seal line with centered cross (black &amp; gold).</summary>
public static class BrandMark
{
    /// <summary>Brand display face (elegant serif matched to the T9f2 wordmark).</summary>
    public static FontFamily Display { get; } = new(
        new Uri("pack://application:,,,/"),
        "./Assets/Fonts/VEditSans.ttf#V-Edit Display");
    /// <summary>Legacy alias — same face as <see cref="Display"/>.</summary>
    public static FontFamily Sans => Display;

    public static Brush GoldLight()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
        };
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xF6, 0xD0), 0));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xF0, 0xD0, 0x5A), 0.4));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xC9, 0xA2, 0x27), 0.75));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0x8A, 0x6A, 0x10), 1));
        b.Freeze();
        return b;
    }

    /// <summary>Wordmark drawing: “V-Edit” + gold seal with cross (for About / splash).</summary>
    public static DrawingImage Wordmark(double width = 420, double height = 160)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height));
            var gold = GoldLight();
            var ft = new FormattedText(AppInfo.Name, System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, new Typeface(Sans, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                height * 0.28, gold, 1.25);
            double tx = (width - ft.Width) / 2, ty = height * 0.28;
            dc.DrawText(ft, new Point(tx, ty));

            double lineY = ty + ft.Height + height * 0.12;
            double lineW = Math.Max(ft.Width * 0.85, 80);
            double lx = (width - lineW) / 2;
            double cross = Math.Max(10, height * 0.07);
            // seal line with gap for cross
            dc.DrawRectangle(gold, null, new Rect(lx, lineY, lineW / 2 - cross * 0.7, 2));
            dc.DrawRectangle(gold, null, new Rect(lx + lineW / 2 + cross * 0.7, lineY, lineW / 2 - cross * 0.7, 2));
            // centered cross
            double cx = width / 2, cy = lineY + 1;
            dc.DrawRectangle(gold, null, new Rect(cx - 1.5, cy - cross * 0.7, 3, cross * 1.4));
            dc.DrawRectangle(gold, null, new Rect(cx - cross * 0.55, cy - 1.5, cross * 1.1, 3));
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    public static BitmapSource WordmarkBitmap(int w = 840, int h = 320)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawImage(Wordmark(w, h), new Rect(0, 0, w, h));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv); rtb.Freeze();
        return rtb;
    }
}
