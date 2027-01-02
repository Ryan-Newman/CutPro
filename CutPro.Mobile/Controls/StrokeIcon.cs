using Microsoft.Maui.Graphics;

namespace CutPro.Mobile;

/// <summary>Spec icon set: 24×24 paths, 1.8 stroke, round caps and joins.</summary>
public sealed class StrokeIcon : GraphicsView
{
    public StrokeIcon(string name, Color color, double size, bool fill = false)
    {
        WidthRequest = size;
        HeightRequest = size;
        Drawable = new IconDrawable(name, color, fill);
        BackgroundColor = Colors.Transparent;
    }

    sealed class IconDrawable : IDrawable
    {
        readonly string name;
        readonly Color color;
        readonly bool fill;

        public IconDrawable(string name, Color color, bool fill)
        {
            this.name = name;
            this.color = color;
            this.fill = fill || name is "play" or "pause";
        }

        public void Draw(ICanvas canvas, RectF dirty)
        {
            float size = Math.Min(dirty.Width, dirty.Height);
            if (size < 2) return;
            canvas.SaveState();
            canvas.Translate(dirty.X + (dirty.Width - size) / 2, dirty.Y + (dirty.Height - size) / 2);
            canvas.Scale(size / 24f, size / 24f);
            canvas.StrokeColor = color;
            canvas.FillColor = color;
            canvas.StrokeSize = (float)DesignTokens.StrokeWidth(ThemeService.Store.Layout);
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;

            if (name == "cc")
            {
                var box = new PathF();
                box.AppendRoundedRectangle(3, 6, 18, 12, 2.5f);
                canvas.DrawPath(box);
                canvas.FontSize = 7.5f;
                canvas.FontColor = color;
                canvas.DrawString("CC", 3, 6, 18, 12, HorizontalAlignment.Center, VerticalAlignment.Center);
                canvas.RestoreState();
                return;
            }

            string d = name switch
            {
                "play" => "M8 5l11 7-11 7z",
                "pause" => "M7 5h3v14H7zM14 5h3v14h-3z",
                _ => Paths.TryGetValue(name, out var p) ? p : "",
            };
            if (d.Length == 0)
            {
                canvas.RestoreState();
                return;
            }
            var path = SvgPath.Parse(d);
            if (fill) canvas.FillPath(path);
            else canvas.DrawPath(path);
            canvas.RestoreState();
        }
    }

    static readonly Dictionary<string, string> Paths = new()
    {
        ["plus"] = "M12 5v14M5 12h14",
        ["scissors"] = "M8.5 8.5L20 18M8.5 15.5L20 6",
        ["text"] = "M5 6h14M12 6v13",
        ["music"] = "M9 18V6l10-2v12",
        ["spark"] = "M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z",
        ["share"] = "M12 15V4M8 8l4-4 4 4M5 13v6h14v-6",
        ["undo"] = "M9 14L4 9l5-5M4 9h10a6 6 0 0 1 0 12h-3",
        ["redo"] = "M15 14l5-5-5-5M20 9H10a6 6 0 0 0 0 12h3",
        ["home"] = "M4 11l8-7 8 7v9h-5v-6H9v6H4z",
        ["folder"] = "M3 7h6l2 2h10v10H3z",
        ["cal"] = "M4 6h16v14H4zM4 10h16M9 3v4M15 3v4",
        ["check"] = "M5 12l5 5 9-10",
        ["chevR"] = "M9 6l6 6-6 6",
        ["chevL"] = "M15 6l-6 6 6 6",
        ["back"] = "M20 12H5M11 6l-6 6 6 6",
        ["save"] = "M6 3h12v18l-6-4-6 4z",
        ["cursor"] = "M5 3l14 8-6 2-2 6z",
        ["shape"] = "M4 4h16v16H4z",
        ["person"] = "M12 4a4 4 0 1 1 0 8a4 4 0 1 1 0-8M4 21a8 8 0 0 1 16 0",
        ["track"] = "M12 3v4M12 17v4M3 12h4M17 12h4M12 8a4 4 0 1 1 0 8a4 4 0 1 1 0-8",
        ["chevD"] = "M6 9l6 6 6-6",
        ["mic"] = "M9 6a3 3 0 0 1 6 0v5a3 3 0 0 1-6 0zM5 11a7 7 0 0 0 14 0M12 18v3",
        ["crop"] = "M7 3v14h14M3 7h14v14",
        ["wave"] = "M4 12h1M8 8v8M12 5v14M16 8v8M20 11v2",
        ["trash"] = "M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13",
        ["heart"] = "M12 20s-7-4.5-7-10a4 4 0 0 1 7-2.5A4 4 0 0 1 19 10c0 5.5-7 10-7 10z",
        ["search"] = "M10 4a6 6 0 1 1 0 12a6 6 0 1 1 0-12M15 15l5 5",
        ["vol"] = "M4 10v4h4l5 4V6L8 10zM16 9a4 4 0 0 1 0 6",
        ["layers"] = "M12 4l9 5-9 5-9-5zM3 14l9 5 9-5",
        ["x"] = "M6 6l12 12M18 6L6 18",
        ["gear"] = "M12 8a4 4 0 1 1 0 8a4 4 0 1 1 0-8M12 2v3M12 19v3M2 12h3M19 12h3",
        ["pencil"] = "M4 20l4-1L19 8l-3-3L5 16zM14 6l3 3",
        ["down"] = "M12 4v11M8 11l4 4 4-4M5 20h14",
        ["full"] = "M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5",
        ["grid"] = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z",
        ["speed"] = "M12 13l4-4M4 17a8 8 0 1 1 16 0",
        ["book"] = "M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2zM4 19V5",
        ["user"] = "M12 4a4 4 0 1 1 0 8a4 4 0 1 1 0-8M4 21a8 8 0 0 1 16 0",
        ["film"] = "M4 4h16v16H4zM8 4v16M16 4v16M4 9h4M16 9h4M4 15h4M16 15h4",
        ["send"] = "M4 12l16-8-6 16-3-7z",
        ["wand"] = "M4 20L15 9M14 4v2M19 9h2M17.5 5.5l1.4-1.4M14 8l2 2",
        ["bolt"] = "M13 3L5 14h6l-1 7 8-11h-6z",
        ["more"] = "M5 12h.01M12 12h.01M19 12h.01",
        ["image"] = "M4 5h16v14H4zM4 16l5-5 4 4 3-3 4 4",
        ["type"] = "M5 7V5h14v2M12 5v14M9 19h6",
        ["split"] = "M12 3v18M8 7l-4 5 4 5M16 7l4 5-4 5",
    };
}

static class SvgPath
{
    public static PathF Parse(string d)
    {
        var path = new PathF();
        int i = 0;
        float cx = 0, cy = 0, sx = 0, sy = 0;
        char cmd = 'M';
        while (i < d.Length)
        {
            Skip(d, ref i);
            if (i >= d.Length) break;
            if (char.IsLetter(d[i])) cmd = d[i++];
            bool rel = char.IsLower(cmd);
            char c = char.ToUpperInvariant(cmd);
            switch (c)
            {
                case 'M':
                {
                    float x = Num(d, ref i), y = Num(d, ref i);
                    if (rel) { x += cx; y += cy; }
                    path.MoveTo(x, y);
                    cx = sx = x; cy = sy = y;
                    cmd = rel ? 'l' : 'L';
                    break;
                }
                case 'L':
                {
                    float x = Num(d, ref i), y = Num(d, ref i);
                    if (rel) { x += cx; y += cy; }
                    path.LineTo(x, y);
                    cx = x; cy = y;
                    break;
                }
                case 'H':
                {
                    float x = Num(d, ref i);
                    if (rel) x += cx;
                    path.LineTo(x, cy);
                    cx = x;
                    break;
                }
                case 'V':
                {
                    float y = Num(d, ref i);
                    if (rel) y += cy;
                    path.LineTo(cx, y);
                    cy = y;
                    break;
                }
                case 'C':
                {
                    float x1 = Num(d, ref i), y1 = Num(d, ref i), x2 = Num(d, ref i), y2 = Num(d, ref i), x = Num(d, ref i), y = Num(d, ref i);
                    if (rel) { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x += cx; y += cy; }
                    path.CurveTo(x1, y1, x2, y2, x, y);
                    cx = x; cy = y;
                    break;
                }
                case 'S':
                {
                    float x2 = Num(d, ref i), y2 = Num(d, ref i), x = Num(d, ref i), y = Num(d, ref i);
                    if (rel) { x2 += cx; y2 += cy; x += cx; y += cy; }
                    path.CurveTo(cx, cy, x2, y2, x, y);
                    cx = x; cy = y;
                    break;
                }
                case 'A':
                {
                    float rx = Num(d, ref i), ry = Num(d, ref i), rot = Num(d, ref i);
                    float large = Num(d, ref i), sweep = Num(d, ref i);
                    float x = Num(d, ref i), y = Num(d, ref i);
                    if (rel) { x += cx; y += cy; }
                    Arc(path, cx, cy, rx, ry, rot, large != 0, sweep != 0, x, y);
                    cx = x; cy = y;
                    break;
                }
                case 'Z':
                    path.Close();
                    cx = sx; cy = sy;
                    break;
                default:
                    i++;
                    break;
            }
        }
        return path;
    }

    static void Arc(PathF path, float x1, float y1, float rx, float ry, float rotDeg, bool large, bool sweep, float x2, float y2)
    {
        if (rx == 0 || ry == 0) { path.LineTo(x2, y2); return; }
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        double phi = rotDeg * Math.PI / 180.0;
        double cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (x1 - x2) / 2.0, dy = (y1 - y2) / 2.0;
        double x1p = cos * dx + sin * dy;
        double y1p = -sin * dx + cos * dy;
        double rx2 = rx * rx, ry2 = ry * ry;
        double lam = x1p * x1p / rx2 + y1p * y1p / ry2;
        if (lam > 1) { double s = Math.Sqrt(lam); rx = (float)(rx * s); ry = (float)(ry * s); rx2 = rx * rx; ry2 = ry * ry; }
        double num = rx2 * ry2 - rx2 * y1p * y1p - ry2 * x1p * x1p;
        double den = rx2 * y1p * y1p + ry2 * x1p * x1p;
        double coef = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
        double cxp = coef * (rx * y1p / ry);
        double cyp = coef * -(ry * x1p / rx);
        double cx = cos * cxp - sin * cyp + (x1 + x2) / 2.0;
        double cy = sin * cxp + cos * cyp + (y1 + y2) / 2.0;
        double theta1 = Math.Atan2((y1p - cyp) / ry, (x1p - cxp) / rx);
        double theta2 = Math.Atan2((-y1p - cyp) / ry, (-x1p - cxp) / rx);
        double delta = theta2 - theta1;
        if (!sweep && delta > 0) delta -= 2 * Math.PI;
        if (sweep && delta < 0) delta += 2 * Math.PI;
        int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 8)));
        for (int s = 1; s <= steps; s++)
        {
            double t = theta1 + delta * s / steps;
            double x = cos * rx * Math.Cos(t) - sin * ry * Math.Sin(t) + cx;
            double y = sin * rx * Math.Cos(t) + cos * ry * Math.Sin(t) + cy;
            path.LineTo((float)x, (float)y);
        }
    }

    static void Skip(string d, ref int i)
    {
        while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ',')) i++;
    }

    static float Num(string d, ref int i)
    {
        Skip(d, ref i);
        int start = i;
        if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
        while (i < d.Length && (char.IsDigit(d[i]) || d[i] == '.')) i++;
        if (i < d.Length && (d[i] == 'e' || d[i] == 'E'))
        {
            i++;
            if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
            while (i < d.Length && char.IsDigit(d[i])) i++;
        }
        return float.Parse(d[start..i], System.Globalization.CultureInfo.InvariantCulture);
    }
}
