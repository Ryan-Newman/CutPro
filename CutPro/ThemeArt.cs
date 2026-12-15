using System.Windows;
using System.Windows.Media;

namespace CutPro;

/// <summary>
/// Themed controls for the material themes, as vector art (resources set by <see cref="ThemeManager.Apply"/>): the play / pause
/// button (a carved wood disc; a glass orb; a faceted sapphire; an engraved metal disc), slider thumbs
/// (a river pebble; a glass bead; a round-cut gem; a knurled knob), slider tracks (a wood groove with moss fill;
/// a glass tube filling with light; a carved groove inlaid with sapphire; a machined slot inlaid with gold)
/// and toolbar separators (bark edge, glass lines, chiselled grooves, bevels). Flat themes keep the classic look.
/// </summary>
public static class ThemeArt
{
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush S(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
    static LinearGradientBrush L(double x0, double y0, double x1, double y1, params (string c, double o)[] st)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(x0, y0), EndPoint = new Point(x1, y1) };
        foreach (var (c, o) in st) b.GradientStops.Add(new GradientStop(C(c), o));
        b.Freeze(); return b;
    }
    static RadialGradientBrush R(double cx, double cy, double r, params (string c, double o)[] st)
    {
        var b = new RadialGradientBrush { Center = new Point(cx, cy), GradientOrigin = new Point(cx, cy), RadiusX = r, RadiusY = r };
        foreach (var (c, o) in st) b.GradientStops.Add(new GradientStop(C(c), o));
        b.Freeze(); return b;
    }
    static Pen P(string hex, double w) { var p = new Pen(S(hex), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    static Geometry G(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }
    static DrawingImage Img(double w, double h, Action<DrawingContext> draw)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open()) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); draw(dc); }
        g.Freeze();
        var i = new DrawingImage(g); i.Freeze(); return i;
    }

    /// <summary>Sets the art resources for a theme (null art = the classic controls).</summary>
    public static void Apply(ResourceDictionary res, EditorTheme th)
    {
        string? kind = th.Name switch
        {
            "Frosted Glass" => "glass",
            "Stone" => "stone",
            "Metals" => "metal",
            "Nature" => "nature",
            "Custom" => CustomTheme.ChromeKind is "classic" ? null : CustomTheme.ChromeKind,
            _ => null,
        };
        res["Th.Art"] = kind != null;
        res["Th.ArtVis"] = kind != null ? Visibility.Visible : Visibility.Collapsed;
        res["Th.ClassicVis"] = kind != null ? Visibility.Collapsed : Visibility.Visible;
        res["Th.PlayArt"] = kind == null ? null : Play(kind);
        res["Th.PauseArt"] = kind == null ? null : Pause(kind);
        res["Th.ThumbArt"] = kind == null ? null : Thumb(kind);
        (double tw, double thh) = kind switch { null => (14.0, 18.0), _ => (18.0, 18.0) };
        res["Th.ThumbW"] = tw; res["Th.ThumbH"] = thh;
        res["Th.TrackH"] = kind switch { "nature" => 5.0, "glass" => 6.0, null => 3.0, _ => 5.0 };
        res["B.Th.Track"] = kind == null ? res["B.Slider.Track"] : Track(kind, filled: false);
        res["B.Th.TrackFill"] = kind == null ? res["B.Accent"] : Track(kind, filled: true);
        res["B.Th.Sep"] = kind == null ? res["B.Border"] : Separator(kind);
        res["Th.SepW"] = kind switch { "nature" or "stone" or "metal" => 2.0, _ => 1.0 };
        res["Th.Screws"] = kind == "metal";
    }

    // ---------------- play / pause ----------------
    static DrawingImage Play(string kind) => kind switch
    {
        // carved wood disc with a recessed play triangle (photo-real oak, not a cartoon leaf)
        "nature" => Img(34, 34, dc => { WoodDisc(dc); Carved(dc, G("M 13,10 L 24,17 L 13,24 Z")); }),
        // iPhone-style glass disc: milky pane, dark ink triangle, a bright top specular
        "glass" => Img(34, 34, dc =>
        {
            dc.DrawEllipse(R(0.5, 0.32, 0.72, ("#F2FFFFFF", 0), ("#C8FFFFFF", 0.45), ("#8AE8EEF4", 1)), new Pen(L(0, 0, 0, 1, ("#FFFFFFFF", 0), ("#59FFFFFF", 1)), 1.15), new Point(17, 17), 15.5, 15.5);
            dc.DrawGeometry(S("#1C1C1E"), null, G("M 13,10 L 24,17 L 13,24 Z"));
            dc.DrawEllipse(L(0, 0, 0, 1, ("#E6FFFFFF", 0), ("#00FFFFFF", 1)), null, new Point(12, 8.5), 8, 4.2);
        }),
        // a faceted sapphire cut as a triangle
        "stone" => Img(36, 32, dc =>
        {
            Point a = new(4, 3), b = new(4, 29), t = new(33, 16), c = new(14, 16);
            Geometry Tri(Point p1, Point p2, Point p3) { var s = new StreamGeometry(); using (var g = s.Open()) { g.BeginFigure(p1, true, true); g.LineTo(p2, true, false); g.LineTo(p3, true, false); } s.Freeze(); return s; }
            dc.DrawGeometry(L(0, 0, 1, 1, ("#7FB2FF", 0), ("#2F6BE0", 1)), null, Tri(a, t, c));
            dc.DrawGeometry(L(0, 0, 1, 1, ("#1C47B8", 0), ("#0B1F66", 1)), null, Tri(b, t, c));
            dc.DrawGeometry(L(0, 0, 1, 0, ("#255BD6", 0), ("#163E9E", 1)), null, Tri(a, b, c));
            dc.DrawGeometry(null, P("#A9C8FF", 0.7), Tri(a, b, t));
            foreach (var p in new[] { a, b, t }) dc.DrawLine(P("#8DB4FF", 0.5), c, p);
            dc.DrawGeometry(S("#E6FFFFFF"), null, G("M 21,9.5 L 22,11 L 23.5,11.5 L 22,12 L 21,13.5 L 20,12 L 18.5,11.5 L 20,11 Z"));
        }),
        // an engraved gold triangle on a brushed steel disc with a bevelled rim
        _ => Img(34, 34, dc => { MetalDisc(dc); Engraved(dc, G("M 13,10 L 24,17 L 13,24 Z")); }),
    };

    static DrawingImage Pause(string kind) => kind switch
    {
        // carved wood disc with two recessed bars
        "nature" => Img(34, 34, dc =>
        {
            WoodDisc(dc);
            Carved(dc, new RectangleGeometry(new Rect(12, 10, 4, 14), 1, 1));
            Carved(dc, new RectangleGeometry(new Rect(18, 10, 4, 14), 1, 1));
        }),
        "glass" => Img(34, 34, dc =>
        {
            dc.DrawEllipse(R(0.5, 0.55, 0.6, ("#1AFFFFFF", 0), ("#33B8E8FF", 0.75), ("#80FFFFFF", 1)), new Pen(L(0, 0, 0, 1, ("#E6FFFFFF", 0), ("#40FFFFFF", 1)), 1.2), new Point(17, 17), 15.5, 15.5);
            dc.DrawRoundedRectangle(S("#EBFFFFFF"), null, new Rect(11.5, 10, 4, 14), 1.5, 1.5);
            dc.DrawRoundedRectangle(S("#EBFFFFFF"), null, new Rect(18.5, 10, 4, 14), 1.5, 1.5);
            dc.DrawEllipse(L(0, 0, 0, 1, ("#CCFFFFFF", 0), ("#00FFFFFF", 1)), null, new Point(13, 8.5), 8, 4.5);
        }),
        "stone" => Img(36, 32, dc =>
        {
            foreach (var x in new[] { 9.0, 20.0 })
            {
                var r = new Rect(x, 4, 7, 24);
                dc.DrawRectangle(L(0, 0, 1, 0, ("#5C93FF", 0), ("#1B47B8", 0.55), ("#0B1F66", 1)), P("#A9C8FF", 0.7), r);
                dc.DrawRectangle(L(0, 0, 0, 1, ("#4DFFFFFF", 0), ("#00FFFFFF", 1)), null, new Rect(x + 1.5, 6, 4, 20));
            }
        }),
        _ => Img(34, 34, dc => { MetalDisc(dc); Engraved(dc, new RectangleGeometry(new Rect(12, 10, 4, 14), 1, 1)); Engraved(dc, new RectangleGeometry(new Rect(18, 10, 4, 14), 1, 1)); }),
    };

    static void MetalDisc(DrawingContext dc)
    {
        dc.DrawEllipse(L(0, 0, 1, 1, ("#FFFFFF", 0), ("#9097A1", 0.55), ("#4C5259", 1)), null, new Point(17, 17), 16, 16);
        dc.DrawEllipse(R(0.42, 0.38, 0.75, ("#F2F3F5", 0), ("#C5C9CF", 0.55), ("#8C939C", 1)), null, new Point(17, 17), 13.6, 13.6);
        for (int i = 3; i < 13; i += 2) dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(i % 4 == 1 ? 26 : 18), 255, 255, 255)), 0.5), new Point(17, 17), i, i);
    }
    static void WoodDisc(DrawingContext dc)
    {
        dc.DrawEllipse(L(0, 0, 1, 1, ("#5A3E28", 0), ("#3A2818", 0.55), ("#1C120C", 1)), null, new Point(17, 17), 16, 16);
        dc.DrawEllipse(R(0.38, 0.32, 0.78, ("#8A6A48", 0), ("#6E5238", 0.45), ("#3E2A18", 1)), null, new Point(17, 17), 13.8, 13.8);
        for (int i = 4; i < 13; i += 3)
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(28, 40, 24, 12)), 0.7), new Point(17, 17), i, i);
        dc.DrawEllipse(L(0, 0, 0, 1, ("#4DFFFFFF", 0), ("#00FFFFFF", 1)), null, new Point(12, 9), 7, 3.5);
    }
    static void Engraved(DrawingContext dc, Geometry shape)
    {
        var shadow = shape.Clone(); shadow.Transform = new TranslateTransform(0.8, 1); shadow.Freeze();
        dc.DrawGeometry(S("#73000000"), null, shadow);
        dc.DrawGeometry(L(0, 0, 0, 1, ("#FFE9A3", 0), ("#D9A82E", 0.5), ("#9A6A12", 1)), P("#6E4A08", 0.6), shape);
    }
    static void Carved(DrawingContext dc, Geometry shape)
    {
        var shadow = shape.Clone(); shadow.Transform = new TranslateTransform(0.6, 0.8); shadow.Freeze();
        dc.DrawGeometry(S("#99000000"), null, shadow);
        dc.DrawGeometry(L(0, 0, 0, 1, ("#C4A078", 0), ("#8A6A48", 0.45), ("#4A3420", 1)), P("#2A1C10", 0.55), shape);
        dc.DrawGeometry(L(0, 0, 0, 1, ("#40FFFFFF", 0), ("#00FFFFFF", 1)), null, shape);
    }

    // ---------------- slider thumbs ----------------
    static DrawingImage Thumb(string kind) => kind switch
    {
        // polished river pebble sitting on the track
        "nature" => Img(18, 18, dc =>
        {
            dc.DrawEllipse(R(0.42, 0.35, 0.7, ("#8A7A68", 0), ("#5A5044", 0.55), ("#2E2820", 1)), P("#1C1812", 0.7), new Point(9, 9), 7.6, 7.2);
            dc.DrawEllipse(L(0, 0, 1, 1, ("#6A7A58", 0), ("#00000000", 1)), null, new Point(10.5, 10.5), 3.2, 2.6);
            dc.DrawEllipse(S("#B3FFFFFF"), null, new Point(6.5, 6.2), 2.0, 1.2);
        }),
        "glass" => Img(18, 18, dc =>
        {
            dc.DrawEllipse(R(0.4, 0.35, 0.7, ("#CCFFFFFF", 0), ("#33A9E4FF", 0.6), ("#9900B4E0", 1)), new Pen(S("#B3FFFFFF"), 0.8), new Point(9, 9), 7.5, 7.5);
            dc.DrawEllipse(S("#E6FFFFFF"), null, new Point(6.8, 6.3), 2.2, 1.4);
        }),
        // a round brilliant-cut sapphire seen from above
        "stone" => Img(18, 18, dc =>
        {
            dc.DrawEllipse(R(0.5, 0.5, 0.5, ("#5C93FF", 0), ("#1B47B8", 0.7), ("#0B1F66", 1)), P("#A9C8FF", 0.7), new Point(9, 9), 7.5, 7.5);
            var oct = new StreamGeometry();
            using (var g = oct.Open())
            {
                for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4 + Math.PI / 8; var p = new Point(9 + 4 * Math.Cos(a), 9 + 4 * Math.Sin(a)); if (i == 0) g.BeginFigure(p, true, true); else g.LineTo(p, true, false); }
            }
            oct.Freeze();
            dc.DrawGeometry(S("#334FA0FF"), P("#8DB4FF", 0.5), oct);
            for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4 + Math.PI / 8; dc.DrawLine(P("#668DB4FF", 0.4), new Point(9 + 4 * Math.Cos(a), 9 + 4 * Math.Sin(a)), new Point(9 + 7.5 * Math.Cos(a), 9 + 7.5 * Math.Sin(a))); }
            dc.DrawEllipse(S("#E6FFFFFF"), null, new Point(7, 6.5), 1.2, 0.8);
        }),
        // a knurled metal knob
        _ => Img(18, 18, dc =>
        {
            dc.DrawEllipse(L(0, 0, 1, 1, ("#F5F6F8", 0), ("#8F96A0", 1)), P("#4C5259", 0.6), new Point(9, 9), 8, 8);
            for (int i = 0; i < 24; i++) { double a = i * Math.PI / 12; dc.DrawLine(P(i % 2 == 0 ? "#59000000" : "#66FFFFFF", 0.5), new Point(9 + 6.2 * Math.Cos(a), 9 + 6.2 * Math.Sin(a)), new Point(9 + 7.8 * Math.Cos(a), 9 + 7.8 * Math.Sin(a))); }
            dc.DrawEllipse(R(0.4, 0.35, 0.7, ("#FFFFFF", 0), ("#B5BAC1", 1)), null, new Point(9, 9), 5.6, 5.6);
            dc.DrawEllipse(L(0, 0, 0, 1, ("#FFE9A3", 0), ("#B8861B", 1)), null, new Point(9, 9), 1.6, 1.6);
        }),
    };

    // ---------------- slider tracks ----------------
    static Brush Track(string kind, bool filled)
    {
        switch (kind)
        {
            case "nature":
                // wood groove; filled portion reads as damp moss
                return filled ? L(0, 0, 0, 1, ("#1A2E12", 0), ("#3F5C24", 0.45), ("#6A8438", 1))
                              : L(0, 0, 0, 1, ("#1C120C", 0), ("#3A2818", 0.55), ("#5A3E28", 1));
            case "glass":
                return filled ? L(0, 0, 0, 1, ("#E6E6FAFF", 0), ("#9952B8FF", 0.45), ("#CC2F8CFF", 1))
                              : L(0, 0, 0, 1, ("#66FFFFFF", 0), ("#1AFFFFFF", 0.5), ("#40FFFFFF", 1));
            case "stone":
                return filled ? L(0, 0, 0, 1, ("#0B1F66", 0), ("#3D7BFF", 0.55), ("#9EC0FF", 1))
                              : L(0, 0, 0, 1, ("#80000000", 0), ("#33000000", 0.6), ("#26FFFFFF", 1));
            default:
                return filled ? L(0, 0, 0, 1, ("#7A520C", 0), ("#E9C766", 0.5), ("#FFF1C2", 1))
                              : L(0, 0, 0, 1, ("#99000000", 0), ("#4D000000", 0.6), ("#4DFFFFFF", 1));
        }
    }

    // ---------------- toolbar separators ----------------
    static Brush Separator(string kind)
    {
        switch (kind)
        {
            case "nature":
                return L(0, 0, 1, 0, ("#1C120C", 0), ("#5A3E28", 0.45), ("#8A6A48", 0.55), ("#2A1C10", 1));
            case "glass": return L(0, 0, 0, 1, ("#00FFFFFF", 0), ("#99FFFFFF", 0.5), ("#00FFFFFF", 1));
            case "stone": return L(0, 0, 1, 0, ("#66000000", 0), ("#66000000", 0.5), ("#26FFFFFF", 0.5), ("#26FFFFFF", 1));
            default: return L(0, 0, 1, 0, ("#80000000", 0), ("#80000000", 0.5), ("#59FFFFFF", 0.5), ("#59FFFFFF", 1));
        }
    }
}
