using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>
/// Adjustment layers: a clip with no picture of its own whose Lumetri colour (grade, look, curves, wheels, vignette), Gaussian blur,
/// look effects (sharpen / glow / grain / VHS / glitch) and node comp apply to everything on the tracks below it while it is on screen;
/// its opacity, keyframes and fades are the strength. Motion (scale / position / rotation) and object masks spatially gate the result
/// (Premiere-style power window). One rule both sides follow, at strength s: blur by radius·s, then colour mixed s of the way to the grade,
/// then look effects / node comp mixed by s, then the vignette at s; then lerp(original, adjusted, gate). Preview: full-frame path keeps
/// blur on adjIn and LutEffect on below; gated path keeps the unadjusted tree visible and overlays a VisualBrush copy with the same
/// effects under an OpacityMask. Export (<see cref="Graph"/>): the composite's frames under the clip → the same chain → optional
/// maskedmerge with the gate. On V1 it has nothing below.
/// </summary>
public static class Adjust
{
    public static bool Is(Clip c) => c.Kind == ClipKind.Adjustment;
    /// <summary>Tracks below an adjustment layer exist (V3 → V2 + V1, V2 → V1).</summary>
    public static bool Works(Clip c) => Is(c) && c.Track < Tracks.V1;     // (any video track above V1: something is below it)

    /// <summary>The strength at t: opacity (keyframed) × fades.</summary>
    public static double Strength(Clip c, double t) => Math.Clamp(Anim.Value(c, AnimProp.Opacity, t) / 100 * c.Fade(t), 0, 1);
    /// <summary>Blur radius (logical px) at t: the clip's (keyframed) blur × strength.</summary>
    public static double Radius(Clip c, double t) => Math.Max(0, Anim.Value(c, AnimProp.Blur, t)) * Strength(c, t);
    public static bool Blurs(Clip c) => c.Blur > 0.05 || Anim.IsAnimated(c, AnimProp.Blur);

    /// <summary>Look effects or an active node comp on this adjustment layer.</summary>
    public static bool HasLooks(Clip c) => Looks.Active(c.Looks) || NodeComp.Active(c.Comp);

    /// <summary>Non-default motion: the placed rectangle is smaller / moved / turned, so it acts as a spatial window.</summary>
    public static bool HasTransform(Clip c, double t)
    {
        if (Math.Abs(Anim.Value(c, AnimProp.Scale, t) - 100) > 0.05) return true;
        if (Math.Abs(Anim.Value(c, AnimProp.X, t)) > 0.05 || Math.Abs(Anim.Value(c, AnimProp.Y, t)) > 0.05) return true;
        if (Math.Abs(Anim.Value(c, AnimProp.Rotation, t)) > 0.05) return true;
        if (Math.Abs(Anim.Value(c, AnimProp.AnchorX, t)) > 0.05 || Math.Abs(Anim.Value(c, AnimProp.AnchorY, t)) > 0.05) return true;
        return false;
    }

    /// <summary>Enabled object masks that gate where the adjustment applies.</summary>
    public static List<ObjectMask> GateMasks(Clip c) => c.Masks.Where(m => m.Enabled).ToList();

    /// <summary>True when the adjustment is spatially limited (transform window and/or object masks).</summary>
    public static bool SpatiallyLimited(Clip c, double t) => HasTransform(c, t) || GateMasks(c).Count > 0;

    /// <summary>Colour, blur, vignette or look effects worth applying (spatial gates only matter when one of these is on).</summary>
    public static bool Effects(Clip c) =>
        Grade.For(c.Grade) != null || c.Grade is { HasVignette: true } || Blurs(c) || HasLooks(c);

    // ---------------- preview ----------------
    // The preview's LUT is 17³ (every second entry of the grade's 33³ — no interpolation lost making it), laid out as 5×4 cells of 17×17
    // (cell = blue slice, x = red, y = green): 85×68 entries. WPF stretches a shader's brush input to the element's size and its lookups land
    // half a texel either way, so an entry must cover a few screen pixels to be read exactly — 85×68 does on any monitor over ~255×204. The
    // export uses the same 17³ cube (Small), so both sides interpolate the same numbers.
    public const int Nodes = 17;
    const int CellsX = 5, CellsY = 4;
    static readonly Dictionary<string, ImageBrush> textures = new();
    static readonly Dictionary<string, Grade.Lut> smalls = new();
    /// <summary>The 17³ LUT an adjustment layer uses (preview shader and export cube alike).</summary>
    public static Grade.Lut Small(Grade.Lut lut)
    {
        lock (smalls)
        {
            if (smalls.TryGetValue(lut.Sig, out var s)) return s;
            int n = lut.Size, m = Nodes, step = (n - 1) / (m - 1);
            var d = new float[m * m * m * 3];
            for (int r = 0; r < m; r++) for (int g = 0; g < m; g++) for (int b = 0; b < m; b++)
                    {
                        int so = ((r * step * n + g * step) * n + b * step) * 3, o = ((r * m + g) * m + b) * 3;
                        d[o] = lut.D[so]; d[o + 1] = lut.D[so + 1]; d[o + 2] = lut.D[so + 2];
                    }
            if (smalls.Count > 32) smalls.Clear();
            return smalls[lut.Sig] = new Grade.Lut(d, m, lut.Sig + "/17");
        }
    }
    /// <summary>The preview's LUT texture (85×68, one pixel per entry; the element carrying the effect realises it nearest-neighbour).</summary>
    public static ImageBrush Texture(Grade.Lut lut)
    {
        if (textures.TryGetValue(lut.Sig, out var b)) return b;
        var sm = lut.Size == Nodes ? lut : Small(lut);
        int m = Nodes, w = CellsX * m, h = CellsY * m;
        var px = new byte[w * h * 4];
        for (int bl = 0; bl < m; bl++)
            for (int g = 0; g < m; g++)
                for (int r = 0; r < m; r++)
                {
                    int d = ((r * m + g) * m + bl) * 3, x = bl % CellsX * m + r, y = bl / CellsX * m + g, i = (y * w + x) * 4;
                    px[i] = Q(sm.D[d + 2]); px[i + 1] = Q(sm.D[d + 1]); px[i + 2] = Q(sm.D[d]); px[i + 3] = 255;
                }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); bmp.Freeze();
        b = new ImageBrush(bmp) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.NearestNeighbor);
        b.Freeze();
        if (textures.Count > 32) textures.Clear();
        textures[lut.Sig] = b;
        return b;
    }
    static byte Q(float v) => (byte)Math.Clamp((int)Math.Round(v * 255), 0, 255);

    /// <summary>Preview OpacityMask for the adjustment gate at t (white = apply). Null = full frame (no spatial limit).</summary>
    public static Brush? GateBrush(Editor ed, Clip c, double t)
    {
        if (!SpatiallyLimited(c, t)) return null;
        int w = Editor.W, h = Editor.H;
        var full = new Rect(0, 0, w, h);
        Geometry? area = null;
        var masks = GateMasks(c);
        if (masks.Count > 0)
        {
            int frame = Editor.SourceFrame(c, t);
            foreach (var m in masks)
            {
                var polys = ed.MaskTracks.GetValueOrDefault(m.Id)?.At(frame);
                var outline = MaskGeometry.Outline(polys, w, h, m.Expand);
                var piece = MaskGeometry.Area(outline, w, h, m.Invert, m.Feather);
                if (piece == null) continue;
                area = area == null ? piece : new CombinedGeometry(GeometryCombineMode.Union, area, piece);
            }
        }
        if (HasTransform(c, t))
        {
            var (x, y, pw, ph, rot) = Editor.Placement(null, c, t);
            Transform? rt = Math.Abs(rot) > 1e-6 ? new RotateTransform(rot, x + pw / 2, y + ph / 2) : null;
            var rect = new RectangleGeometry(new Rect(x, y, Math.Max(1, pw), Math.Max(1, ph)), 0, 0, rt);
            area = area == null ? rect : new CombinedGeometry(GeometryCombineMode.Intersect, area, rect);
        }
        if (area == null) return null;   // masks empty and no transform → full frame
        // feather: soft edge via a blurred white fill (same idea as MaskExport / MaskFxHost)
        double feather = masks.Count > 0 ? masks.Max(m => m.Feather) : 0;
        var canvas = new System.Windows.Controls.Canvas { Width = w, Height = h, Background = Brushes.Black };
        var path = new System.Windows.Shapes.Path { Data = area, Fill = Brushes.White, Effect = TitleVisual.Blur(feather) };
        canvas.Children.Add(path);
        canvas.Measure(new Size(w, h)); canvas.Arrange(new Rect(0, 0, w, h)); canvas.UpdateLayout();
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(canvas);
        var brush = new ImageBrush(rtb)
        {
            Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = full,
            ViewportUnits = BrushMappingMode.Absolute, Viewport = full
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>One grey frame (255 = apply) for the transform window at t, w×h output pixels.</summary>
    public static byte[] TransformGateFrame(Clip c, double t, int w, int h, double scale)
    {
        var g = new byte[w * h];
        if (!HasTransform(c, t)) { Array.Fill(g, (byte)255); return g; }
        var (x, y, pw, ph, rot) = Editor.Placement(null, c, t);
        var root = new System.Windows.Controls.Grid { Width = w, Height = h, Background = Brushes.Black };
        var canvas = new System.Windows.Controls.Canvas { Width = w, Height = h };
        Transform? rt = Math.Abs(rot) > 1e-6 ? new RotateTransform(rot, (x + pw / 2) * scale, (y + ph / 2) * scale) : null;
        var rect = new System.Windows.Shapes.Rectangle
        {
            Width = Math.Max(1, pw * scale), Height = Math.Max(1, ph * scale), Fill = Brushes.White,
            RenderTransform = rt, RenderTransformOrigin = new Point(0, 0)
        };
        System.Windows.Controls.Canvas.SetLeft(rect, x * scale); System.Windows.Controls.Canvas.SetTop(rect, y * scale);
        canvas.Children.Add(rect); root.Children.Add(canvas);
        root.Measure(new Size(w, h)); root.Arrange(new Rect(0, 0, w, h)); root.UpdateLayout();
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        var px = new byte[w * h * 4]; rtb.CopyPixels(px, w * 4, 0);
        for (int i = 0; i < g.Length; i++) g[i] = px[i * 4 + 1];
        return g;
    }

    const string Hlsl = @"
sampler2D input : register(s0);
sampler2D lut : register(s1);
float4 k : register(c0);                       // x = strength
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 c = tex2D(input, uv);
    float a = max(c.a, 0.002);
    float3 rgb = saturate(c.rgb / a);           // straight colour (WPF hands premultiplied pixels)
    float3 s = rgb * 16;
    float3 f = frac(s);
    float3 i0 = s - f;
    float3 i1 = min(i0 + 1, 16);
    float2 bb = float2(i0.b, i1.b) / 5 + 0.0001;
    float2 cy = floor(bb);
    float2 cx = floor((bb - cy) * 5 + 0.01);
    float4 o = float4(cx.x, cy.x, cx.y, cy.y) * 17 + 0.5;   // the two slices' first entry (+ half an entry)
    float4 r = float4(i0.r, i1.r, i0.g, i1.g);
    float2 sz = float2(1.0 / 85, 1.0 / 68);
    float3 a00 = tex2D(lut, (o.xy + r.xz) * sz).rgb;
    float3 a10 = tex2D(lut, (o.xy + r.yz) * sz).rgb;
    float3 a01 = tex2D(lut, (o.xy + r.xw) * sz).rgb;
    float3 a11 = tex2D(lut, (o.xy + r.yw) * sz).rgb;
    float3 b00 = tex2D(lut, (o.zw + r.xz) * sz).rgb;
    float3 b10 = tex2D(lut, (o.zw + r.yz) * sz).rgb;
    float3 b01 = tex2D(lut, (o.zw + r.xw) * sz).rgb;
    float3 b11 = tex2D(lut, (o.zw + r.yw) * sz).rgb;
    float3 sa = lerp(lerp(a00, a10, f.r), lerp(a01, a11, f.r), f.g);
    float3 sb = lerp(lerp(b00, b10, f.r), lerp(b01, b11, f.r), f.g);
    float3 g = lerp(sa, sb, f.b);
    return float4(lerp(rgb, g, k.x) * c.a, c.a);
}";
    static PixelShader? shader; static bool tried;
    public static string? CompileError;
    public static PixelShader? Shader()
    {
        if (tried) return shader;
        tried = true;
        try
        {
            var code = Blend.Compile(Hlsl, "ps_2_0");
            var ps = new PixelShader(); ps.SetStreamSource(new MemoryStream(code)); ps.Freeze();
            shader = ps;
        }
        catch (Exception ex) { CompileError = ex.Message; }
        return shader;
    }

    // ---------------- export ----------------
    /// <summary>The filter chain from the composite's frames under the clip ([in], 0-based, the clip's length) to the adjusted frames ([out],
    /// gbrap): blur (transparent outside the frame, strength-scaled radius per frame), the colour mixed by strength, look effects / node comp
    /// mixed by strength, the vignette at strength. cmd: a sendcmd file for the per-frame values when they change; inputs: extra inputs
    /// (the vignette PNG) appended by the caller.</summary>
    public static string Graph(Clip c, string tag, string inLabel, string outLabel, int w, int h, double scale, string? cube, string? vignettePng, int vignetteInput,
                               List<string> temps)
    {
        double fps = TimeUtil.Fps;
        int n = Math.Max(1, (int)Math.Round(c.Dur * fps));
        var s = new double[n]; var rad = new double[n];
        for (int k = 0; k < n; k++) { double t = c.Start + k / fps; s[k] = Strength(c, t); rad[k] = Radius(c, t); }
        bool varies = s.Any(v => Math.Abs(v - s[0]) > 1e-4) || rad.Any(v => Math.Abs(v - rad[0]) > 1e-3);
        double maxR = rad.Max();
        var sb = new StringBuilder();
        string F(double d) => d.ToString("0.#####", CultureInfo.InvariantCulture);
        string cur = inLabel;
        string? cmdFile = null;
        string looksGraph = Looks.ColourGraph(c, h, tag, w);   // (look effects + node comp — same as clip ColourGraph)
        bool looks = looksGraph.Length > 0;
        if (varies)
        {
            var cmd = new StringBuilder();
            for (int k = 0; k < n; k++)
            {
                cmd.Append(F(k / fps)).Append(" [enter] colorchannelmixer@as").Append(tag).Append(" aa ").Append(F(s[k])).Append(';');
                if (maxR > 0.05) cmd.Append(" gblur@ab").Append(tag).Append(" sigma ").Append(F(rad[k] > 0.05 ? Exporter.BlurSigma(rad[k] * scale) : 0.01)).Append(';');
                if (vignettePng != null) cmd.Append(" colorchannelmixer@av").Append(tag).Append(" aa ").Append(F(s[k])).Append(';');
                if (looks) cmd.Append(" colorchannelmixer@alk").Append(tag).Append(" aa ").Append(F(s[k])).Append(';');
                cmd.Append('\n');
            }
            cmdFile = $"cutpro_adj_{Guid.NewGuid().ToString("N")[..8]}_{tag}.txt";
            File.WriteAllText(Path.Combine(Path.GetTempPath(), cmdFile), cmd.ToString()); temps.Add(Path.Combine(Path.GetTempPath(), cmdFile));
        }
        sb.Append($"[{cur}]format=gbrap" + (cmdFile != null ? $",sendcmd=f={cmdFile}" : ""));
        if (maxR > 0.05)
        {
            // like WPF's BlurEffect on the canvas: transparent beyond the frame, blurred premultiplied
            double sigma = Exporter.BlurSigma(maxR * scale);
            int pad = 2 * (int)Math.Ceiling((3 * sigma + 2) / 2);
            sb.Append($",pad=iw+{2 * pad}:ih+{2 * pad}:{pad}:{pad}:color=black@0,gblur@ab{tag}=sigma={F(Exporter.BlurSigma(rad[0] * scale > 0.05 ? rad[0] * scale : 0.01))},crop={w}:{h}:{pad}:{pad},unpremultiply=inplace=1");
        }
        sb.Append($"[ab{tag}]\n");
        cur = $"ab{tag}";
        if (cube != null)
        {
            // colour: mixed s of the way to the grade (the LUT on straight colours; the alpha a blur left stays)
            sb.Append($"[{cur}]split[am{tag}][ag{tag}]\n");
            sb.Append($"[ag{tag}]lut3d=file={cube}:interp=trilinear,colorchannelmixer@as{tag}=aa={F(s[0])}[al{tag}]\n");
            sb.Append($"[am{tag}][al{tag}]overlay=format=rgb[ac{tag}]\n");
            cur = $"ac{tag}";
        }
        if (looks)
        {
            // look effects / node comp: mixed s of the way (same overlay pattern as colour)
            sb.Append($"[{cur}]split[alm{tag}][alg{tag}]\n");
            sb.Append($"[alg{tag}]{looksGraph},colorchannelmixer@alk{tag}=aa={F(s[0])}[alk{tag}]\n");
            sb.Append($"[alm{tag}][alk{tag}]overlay=format=rgb[alc{tag}]\n");
            cur = $"alc{tag}";
        }
        if (vignettePng != null)
        {
            sb.Append($"[{vignetteInput}:v]format=rgba,colorchannelmixer@av{tag}=aa={F(s[0])}[avg{tag}]\n");
            sb.Append($"[{cur}][avg{tag}]overlay=format=rgb:shortest=1[avo{tag}]\n");
            cur = $"avo{tag}";
        }
        sb.Append($"[{cur}]format=gbrap[{outLabel}]\n");
        return sb.ToString();
    }

    /// <summary>Spatial gate merge after <see cref="Graph"/>: union of object-mask greys, intersect transform grey when both
    /// exist, then maskedmerge(original, adjusted, gate). maskInputs: "clipId|maskId" → ffmpeg input index.</summary>
    public static string BuildGateMerge(Clip c, string tag, string origLabel, string adjLabel, string outLabel,
                                        Dictionary<string, int> maskInputs, int xfInput, bool useTransform)
    {
        var sb = new StringBuilder();
        var masks = GateMasks(c);
        var maskLabels = new List<string>();
        int i = 0;
        foreach (var mk in masks)
        {
            string key = $"{c.Id}|{mk.Id}";
            if (!maskInputs.TryGetValue(key, out int mi)) continue;
            string lab = $"agm{tag}_{i++}";
            sb.AppendLine($"[{mi}:v]format=gray,settb={TimeUtil.Tb},setpts=N[{lab}]");
            maskLabels.Add(lab);
        }
        string? xfLab = null;
        if (useTransform && xfInput >= 0)
        {
            xfLab = $"agx{tag}";
            sb.AppendLine($"[{xfInput}:v]format=gray,settb={TimeUtil.Tb},setpts=N[{xfLab}]");
        }

        string gate;
        if (maskLabels.Count == 0 && xfLab == null)
        {
            sb.AppendLine($"[{adjLabel}]format=gbrap[{outLabel}]");
            return sb.ToString();
        }
        if (maskLabels.Count == 0)
            gate = xfLab!;
        else
        {
            string u = maskLabels[0];
            for (int k = 1; k < maskLabels.Count; k++)
            {
                string o = $"agu{tag}_{k}";
                sb.AppendLine($"[{u}][{maskLabels[k]}]blend=all_mode=lighten[{o}]");
                u = o;
            }
            if (xfLab != null)
            {
                string o = $"agi{tag}";
                sb.AppendLine($"[{u}][{xfLab}]blend=all_mode=multiply[{o}]");
                gate = o;
            }
            else gate = u;
        }
        sb.AppendLine($"[{gate}]format=gbrp[agk{tag}]");
        sb.AppendLine($"[{origLabel}]format=gbrp[ago{tag}]");
        sb.AppendLine($"[{adjLabel}]format=gbrp[aga{tag}]");
        sb.AppendLine($"[ago{tag}][aga{tag}][agk{tag}]maskedmerge,format=gbrap[{outLabel}]");
        return sb.ToString();
    }
}

/// <summary>The preview's adjustment colour: the tracks below (Input) through the grade's LUT (<see cref="Adjust.Texture"/>), mixed by Strength.</summary>
public sealed class LutEffect : ShaderEffect
{
    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(LutEffect), 0, SamplingMode.NearestNeighbor);
    public static readonly DependencyProperty LutProperty = RegisterPixelShaderSamplerProperty("Lut", typeof(LutEffect), 1, SamplingMode.NearestNeighbor);
    public static readonly DependencyProperty StrengthProperty = DependencyProperty.Register("Strength", typeof(double), typeof(LutEffect), new UIPropertyMetadata(1.0, PixelShaderConstantCallback(0)));
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public Brush Lut { get => (Brush)GetValue(LutProperty); set => SetValue(LutProperty, value); }
    public double Strength { get => (double)GetValue(StrengthProperty); set => SetValue(StrengthProperty, value); }
    public string Sig = "";
    public LutEffect(PixelShader shader)
    {
        PixelShader = shader;
        UpdateShaderValue(InputProperty); UpdateShaderValue(LutProperty); UpdateShaderValue(StrengthProperty);
    }
}
