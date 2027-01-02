using SkiaSharp;

namespace CutPro;

/// <summary>Shared Skia compositor. Preview and export call the same Render path.</summary>
public sealed class VEffectCompositor
{
    public IVEffectFrameSource Frames { get; }
    public IReadOnlyDictionary<string, string> Sources { get; }
    public VEffectCache Cache { get; }

    public VEffectCompositor(IVEffectFrameSource frames, IReadOnlyDictionary<string, string> sources, VEffectCache? cache = null)
    {
        Frames = frames;
        Sources = sources;
        Cache = cache ?? new VEffectCache();
    }

    public SKBitmap Render(VEffectDoc doc, double time, int? width = null, int? height = null)
    {
        doc = VEffectEval.ApplyControls(doc, null);
        int w = width ?? doc.Canvas.W;
        int h = height ?? doc.Canvas.H;
        var dest = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dest);
        canvas.Clear(SKColors.Black);
        canvas.Scale(w / (float)doc.Canvas.W, h / (float)doc.Canvas.H);

        var drawn = new Dictionary<string, SKBitmap>(StringComparer.Ordinal);
        // Bottom to top: last layer in the file is the bottom, matching the sample (title above clip).
        for (int i = doc.Layers.Count - 1; i >= 0; i--)
        {
            var layer = doc.Layers[i];
            if (!layer.Visible) continue;
            if (time < layer.InPoint - 1e-6 || time > layer.OutPoint + 1e-6) continue;
            if (layer.Type is "cutout" or "tracker")
            {
                // Phase 2. Do not invent a matte.
                continue;
            }
            var bmp = DrawLayer(doc, layer, time, drawn);
            drawn[layer.Id] = bmp;
            if (layer.TrackMatte != null && drawn.TryGetValue(layer.TrackMatte.Layer, out var matteSrc))
                ApplyMatte(bmp, matteSrc, layer.TrackMatte);
            using var paint = new SKPaint { BlendMode = BlendOf(layer.Blend), Color = SKColors.White.WithAlpha(AlphaOf(layer, time)) };
            canvas.DrawBitmap(bmp, 0, 0, paint);
        }
        foreach (var b in drawn.Values) b.Dispose();
        return dest;
    }

    SKBitmap DrawLayer(VEffectDoc doc, VEffectLayer layer, double time, Dictionary<string, SKBitmap> drawn)
    {
        int w = doc.Canvas.W, h = doc.Canvas.H;
        if (layer.MotionBlur)
            return DrawMotionBlur(doc, layer, time, drawn, w, h);
        return DrawLayerOnce(doc, layer, time, w, h);
    }

    SKBitmap DrawMotionBlur(VEffectDoc doc, VEffectLayer layer, double time, Dictionary<string, SKBitmap> drawn, int w, int h)
    {
        double shutter = Math.Clamp(layer.MotionBlurShutter, 0, 720) / 360.0;
        double dt = shutter / Math.Max(1, doc.Canvas.Fps);
        int samples = 5;
        var acc = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(acc);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 / samples)) };
        for (int i = 0; i < samples; i++)
        {
            double t = time - dt / 2 + dt * i / (samples - 1);
            using var one = DrawLayerOnce(doc, layer, t, w, h);
            canvas.DrawBitmap(one, 0, 0, paint);
        }
        return acc;
    }

    SKBitmap DrawLayerOnce(VEffectDoc doc, VEffectLayer layer, double time, int w, int h)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);

        var (px, py) = VEffectEval.Vec(layer.Transform.Position, time);
        double scale = VEffectEval.Num(layer.Transform.Scale, time, 100) / 100.0;
        double rot = VEffectEval.Num(layer.Transform.Rotation, time, 0);
        var (ax, ay) = VEffectEval.Vec(layer.Transform.Anchor, time);
        if (layer.Transform.Anchor.Value.Length == 1 && !layer.Transform.Anchor.Animated)
        {
            ax = 0.5; ay = 0.5;
        }

        bool writeOn = layer.Type == "shape" && layer.Stroke is { Points.Count: >= 2 };
        canvas.Save();
        if (!writeOn)
        {
            canvas.Translate((float)px, (float)py);
            canvas.RotateDegrees((float)rot);
            canvas.Scale((float)scale, (float)scale);
        }

        switch (layer.Type)
        {
            case "video":
            case "image":
                DrawMedia(canvas, layer, time, w, h, ax, ay);
                break;
            case "text":
                DrawText(canvas, doc, layer, ax, ay);
                break;
            case "shape":
                DrawShape(canvas, layer, time);
                break;
            case "adjustment":
                DrawAdjustment(canvas, w, h);
                break;
            case "shader":
                DrawShader(canvas, layer, time, w, h);
                break;
        }
        canvas.Restore();
        ApplyMasks(bmp, layer, time);
        if (layer.Effects is { Count: > 0 })
            VEffectFxApply.Apply(bmp, layer.Effects, time);
        return bmp;
    }

    void DrawMedia(SKCanvas canvas, VEffectLayer layer, double time, int w, int h, double ax, double ay)
    {
        string? path = Resolve(layer.Source);
        if (path == null) return;
        SKBitmap? frame = layer.Type == "image" && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? SKBitmap.Decode(path)
            : Frames.Frame(path, time, w, h);
        if (frame == null) return;
        canvas.DrawBitmap(frame, (float)(-frame.Width * ax), (float)(-frame.Height * ay));
        if (layer.Type == "image") frame.Dispose();
    }

    void DrawText(SKCanvas canvas, VEffectDoc doc, VEffectLayer layer, double ax, double ay)
    {
        string text = VEffectEval.Bind(layer.Text, doc, null);
        if (string.IsNullOrWhiteSpace(text)) text = layer.Name;
        using var paint = new SKPaint
        {
            Color = Parse(layer.Fill ?? "#FFD25A"),
            IsAntialias = true,
            TextSize = (float)Math.Max(8, layer.FontSize),
            Typeface = SKTypeface.FromFamilyName(layer.Font ?? "sans-serif", SKFontStyle.Bold),
            TextAlign = SKTextAlign.Center,
        };
        float maxW = Math.Max(32, doc.Canvas.W * 0.92f);
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
            lines.AddRange(WrapLine(raw, paint, maxW));
        if (lines.Count == 0) lines.Add(text);
        float lineH = paint.TextSize * 1.12f;
        // Keep the authored baseline on the last line so a wrapped title stays clear of the line under it.
        float y = paint.TextSize * 0.35f - (lines.Count - 1) * lineH;
        foreach (var line in lines)
        {
            canvas.DrawText(line, 0, y, paint);
            y += lineH;
        }
    }

    static List<string> WrapLine(string line, SKPaint paint, float maxW)
    {
        var lines = new List<string>();
        if (paint.MeasureText(line) <= maxW) { lines.Add(line); return lines; }
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cur = "";
        foreach (var word in words)
        {
            string next = cur.Length == 0 ? word : cur + " " + word;
            if (cur.Length > 0 && paint.MeasureText(next) > maxW)
            {
                lines.Add(cur);
                cur = word;
            }
            else cur = next;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }

    void DrawShape(SKCanvas canvas, VEffectLayer layer, double time)
    {
        if (layer.Stroke != null && layer.Stroke.Points.Count >= 2)
        {
            DrawWriteOn(canvas, layer, time);
            return;
        }
        var shape = layer.Shape ?? new VEffectShape();
        using var paint = new SKPaint { Color = Parse(shape.Fill), IsAntialias = true, Style = SKPaintStyle.Fill };
        float w = (float)shape.W, h = (float)shape.H;
        if (shape.Kind == "ellipse")
            canvas.DrawOval(new SKRect(-w / 2, -h / 2, w / 2, h / 2), paint);
        else
            canvas.DrawRoundRect(new SKRect(-w / 2, -h / 2, w / 2, h / 2), 4, 4, paint);
    }

    void DrawWriteOn(SKCanvas canvas, VEffectLayer layer, double time)
    {
        var stroke = layer.Stroke!;
        double a = Math.Clamp(VEffectEval.Num(stroke.TrimStart, time), 0, 1);
        double b = Math.Clamp(VEffectEval.Num(stroke.TrimEnd, time, 1), 0, 1);
        if (b < a) (a, b) = (b, a);
        using var path = new SKPath();
        var pts = stroke.Points;
        path.MoveTo((float)pts[0][0], (float)pts[0][1]);
        for (int i = 1; i < pts.Count; i++)
            path.LineTo((float)pts[i][0], (float)pts[i][1]);
        using var measure = new SKPathMeasure(path, false);
        float len = measure.Length;
        using var trimmed = new SKPath();
        measure.GetSegment((float)(a * len), (float)(b * len), trimmed, true);
        using var paint = new SKPaint
        {
            Color = Parse(stroke.Color),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = (float)stroke.Width,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };
        canvas.DrawPath(trimmed, paint);
    }

    static void DrawAdjustment(SKCanvas canvas, int w, int h)
    {
        using var paint = new SKPaint { Color = new SKColor(255, 210, 90, 28), BlendMode = SKBlendMode.Screen };
        canvas.DrawRect(new SKRect(-w, -h, w, h), paint);
    }

    static void DrawShader(SKCanvas canvas, VEffectLayer layer, double time, int w, int h)
    {
        string name = layer.Shader ?? "grain";
        double amount = layer.Uniforms != null && layer.Uniforms.TryGetValue("amount", out var a) ? a : 0.35;
        var rng = new Random(unchecked((int)(time * 30) * 997 + name.GetHashCode()));
        if (name is "scanlines")
        {
            using var paint = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(80 * amount)) };
            for (int y = 0; y < h; y += 4)
                canvas.DrawRect(new SKRect(-w / 2f, y - h / 2f, w / 2f, y - h / 2f + 1), paint);
            return;
        }
        if (name is "vignette")
        {
            using var paint = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(180 * amount)) };
            canvas.DrawOval(new SKRect(-w * 0.7f, -h * 0.7f, w * 0.7f, h * 0.7f), paint);
            return;
        }
        using var dot = new SKPaint { Color = SKColors.White.WithAlpha((byte)(90 * amount)), IsAntialias = true };
        int n = name == "snow" ? 80 : 220;
        for (int i = 0; i < n; i++)
        {
            float x = (float)(rng.NextDouble() * w - w / 2.0);
            float y = (float)(rng.NextDouble() * h - h / 2.0);
            if (name == "snow") y = (float)(((rng.NextDouble() + time * 0.15) % 1.0) * h - h / 2.0);
            canvas.DrawCircle(x, y, name == "snow" ? 2.2f : 1.1f, dot);
        }
    }

    void ApplyMasks(SKBitmap bmp, VEffectLayer layer, double time)
    {
        if (layer.Masks.Count == 0) return;
        using var mask = new SKBitmap(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var mc = new SKCanvas(mask);
        mc.Clear(SKColors.Transparent);
        foreach (var m in layer.Masks)
        {
            double x = VEffectEval.Num(m.X, time);
            double y = VEffectEval.Num(m.Y, time);
            double mw = VEffectEval.Num(m.W, time, 100);
            double mh = VEffectEval.Num(m.H, time, 100);
            double feather = Math.Max(0, VEffectEval.Num(m.Feather, time));
            using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
            if (feather > 0.5) paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(feather / 2));
            var rect = new SKRect((float)(x - mw / 2), (float)(y - mh / 2), (float)(x + mw / 2), (float)(y + mh / 2));
            if (m.Type == "rect") mc.DrawRect(rect, paint);
            else mc.DrawOval(rect, paint);
        }
        using var canvas = new SKCanvas(bmp);
        using var p = new SKPaint { BlendMode = layer.Masks.Any(m => m.Invert) ? SKBlendMode.DstOut : SKBlendMode.DstIn };
        canvas.DrawBitmap(mask, 0, 0, p);
    }

    static void ApplyMatte(SKBitmap layer, SKBitmap matte, VEffectMatte spec)
    {
        int w = Math.Min(layer.Width, matte.Width);
        int h = Math.Min(layer.Height, matte.Height);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var m = matte.GetPixel(x, y);
            int a = spec.Mode == "luma"
                ? (m.Red * 3 + m.Green * 6 + m.Blue) / 10
                : m.Alpha;
            if (spec.Invert) a = 255 - a;
            var p = layer.GetPixel(x, y);
            layer.SetPixel(x, y, p.WithAlpha((byte)(p.Alpha * a / 255)));
        }
    }

    string? Resolve(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        if (Sources.TryGetValue(source, out var path)) return path;
        // Library transitions name clipA / clipB. A single-clip preview falls back to clip.
        if (source is "clipA" or "clipB" && Sources.TryGetValue("clip", out path)) return path;
        return File.Exists(source) ? source : null;
    }

    static byte AlphaOf(VEffectLayer layer, double time)
    {
        double o = VEffectEval.Num(layer.Transform.Opacity, time, 1);
        if (o > 1.01) o /= 100.0;
        return (byte)Math.Clamp((int)Math.Round(o * 255), 0, 255);
    }

    static SKBlendMode BlendOf(string blend) => blend.Trim().ToLowerInvariant() switch
    {
        "multiply" => SKBlendMode.Multiply,
        "screen" => SKBlendMode.Screen,
        "overlay" => SKBlendMode.Overlay,
        "add" => SKBlendMode.Plus,
        "softlight" or "soft-light" => SKBlendMode.SoftLight,
        _ => SKBlendMode.SrcOver,
    };

    public static SKColor Parse(string hex)
    {
        hex = (hex ?? "").Trim().TrimStart('#');
        if (hex.Length == 6) hex = "FF" + hex;
        if (hex.Length != 8 || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var v))
            return new SKColor(255, 210, 90);
        return new SKColor((byte)(v >> 16), (byte)(v >> 8), (byte)v, (byte)(v >> 24));
    }
}
