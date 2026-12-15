using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CutPro;

/// <summary>Marketplace-style animated preview of a library item (transition / look / SFX) for hover cards.</summary>
public static class LibPreview
{
    const double W = 220, H = 124;

    public static DrawingImage Still(LibItem item) => Frame(item, 0.45);

    public static DrawingImage Frame(LibItem item, double q)
    {
        q = Math.Clamp(q, 0, 1);
        return item.Kind switch
        {
            LibKind.Transition when item.TransKind != null => TransitionFrame(Transitions.Get(item.TransKind), q),
            LibKind.Look => LookFrame(item, q),
            LibKind.Sound => SoundFrame(item, q),
            LibKind.Graphic => GraphicFrame(item, q),
            _ => TransitionFrame(Transitions.VideoDefs[0], q),
        };
    }

    /// <summary>Drives <paramref name="target"/> through a looping preview while <paramref name="alive"/> returns true.</summary>
    public static void Animate(System.Windows.Controls.Image target, LibItem item, Func<bool> alive)
    {
        double t0 = Environment.TickCount64 / 1000.0;
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (!alive())
            {
                CompositionTarget.Rendering -= tick;
                target.Source = Still(item);
                return;
            }
            double u = (Environment.TickCount64 / 1000.0 - t0) % 1.35 / 1.35;
            // ease in-out so the middle of the cut reads clearly
            double q = u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2;
            target.Source = Frame(item, q);
        };
        CompositionTarget.Rendering += tick;
    }

    static DrawingImage TransitionFrame(Transitions.Def d, double q)
    {
        var g = new DrawingGroup();
        var A = new SolidColorBrush(Color.FromRgb(55, 110, 190));
        var Bb = new SolidColorBrush(Color.FromRgb(235, 165, 55));
        var frame = new Rect(0, 0, W, H);
        using (var dc = g.Open())
        {
            dc.PushClip(new RectangleGeometry(frame, 8, 8));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 20, 24)), null, frame);
            switch (d.Fx)
            {
                case Transitions.Fx.Dissolve:
                    dc.DrawRectangle(A, null, frame);
                    dc.PushOpacity(q);
                    dc.DrawRectangle(Bb, null, frame);
                    dc.Pop();
                    break;
                case Transitions.Fx.Dip:
                {
                    var col = (Color)ColorConverter.ConvertFromString(d.Color ?? "#000000");
                    if (q < 0.5)
                    {
                        dc.DrawRectangle(A, null, frame);
                        dc.PushOpacity(q * 2);
                        dc.DrawRectangle(new SolidColorBrush(col), null, frame);
                        dc.Pop();
                    }
                    else
                    {
                        dc.DrawRectangle(new SolidColorBrush(col), null, frame);
                        dc.PushOpacity((q - 0.5) * 2);
                        dc.DrawRectangle(Bb, null, frame);
                        dc.Pop();
                    }
                    break;
                }
                case Transitions.Fx.Wipe:
                {
                    dc.DrawRectangle(A, null, frame);
                    double x = d.Dx < 0 ? W * (1 - q) : d.Dx > 0 ? 0 : 0;
                    double y = d.Dy < 0 ? H * (1 - q) : d.Dy > 0 ? 0 : 0;
                    double ww = d.Dx != 0 ? W * q : W;
                    double hh = d.Dy != 0 ? H * q : H;
                    if (d.Dx > 0) x = 0;
                    if (d.Dx < 0) x = W * (1 - q);
                    if (d.Dy > 0) y = 0;
                    if (d.Dy < 0) y = H * (1 - q);
                    if (d.Dx == 0 && d.Dy == 0) { ww = W * q; hh = H; }
                    dc.DrawRectangle(Bb, null, new Rect(x, y, ww, hh));
                    break;
                }
                case Transitions.Fx.Push:
                {
                    double ox = -d.Dx * W * q, oy = -d.Dy * H * q;
                    dc.DrawRectangle(A, null, new Rect(ox, oy, W, H));
                    dc.DrawRectangle(Bb, null, new Rect(ox + d.Dx * W, oy + d.Dy * H, W, H));
                    break;
                }
                case Transitions.Fx.Iris:
                {
                    dc.DrawRectangle(A, null, frame);
                    double r = q * Math.Sqrt(W * W + H * H) * 0.55;
                    dc.PushClip(new EllipseGeometry(new Point(W / 2, H / 2), r, r));
                    dc.DrawRectangle(Bb, null, frame);
                    dc.Pop();
                    break;
                }
                case Transitions.Fx.Mask:
                {
                    dc.DrawRectangle(A, null, frame);
                    dc.PushClip(Transitions.Shape(d, q, W, H));
                    dc.DrawRectangle(Bb, null, frame);
                    dc.Pop();
                    break;
                }
                case Transitions.Fx.Move:
                {
                    var win = new Transitions.Win(new Clip(), new Clip(), new Transition(), d, 0, 0, 1, 0.5, new Clip(), true);
                    var shots = new[] { (b: false, x: Transitions.XformOf(win, false, q)), (b: true, x: Transitions.XformOf(win, true, q)) }.OrderBy(s => s.x.Top);
                    foreach (var (isB, x) in shots)
                    {
                        dc.PushTransform(new TranslateTransform(x.Dx * W / Math.Max(1, Editor.W), x.Dy * H / Math.Max(1, Editor.H)));
                        dc.PushTransform(new RotateTransform(x.Rot, W / 2, H / 2));
                        dc.PushTransform(new ScaleTransform(Math.Max(0.05, x.SX), Math.Max(0.05, x.SY), W / 2, H / 2));
                        dc.PushOpacity(Math.Clamp(x.Op, 0, 1));
                        dc.DrawRectangle(isB ? Bb : A, new Pen(Brushes.White, 1), frame);
                        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
                    }
                    break;
                }
                case Transitions.Fx.Audio:
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(28, 32, 40)), null, frame);
                    var pa = new Pen(A, 2.5); var pb = new Pen(Bb, 2.5);
                    var fo = new StreamGeometry(); var fi = new StreamGeometry();
                    using (var s = fo.Open())
                    {
                        s.BeginFigure(new Point(10, 20), false, false);
                        for (int i = 1; i <= 24; i++)
                        {
                            double x = i / 24.0;
                            double env = x < q ? (d.Power ? Math.Cos(x / Math.Max(1e-6, q) * Math.PI / 2) : 1 - x / Math.Max(1e-6, q)) : 0;
                            s.LineTo(new Point(10 + (W - 20) * x, H - 20 - (H - 40) * env), true, true);
                        }
                    }
                    using (var s = fi.Open())
                    {
                        s.BeginFigure(new Point(10, H - 20), false, false);
                        for (int i = 1; i <= 24; i++)
                        {
                            double x = i / 24.0;
                            double env = x < q ? (d.Power ? Math.Sin(x / Math.Max(1e-6, q) * Math.PI / 2) : x / Math.Max(1e-6, q)) : (x <= q ? 1 : 0);
                            s.LineTo(new Point(10 + (W - 20) * x, H - 20 - (H - 40) * env), true, true);
                        }
                    }
                    dc.DrawGeometry(null, pa, fo); dc.DrawGeometry(null, pb, fi);
                    break;
                }
            }
            // play badge
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), null, new Point(W - 22, H - 22), 12, 12);
            var play = new StreamGeometry();
            using (var s = play.Open())
            {
                s.BeginFigure(new Point(W - 27, H - 28), true, true);
                s.LineTo(new Point(W - 27, H - 16), true, false);
                s.LineTo(new Point(W - 15, H - 22), true, false);
            }
            dc.DrawGeometry(Brushes.White, null, play);
            dc.Pop();
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static DrawingImage LookFrame(LibItem item, double q)
    {
        var g = new DrawingGroup();
        var frame = new Rect(0, 0, W, H);
        using (var dc = g.Open())
        {
            dc.PushClip(new RectangleGeometry(frame, 8, 8));
            var baseC = Color.FromRgb(90, 140, 200);
            double grain = (item.Look?.Grain ?? 0) / 100.0;
            double glow = (item.Look?.Glow ?? 0) / 100.0;
            double vhs = (item.Look?.Vhs ?? 0) / 100.0;
            dc.DrawRectangle(new SolidColorBrush(baseC), null, frame);
            if (glow > 0)
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(80 * glow * (0.5 + 0.5 * q)), 255, 255, 220)), null, frame);
            if (grain > 0)
            {
                var rnd = new Random(7);
                for (int i = 0; i < (int)(120 * grain); i++)
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null,
                        new Rect(rnd.NextDouble() * W, rnd.NextDouble() * H, 1.5, 1.5));
            }
            if (vhs > 0)
            {
                for (int y = 0; y < H; y += 3)
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(40 * vhs), 0, 0, 0)), null, new Rect(0, y + q * 2, W, 1));
            }
            if ((item.Look?.Glitch ?? 0) > 0)
            {
                dc.PushOpacity(0.35 + 0.4 * q);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(255, 60, 80)), null, new Rect(10 + 20 * q, 20, W * 0.4, 18));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(60, 200, 255)), null, new Rect(40 - 15 * q, 55, W * 0.45, 18));
                dc.Pop();
            }
            dc.Pop();
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static DrawingImage SoundFrame(LibItem item, double q)
    {
        var g = new DrawingGroup();
        var frame = new Rect(0, 0, W, H);
        using (var dc = g.Open())
        {
            dc.PushClip(new RectangleGeometry(frame, 8, 8));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(22, 26, 34)), null, frame);
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(120, 210, 140)), 2);
            var geo = new StreamGeometry();
            using (var s = geo.Open())
            {
                s.BeginFigure(new Point(8, H / 2), false, false);
                for (int i = 1; i <= 40; i++)
                {
                    double x = i / 40.0;
                    double env = x < q ? Math.Sin(x / Math.Max(1e-6, q) * Math.PI) : 0;
                    double wave = Math.Sin(x * 28 + q * 6) * env;
                    s.LineTo(new Point(8 + (W - 16) * x, H / 2 - wave * (H * 0.35)), true, true);
                }
            }
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static DrawingImage GraphicFrame(LibItem item, double q)
    {
        var g = new DrawingGroup();
        var frame = new Rect(0, 0, W, H);
        using (var dc = g.Open())
        {
            dc.PushClip(new RectangleGeometry(frame, 8, 8));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 34, 42)), null, frame);
            double y = H * 0.55 + Math.Sin(q * Math.PI * 2) * 6;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(40, 90, 180)), null, new Rect(24, y, W - 48, 28), 4, 4);
            dc.DrawRectangle(Brushes.White, null, new Rect(36, y + 10, W - 100, 4));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), null, new Rect(36, y + 18, W - 140, 3));
            dc.Pop();
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }
}
