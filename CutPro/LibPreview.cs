using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>Marketplace-style animated preview of a library item. Prefer frames from the selected timeline clip(s)
/// so the hover preview shows what the effect does to the real picture. Also drives the Program-monitor hover sample.</summary>
public static class LibPreview
{
    const double TileW = 220, TileH = 124;
    /// <summary>Current draw size (tile vs Program). UI-thread only.</summary>
    static double W = TileW, H = TileH;
    static bool playBadge = true;
    static ImageSource? shotA, shotB;
    static string? contextKey;
    static WriteableBitmap? scrubWa, scrubWb;

    /// <summary>Bind preview footage to the editor selection / playhead clip (and the next clip on the same track).
    /// Prefers scrub-cache frames so the Program sample looks like real footage.</summary>
    public static void Bind(Editor ed) => Bind(ed, footageOnly: false);

    /// <summary>Card Gallery previews stay on the picture clip, even when a title or overlay is selected.</summary>
    public static void BindFootage(Editor ed) => Bind(ed, footageOnly: true);

    static void Bind(Editor ed, bool footageOnly)
    {
        bool Picture(Clip x) => x.Kind is ClipKind.Video or ClipKind.Image;
        var c = !footageOnly && ed.Selected is { } sel && (!footageOnly) ? sel : null;
        if (footageOnly && c != null && !Picture(c)) c = null;
        c ??= ed.Selected is { } selected && Picture(selected) ? selected : null;
        c ??= ed.Clips
            .Where(x => Picture(x) && x.Start <= ed.Time && ed.Time < x.End)
            .OrderByDescending(x => x.Track).FirstOrDefault()
            ?? ed.Clips.FirstOrDefault(Picture);
        string key = (footageOnly ? "f|" : "") + (c == null ? "" : c.Id + "|" + ed.Time.ToString("0.###") + "|" + (ed.MediaOf(c)?.Path ?? ""));
        if (key == contextKey && shotA != null) return;
        contextKey = key;
        shotA = shotB = null;
        if (c == null) return;
        shotA = FrameOf(ed, c, ed.Time, ref scrubWa);
        var next = ed.Clips
            .Where(x => x.Track == c.Track && x.Id != c.Id && x.Start >= c.End - 1e-3 && x.Kind is ClipKind.Video or ClipKind.Image or ClipKind.Text)
            .OrderBy(x => x.Start).FirstOrDefault();
        if (next == null)
            next = ed.Clips
                .Where(x => x.Track == c.Track && x.Id != c.Id && x.End <= c.Start + 1e-3 && x.Kind is ClipKind.Video or ClipKind.Image or ClipKind.Text)
                .OrderByDescending(x => x.End).FirstOrDefault();
        shotB = next != null ? FrameOf(ed, next, next.Start, ref scrubWb) : shotA;
    }

    static ImageSource? FrameOf(Editor ed, Clip c, double timelineT, ref WriteableBitmap? scrubWb)
    {
        if (c.Kind == ClipKind.Text)
        {
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(28, 36, 52)), null, new Rect(0, 0, TileW, TileH));
                var ft = new FormattedText(string.IsNullOrWhiteSpace(c.Text) ? "Title" : c.Text,
                    System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 18, Brushes.White, 1.25);
                ft.MaxTextWidth = TileW - 24; ft.MaxTextHeight = TileH - 24;
                dc.DrawText(ft, new Point(12, (TileH - ft.Height) / 2));
            }
            g.Freeze();
            var img = new DrawingImage(g); img.Freeze();
            return img;
        }
        var m = ed.MediaOf(c);
        if (c.Kind == ClipKind.Video && m is { Path: { Length: > 0 } path })
        {
            double src = Math.Clamp(c.In + (timelineT - c.Start), 0, Math.Max(0, m.Duration - 0.001));
            if (ScrubCache.Show(path, src, ref scrubWb, Grade.For(c.Grade)) >= 0 && scrubWb != null)
                return scrubWb;
        }
        if (m?.Thumb is ImageSource t) return t;
        if (m?.Type == ClipKind.Image && !string.IsNullOrEmpty(m.Path) && File.Exists(m.Path))
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.UriSource = new Uri(m.Path); bi.DecodePixelWidth = 960; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit();
                bi.Freeze(); return bi;
            }
            catch { }
        }
        return null;
    }

    public static ImageSource Still(LibItem item) => Frame(item, 0.45);
    public static ImageSource StillProgram(LibItem item) => Frame(item, 0.45, Editor.W, Editor.H);

    public static ImageSource Frame(LibItem item, double q) => Frame(item, q, TileW, TileH);

    /// <summary>Draw a preview frame at an explicit size (tile or Program monitor).</summary>
    public static ImageSource Frame(LibItem item, double q, double w, double h) => Frame(item, q, w, h, badge: true);

    public static ImageSource Frame(LibItem item, double q, double w, double h, bool badge)
    {
        q = Math.Clamp(q, 0, 1);
        double ow = W, oh = H;
        bool ob = playBadge;
        W = Math.Max(8, w); H = Math.Max(8, h); playBadge = badge;
        try
        {
            return item.Kind switch
            {
                LibKind.Transition when item.TransKind != null => TransitionFrame(Transitions.Get(item.TransKind), q),
                LibKind.Look => LookFrame(item, q),
                LibKind.Sound => SoundFrame(item, q),
                LibKind.Graphic => GraphicFrame(item, q),
                _ => TransitionFrame(Transitions.VideoDefs[0], q),
            };
        }
        finally { W = ow; H = oh; playBadge = ob; }
    }

    public static void Animate(System.Windows.Controls.Image target, LibItem item, Func<bool> alive, double w = TileW, double h = TileH, bool badge = true)
    {
        double t0 = Environment.TickCount64 / 1000.0;
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (!alive())
            {
                CompositionTarget.Rendering -= tick;
                target.Source = Frame(item, 0.45, w, h, badge);
                return;
            }
            double u = (Environment.TickCount64 / 1000.0 - t0) % 1.35 / 1.35;
            double q = u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2;
            target.Source = Frame(item, q, w, h, badge);
        };
        CompositionTarget.Rendering += tick;
    }

    static Brush BrushA() => new ImageBrush(shotA ?? SampleStill(false)) { Stretch = Stretch.UniformToFill };
    static Brush BrushB() => new ImageBrush(shotB ?? shotA ?? SampleStill(true)) { Stretch = Stretch.UniformToFill };

    /// <summary>Clean picture of the bound clip, or the sample frame when the timeline has no picture.</summary>
    public static ImageSource FootageStill(double w, double h)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
            dc.DrawRectangle(BrushA(), null, new Rect(0, 0, Math.Max(8, w), Math.Max(8, h)));
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static ImageSource? sampleA, sampleB;
    static ImageSource SampleStill(bool alt)
    {
        if (alt && sampleB != null) return sampleB;
        if (!alt && sampleA != null) return sampleA;
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var sky = alt ? Color.FromRgb(92, 78, 64) : Color.FromRgb(74, 96, 112);
            var wall = alt ? Color.FromRgb(168, 132, 92) : Color.FromRgb(186, 154, 112);
            dc.DrawRectangle(new SolidColorBrush(sky), null, new Rect(0, 0, 320, 180));
            dc.DrawRectangle(new SolidColorBrush(wall), null, new Rect(0, 78, 320, 102));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(48, 36, 28)), null, new Rect(0, 148, 320, 32));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(232, 196, 140)), null, new Point(alt ? 210 : 118, 52), 22, 22);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(62, 48, 38)), null, new Rect(alt ? 36 : 188, 96, 54, 52));
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        if (alt) sampleB = img; else sampleA = img;
        return img;
    }

    static DrawingImage TransitionFrame(Transitions.Def d, double q)
    {
        var g = new DrawingGroup();
        var A = BrushA(); var Bb = BrushB();
        var frame = new Rect(0, 0, W, H);
        double corner = Math.Min(8, Math.Min(W, H) * 0.02);
        using (var dc = g.Open())
        {
            dc.PushClip(new RectangleGeometry(frame, corner, corner));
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
                    double x = d.Dx < 0 ? W * (1 - q) : 0;
                    double y = d.Dy < 0 ? H * (1 - q) : 0;
                    double ww = d.Dx != 0 ? W * q : W;
                    double hh = d.Dy != 0 ? H * q : H;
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
                    if (d.Name == "Mirror Bands")
                    {
                        Transitions.MirrorBandLayout(q, H, out double y0, out double grow, out double th);
                        dc.PushClip(new RectangleGeometry(new Rect(0, y0, W, grow)));
                        dc.DrawRectangle(Bb, null, frame);
                        dc.Pop();
                        if (th > 0.5)
                        {
                            void FlipBand(double top, bool seamTop)
                            {
                                dc.PushClip(new RectangleGeometry(new Rect(0, top, W, th)));
                                dc.PushTransform(new TranslateTransform(0, seamTop ? top + th : top));
                                dc.PushTransform(new ScaleTransform(1, -1));
                                dc.PushTransform(new TranslateTransform(0, seamTop ? -(top + th) : -top));
                                dc.DrawRectangle(Bb, null, frame);
                                dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
                            }
                            FlipBand(y0 - th, seamTop: false);
                            FlipBand(y0 + grow, seamTop: true);
                        }
                    }
                    else
                    {
                        dc.PushClip(Transitions.Shape(d, q, W, H));
                        dc.DrawRectangle(Bb, null, frame);
                        dc.Pop();
                    }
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
                        dc.DrawRectangle(isB ? Bb : A, null, frame);
                        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
                    }
                    break;
                }
                case Transitions.Fx.Audio:
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(28, 32, 40)), null, frame);
                    if (shotA != null) { dc.PushOpacity(0.35); dc.DrawRectangle(A, null, frame); dc.Pop(); }
                    var pa = new Pen(new SolidColorBrush(Color.FromRgb(120, 200, 255)), Math.Max(2, W / 200));
                    var pb = new Pen(new SolidColorBrush(Color.FromRgb(255, 190, 90)), Math.Max(2, W / 200));
                    var fo = new StreamGeometry(); var fi = new StreamGeometry();
                    using (var s = fo.Open())
                    {
                        s.BeginFigure(new Point(W * 0.05, H * 0.16), false, false);
                        for (int i = 1; i <= 24; i++)
                        {
                            double x = i / 24.0;
                            double env = x < q ? (d.Power ? Math.Cos(x / Math.Max(1e-6, q) * Math.PI / 2) : 1 - x / Math.Max(1e-6, q)) : 0;
                            s.LineTo(new Point(W * 0.05 + W * 0.9 * x, H * 0.84 - H * 0.68 * env), true, true);
                        }
                    }
                    using (var s = fi.Open())
                    {
                        s.BeginFigure(new Point(W * 0.05, H * 0.84), false, false);
                        for (int i = 1; i <= 24; i++)
                        {
                            double x = i / 24.0;
                            double env = x <= q ? (d.Power ? Math.Sin(x / Math.Max(1e-6, q) * Math.PI / 2) : x / Math.Max(1e-6, q)) : 0;
                            s.LineTo(new Point(W * 0.05 + W * 0.9 * x, H * 0.84 - H * 0.68 * env), true, true);
                        }
                    }
                    dc.DrawGeometry(null, pa, fo); dc.DrawGeometry(null, pb, fi);
                    break;
                }
            }
            // Play badge only on small tiles — Program sample stays clean
            if (playBadge && W <= TileW * 1.5)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), null, new Point(W - 22, H - 22), 12, 12);
                var play = new StreamGeometry();
                using (var s = play.Open())
                {
                    s.BeginFigure(new Point(W - 27, H - 28), true, true);
                    s.LineTo(new Point(W - 27, H - 16), true, false);
                    s.LineTo(new Point(W - 15, H - 22), true, false);
                }
                dc.DrawGeometry(Brushes.White, null, play);
            }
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
            dc.DrawRectangle(BrushA(), null, frame);
            double grain = (item.Look?.Grain ?? 0) / 100.0;
            double glow = (item.Look?.Glow ?? 0) / 100.0;
            double vhs = (item.Look?.Vhs ?? 0) / 100.0;
            if (glow > 0)
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(90 * glow * (0.5 + 0.5 * q)), 255, 255, 220)), null, frame);
            if (grain > 0)
            {
                var rnd = new Random(7);
                int n = (int)(140 * grain * Math.Min(1.0, (W * H) / (TileW * TileH)));
                for (int i = 0; i < n; i++)
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), null,
                        new Rect(rnd.NextDouble() * W, rnd.NextDouble() * H, Math.Max(1.5, W / 150), Math.Max(1.5, H / 80)));
            }
            if (vhs > 0)
            {
                int step = Math.Max(3, (int)(H / 40));
                for (int y = 0; y < H; y += step)
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(50 * vhs), 0, 0, 0)), null, new Rect(0, y + q * 2, W, 1));
                dc.PushOpacity(0.25 * vhs);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(255, 40, 40)), null, new Rect(-4 + 6 * q, 0, W, H));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40, 40, 255)), null, new Rect(4 - 6 * q, 0, W, H));
                dc.Pop();
            }
            if ((item.Look?.Glitch ?? 0) > 0)
            {
                dc.PushOpacity(0.4 + 0.35 * q);
                dc.DrawRectangle(BrushB(), null, new Rect(W * 0.05 + W * 0.1 * q, H * 0.16, W * 0.4, H * 0.14));
                dc.DrawRectangle(BrushA(), null, new Rect(W * 0.18 - W * 0.07 * q, H * 0.44, W * 0.45, H * 0.14));
                dc.Pop();
            }
            if ((item.Look?.Sharpen ?? 0) > 40)
                dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), 1), new Rect(1, 1, W - 2, H - 2));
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
            if (shotA != null) { dc.PushOpacity(0.3); dc.DrawRectangle(BrushA(), null, frame); dc.Pop(); }
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(120, 210, 140)), Math.Max(2, W / 180));
            var geo = new StreamGeometry();
            using (var s = geo.Open())
            {
                s.BeginFigure(new Point(W * 0.04, H / 2), false, false);
                for (int i = 1; i <= 40; i++)
                {
                    double x = i / 40.0;
                    double env = x < q ? Math.Sin(x / Math.Max(1e-6, q) * Math.PI) : 0;
                    double wave = Math.Sin(x * 28 + q * 6) * env;
                    s.LineTo(new Point(W * 0.04 + W * 0.92 * x, H / 2 - wave * (H * 0.35)), true, true);
                }
            }
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static readonly Dictionary<string, ImageSource> graphicCache = new();

    /// <summary>MotionDuck-style title tile: real graphic drawn on pure black, lightly animated on hover.</summary>
    static ImageSource GraphicFrame(LibItem item, double q)
    {
        string key = (item.Graphic ?? item.Name) + "|" + (int)W + "x" + (int)H + "|" + (contextKey ?? "") + "|" + (shotA == null ? "sample" : "clip");
        if (!graphicCache.TryGetValue(key, out var still))
        {
            still = RenderGraphicStill(item, W, H);
            graphicCache[key] = still;
        }
        if (q is > 0.02 and < 0.98)
        {
            var g = new DrawingGroup();
            var frame = new Rect(0, 0, W, H);
            using (var dc = g.Open())
            {
                dc.DrawRectangle(Brushes.Black, null, frame);
                double s = 0.92 + 0.08 * Math.Sin(q * Math.PI);
                dc.PushTransform(new ScaleTransform(s, s, W / 2, H / 2));
                dc.PushOpacity(0.85 + 0.15 * Math.Sin(q * Math.PI));
                dc.DrawImage(still, frame);
                dc.Pop(); dc.Pop();
            }
            g.Freeze();
            var img = new DrawingImage(g); img.Freeze();
            return img;
        }
        return still;
    }

    static ImageSource RenderGraphicStill(LibItem item, double tw, double th)
    {
        try
        {
            var tpl = GraphicLibrary.All.FirstOrDefault(g => g.Name == item.Graphic);
            if (tpl != null)
            {
                var c = GraphicLibrary.Instance(tpl);
                int rw = Editor.W / 2, rh = Editor.H / 2;
                var bmp = TitleVisual.Render(c, false, outW: rw, outH: rh, local: GraphicLibrary.ShownAt(c));
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(BrushA(), null, new Rect(0, 0, tw, th));
                    dc.DrawImage(bmp, new Rect(0, 0, tw, th));
                }
                var rtb = new RenderTargetBitmap(Math.Max(1, (int)tw), Math.Max(1, (int)th), 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }
        }
        catch { }

        var g = new DrawingGroup();
        var frame = new Rect(0, 0, tw, th);
        using (var dc = g.Open())
        {
            dc.DrawRectangle(Brushes.Black, null, frame);
            string label = (item.Graphic ?? item.Name).ToUpperInvariant();
            if (label.Length > 28) label = label[..28];
            double font = tw > TileW * 2 ? (label.Length > 14 ? 48 : 64) : (label.Length > 14 ? 16 : 22);
            var ft = new FormattedText(label, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                font, Brushes.White, 1.25);
            ft.MaxTextWidth = tw - 28; ft.MaxTextHeight = th - 28; ft.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft, new Point(14, (th - ft.Height) / 2));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(180, 80, 220)), null, new Rect(tw / 2 - 18, th * 0.72, 36, 3));
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }
}
