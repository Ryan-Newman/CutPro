using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CutPro;

/// <summary>Premiere's blend modes (Opacity → Blend Mode). Per-channel modes use lut2; Darker / Lighter Color and the HSL modes
/// mix the whole RGB triple (preview shader + export geq). Dissolve is not here (it is a dithered Normal).</summary>
public enum BlendMode
{
    Normal, Darken, Multiply, ColorBurn, LinearBurn, Lighten, Screen, ColorDodge, LinearDodge, Overlay, SoftLight, HardLight, VividLight,
    LinearLight, PinLight, HardMix, Difference, Exclusion, Subtract, Divide,
    DarkerColor, LighterColor, Hue, Saturation, Color, Luminosity,
}

/// <summary>
/// Blend modes. Each per-channel mode is ONE formula on 8-bit values (t = the clip's colour, b = the picture below it, both 0…255, result
/// rounded to an integer) written three ways from the same definition: <see cref="Reference"/> (C#, for tests), <see cref="Expr"/> (ffmpeg
/// lut2 — the export) and <see cref="Hlsl"/> (the preview's pixel shader, <see cref="BlendEffect"/>). Darker / Lighter Color and the HSL
/// modes mix the whole RGB triple (<see cref="MixRgb"/>, export <see cref="Filter"/> geq, same HLSL helpers). Hue / Saturation clamp
/// out-of-gamut channels (the ps_2_0 shader cannot fit Adobe ClipColor); Color / Luminosity still clip. The clip's alpha (fades,
/// opacity, key, crop, masks) then mixes the result over the picture below: out = b + (B(t, b) − b)·α.
/// </summary>
public static class Blend
{
    public static readonly (BlendMode mode, string name, int group)[] Modes =
    {
        (BlendMode.Normal, "Normal", 0),
        (BlendMode.Darken, "Darken", 1), (BlendMode.Multiply, "Multiply", 1), (BlendMode.ColorBurn, "Color Burn", 1), (BlendMode.LinearBurn, "Linear Burn", 1),
        (BlendMode.Lighten, "Lighten", 2), (BlendMode.Screen, "Screen", 2), (BlendMode.ColorDodge, "Color Dodge", 2), (BlendMode.LinearDodge, "Linear Dodge (Add)", 2),
        (BlendMode.Overlay, "Overlay", 3), (BlendMode.SoftLight, "Soft Light", 3), (BlendMode.HardLight, "Hard Light", 3), (BlendMode.VividLight, "Vivid Light", 3),
        (BlendMode.LinearLight, "Linear Light", 3), (BlendMode.PinLight, "Pin Light", 3), (BlendMode.HardMix, "Hard Mix", 3),
        (BlendMode.Difference, "Difference", 4), (BlendMode.Exclusion, "Exclusion", 4), (BlendMode.Subtract, "Subtract", 4), (BlendMode.Divide, "Divide", 4),
        (BlendMode.DarkerColor, "Darker Color", 5), (BlendMode.LighterColor, "Lighter Color", 5),
        (BlendMode.Hue, "Hue", 5), (BlendMode.Saturation, "Saturation", 5), (BlendMode.Color, "Color", 5), (BlendMode.Luminosity, "Luminosity", 5),
    };
    /// <summary>True when the mode needs all three RGB channels of both pixels (not lut2).</summary>
    public static bool Joint(BlendMode m) => m is BlendMode.DarkerColor or BlendMode.LighterColor or BlendMode.Hue or BlendMode.Saturation or BlendMode.Color or BlendMode.Luminosity;
    public static string Name(BlendMode m) => Modes.First(x => x.mode == m).name;

    static int R(double v) => (int)Math.Floor(v + 0.5);
    static int Burn(int b, int s) => b == 255 ? 255 : s == 0 ? 0 : Math.Max(0, 255 - R((255.0 - b) * 255 / s));
    static int Dodge(int b, int s) => b == 0 ? 0 : s == 255 ? 255 : Math.Min(255, R(b * 255.0 / (255 - s)));

    /// <summary>The formula: t = the clip's channel value, b = the value below (0…255).</summary>
    public static int Reference(BlendMode m, int t, int b) => m switch
    {
        BlendMode.Darken => Math.Min(t, b),
        BlendMode.Multiply => R(t * b / 255.0),
        BlendMode.ColorBurn => Burn(b, t),
        BlendMode.LinearBurn => Math.Max(0, t + b - 255),
        BlendMode.Lighten => Math.Max(t, b),
        BlendMode.Screen => 255 - R((255 - t) * (255 - b) / 255.0),
        BlendMode.ColorDodge => Dodge(b, t),
        BlendMode.LinearDodge => Math.Min(255, t + b),
        BlendMode.Overlay => b < 128 ? R(2.0 * t * b / 255) : 255 - R(2.0 * (255 - t) * (255 - b) / 255),
        BlendMode.SoftLight => SoftLight(t, b),
        BlendMode.HardLight => t < 128 ? R(2.0 * t * b / 255) : 255 - R(2.0 * (255 - t) * (255 - b) / 255),
        BlendMode.VividLight => t < 128 ? Burn(b, 2 * t) : Dodge(b, 2 * t - 255),
        BlendMode.LinearLight => Math.Clamp(b + 2 * t - 255, 0, 255),
        BlendMode.PinLight => t < 128 ? Math.Min(b, 2 * t) : Math.Max(b, 2 * t - 255),
        BlendMode.HardMix => t + b >= 255 ? 255 : 0,
        BlendMode.Difference => Math.Abs(t - b),
        BlendMode.Exclusion => t + b - R(2.0 * t * b / 255),
        BlendMode.Subtract => Math.Max(0, b - t),
        BlendMode.Divide => t == 0 ? (b == 0 ? 0 : 255) : Math.Min(255, R(b * 255.0 / t)),
        _ => t,
    };

    /// <summary>Whole-pixel mix (0…255). Per-channel modes run <see cref="Reference"/> on each channel.</summary>
    public static (int r, int g, int b) MixRgb(BlendMode m, int tr, int tg, int tb, int br, int bg, int bb)
    {
        if (!Joint(m)) return (Reference(m, tr, br), Reference(m, tg, bg), Reference(m, tb, bb));
        var t = new C(tr, tg, tb); var d = new C(br, bg, bb);
        C o = m switch
        {
            BlendMode.DarkerColor => LumI(t) < LumI(d) ? t : d,
            BlendMode.LighterColor => LumI(t) > LumI(d) ? t : d,
            BlendMode.Hue => SetLum(SetSat(t, Sat(d)), Lum(d), false),
            BlendMode.Saturation => SetLum(SetSat(d, Sat(t)), Lum(d), false),
            BlendMode.Color => SetLum(t, Lum(d)),
            _ => SetLum(d, Lum(t)),
        };
        return (R(o.R), R(o.G), R(o.B));
    }
    readonly record struct C(double R, double G, double B);
    static double Lum(C c) => 0.3 * c.R + 0.59 * c.G + 0.11 * c.B;
    static int LumI(C c) => 30 * (int)c.R + 59 * (int)c.G + 11 * (int)c.B;
    static double Sat(C c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
    static C SetSat(C c, double s)
    {
        double mn = Math.Min(c.R, Math.Min(c.G, c.B)), mx = Math.Max(c.R, Math.Max(c.G, c.B));
        return mx > mn ? new((c.R - mn) * s / (mx - mn), (c.G - mn) * s / (mx - mn), (c.B - mn) * s / (mx - mn)) : new(0, 0, 0);
    }
    static C SetLum(C c, double l, bool clip = true)
    {
        var o = new C(c.R + (l - Lum(c)), c.G + (l - Lum(c)), c.B + (l - Lum(c)));
        return clip ? Clip(o) : new(Math.Clamp(o.R, 0, 255), Math.Clamp(o.G, 0, 255), Math.Clamp(o.B, 0, 255));
    }
    static C Clip(C c)
    {
        double l = Lum(c), n = Math.Min(c.R, Math.Min(c.G, c.B)), x = Math.Max(c.R, Math.Max(c.G, c.B));
        if (n < 0) { double k = l / Math.Max(l - n, 1e-6); c = new(l + (c.R - l) * k, l + (c.G - l) * k, l + (c.B - l) * k); l = Lum(c); x = Math.Max(c.R, Math.Max(c.G, c.B)); }
        if (x > 255) { double k = (255 - l) / Math.Max(x - l, 1e-6); c = new(l + (c.R - l) * k, l + (c.G - l) * k, l + (c.B - l) * k); }
        return new(Math.Clamp(c.R, 0, 255), Math.Clamp(c.G, 0, 255), Math.Clamp(c.B, 0, 255));
    }

    /// <summary>ffmpeg graph that blends two same-size gbrp inputs (clip, below) into <paramref name="next"/>.</summary>
    public static string Filter(BlendMode m, string top, string below, string next)
    {
        if (!Joint(m))
        {
            string e = Expr(m);
            return $"[{top}][{below}]lut2=c0='{e}':c1='{e}':c2='{e}'[{next}]";
        }
        string Tw(string ch) => $"{ch}(X,Y)";
        string Dw(string ch) => $"{ch}(X+W/2,Y)";
        string Lt = $"0.3*{Tw("r")}+0.59*{Tw("g")}+0.11*{Tw("b")}", Ld = $"0.3*{Dw("r")}+0.59*{Dw("g")}+0.11*{Dw("b")}";
        string LiT = $"30*{Tw("r")}+59*{Tw("g")}+11*{Tw("b")}", LiD = $"30*{Dw("r")}+59*{Dw("g")}+11*{Dw("b")}";
        var rgb = m switch
        {
            BlendMode.DarkerColor => (r: $"if(lt({LiT},{LiD}),{Tw("r")},{Dw("r")})", g: $"if(lt({LiT},{LiD}),{Tw("g")},{Dw("g")})", b: $"if(lt({LiT},{LiD}),{Tw("b")},{Dw("b")})"),
            BlendMode.LighterColor => (r: $"if(gt({LiT},{LiD}),{Tw("r")},{Dw("r")})", g: $"if(gt({LiT},{LiD}),{Tw("g")},{Dw("g")})", b: $"if(gt({LiT},{LiD}),{Tw("b")},{Dw("b")})"),
            _ => HslGeq(m, Tw, Dw, Lt, Ld),
        };
        return $"[{top}][{below}]hstack=inputs=2,format=gbrp,geq=r='{rgb.r}':g='{rgb.g}':b='{rgb.b}',crop=iw/2:ih:0:0,format=gbrp[{next}]";
    }
    // ffmpeg geq has 10 st()/ld() slots: load the two pixels, SetSat / SetLum, ClipColor into 7/8/9, then each plane reads one
    static (string r, string g, string b) HslGeq(BlendMode m, Func<string, string> Tw, Func<string, string> Dw, string Lt, string Ld)
    {
        string loadT = $"st(0,{Tw("r")});st(1,{Tw("g")});st(2,{Tw("b")});", loadD = $"st(0,{Dw("r")});st(1,{Dw("g")});st(2,{Dw("b")});";
        string satOf(Func<string, string> p) => $"max(max({p("r")},{p("g")}),{p("b")})-min(min({p("r")},{p("g")}),{p("b")})";
        string setSat = "st(3,min(min(ld(0),ld(1)),ld(2)));st(4,max(max(ld(0),ld(1)),ld(2)));"
            + "st(0,if(gt(ld(4),ld(3)),(ld(0)-ld(3))*ld(5)/(ld(4)-ld(3)),0));"
            + "st(1,if(gt(ld(4),ld(3)),(ld(1)-ld(3))*ld(5)/(ld(4)-ld(3)),0));"
            + "st(2,if(gt(ld(4),ld(3)),(ld(2)-ld(3))*ld(5)/(ld(4)-ld(3)),0));";
        string addLum = "st(5,0.3*ld(0)+0.59*ld(1)+0.11*ld(2));st(0,ld(0)+(ld(6)-ld(5)));st(1,ld(1)+(ld(6)-ld(5)));st(2,ld(2)+(ld(6)-ld(5)));";
        string clamp3 = "st(7,clip(ld(0),0,255));st(8,clip(ld(1),0,255));st(9,clip(ld(2),0,255));";
        string clip = "st(3,0.3*ld(0)+0.59*ld(1)+0.11*ld(2));st(4,min(min(ld(0),ld(1)),ld(2)));st(5,max(max(ld(0),ld(1)),ld(2)));"
            + "st(7,if(lt(ld(4),0),ld(3)+(ld(0)-ld(3))*ld(3)/max(ld(3)-ld(4),0.001),ld(0)));"
            + "st(8,if(lt(ld(4),0),ld(3)+(ld(1)-ld(3))*ld(3)/max(ld(3)-ld(4),0.001),ld(1)));"
            + "st(9,if(lt(ld(4),0),ld(3)+(ld(2)-ld(3))*ld(3)/max(ld(3)-ld(4),0.001),ld(2)));"
            + "st(3,0.3*ld(7)+0.59*ld(8)+0.11*ld(9));st(5,max(max(ld(7),ld(8)),ld(9)));"
            + "st(7,clip(if(gt(ld(5),255),ld(3)+(ld(7)-ld(3))*(255-ld(3))/max(ld(5)-ld(3),0.001),ld(7)),0,255));"
            + "st(8,clip(if(gt(ld(5),255),ld(3)+(ld(8)-ld(3))*(255-ld(3))/max(ld(5)-ld(3),0.001),ld(8)),0,255));"
            + "st(9,clip(if(gt(ld(5),255),ld(3)+(ld(9)-ld(3))*(255-ld(3))/max(ld(5)-ld(3),0.001),ld(9)),0,255));";
        string prelude = m switch
        {
            BlendMode.Hue => loadT + $"st(5,{satOf(Dw)});{setSat}st(6,{Ld});{addLum}{clamp3}",
            BlendMode.Saturation => loadD + $"st(5,{satOf(Tw)});{setSat}st(6,{Ld});{addLum}{clamp3}",
            BlendMode.Color => loadT + $"st(6,{Ld});{addLum}{clip}",
            _ => loadD + $"st(6,{Lt});{addLum}{clip}",
        };
        return (prelude + "ld(7)", prelude + "ld(8)", prelude + "ld(9)");
    }
    // W3C soft light (s = t/255, d = b/255)
    static int SoftLight(int t, int b)
    {
        double s = t / 255.0, d = b / 255.0, r;
        if (t <= 127) r = d - (1 - 2 * s) * d * (1 - d);
        else { double D = b <= 63 ? ((16 * d - 12) * d + 4) * d : Math.Sqrt(d); r = d + (2 * s - 1) * (D - d); }
        return Math.Clamp(R(r * 255), 0, 255);
    }

    /// <summary>ffmpeg lut2 expression (x = the clip = first input, y = the picture below = second input).</summary>
    public static string Expr(BlendMode m)
    {
        const string burn = "if(eq(y,255),255,if(eq(S,0),0,max(0,255-floor((255-y)*255/S+0.5))))";
        const string dodge = "if(eq(y,0),0,if(eq(S,255),255,min(255,floor(y*255/(255-S)+0.5))))";
        return m switch
        {
            BlendMode.Darken => "min(x,y)",
            BlendMode.Multiply => "floor(x*y/255+0.5)",
            BlendMode.ColorBurn => burn.Replace("S", "x"),
            BlendMode.LinearBurn => "max(0,x+y-255)",
            BlendMode.Lighten => "max(x,y)",
            BlendMode.Screen => "255-floor((255-x)*(255-y)/255+0.5)",
            BlendMode.ColorDodge => dodge.Replace("S", "x"),
            BlendMode.LinearDodge => "min(255,x+y)",
            BlendMode.Overlay => "if(lt(y,128),floor(2*x*y/255+0.5),255-floor(2*(255-x)*(255-y)/255+0.5))",
            BlendMode.SoftLight => "clip(floor(255*if(lte(x,127),y/255-(1-2*x/255)*(y/255)*(1-y/255),y/255+(2*x/255-1)*(if(lte(y,63),((16*y/255-12)*y/255+4)*y/255,sqrt(y/255))-y/255))+0.5),0,255)",
            BlendMode.HardLight => "if(lt(x,128),floor(2*x*y/255+0.5),255-floor(2*(255-x)*(255-y)/255+0.5))",
            BlendMode.VividLight => $"if(lt(x,128),{burn.Replace("S", "(2*x)")},{dodge.Replace("S", "(2*x-255)")})",
            BlendMode.LinearLight => "clip(y+2*x-255,0,255)",
            BlendMode.PinLight => "if(lt(x,128),min(y,2*x),max(y,2*x-255))",
            BlendMode.HardMix => "if(gte(x+y,255),255,0)",
            BlendMode.Difference => "abs(x-y)",
            BlendMode.Exclusion => "x+y-floor(2*x*y/255+0.5)",
            BlendMode.Subtract => "max(0,y-x)",
            BlendMode.Divide => "if(eq(x,0),if(eq(y,0),0,255),min(255,floor(y*255/x+0.5)))",
            _ => "x",
        };
    }

    /// <summary>The same formula in HLSL on float3 t, b holding integers 0…255 (component-wise selects).</summary>
    public static string Hlsl(BlendMode m)
    {
        return m switch
        {
            BlendMode.Darken => "min(t, b)",
            BlendMode.Multiply => "Rn(t * b / 255)",
            BlendMode.ColorBurn => "Burn(b, t)",
            BlendMode.LinearBurn => "max(0, t + b - 255)",
            BlendMode.Lighten => "max(t, b)",
            BlendMode.Screen => "255 - Rn((255 - t) * (255 - b) / 255)",
            BlendMode.ColorDodge => "Dodge(b, t)",
            BlendMode.LinearDodge => "min(255, t + b)",
            BlendMode.Overlay => "b < 128 ? Rn(2 * t * b / 255) : 255 - Rn(2 * (255 - t) * (255 - b) / 255)",
            BlendMode.SoftLight => "Soft(t, b)",
            BlendMode.HardLight => "t < 128 ? Rn(2 * t * b / 255) : 255 - Rn(2 * (255 - t) * (255 - b) / 255)",
            BlendMode.VividLight => "t < 128 ? Burn(b, 2 * t) : Dodge(b, 2 * t - 255)",
            BlendMode.LinearLight => "clamp(b + 2 * t - 255, 0, 255)",
            BlendMode.PinLight => "t < 128 ? min(b, 2 * t) : max(b, 2 * t - 255)",
            BlendMode.HardMix => "t + b >= 255 ? 255 : 0",
            BlendMode.Difference => "abs(t - b)",
            BlendMode.Exclusion => "t + b - Rn(2 * t * b / 255)",
            BlendMode.Subtract => "max(0, b - t)",
            BlendMode.Divide => "t == 0 ? (b == 0 ? 0 : 255) : min(255, Rn(b * 255 / max(t, 1)))",
            BlendMode.DarkerColor => "dot(t, float3(30, 59, 11)) < dot(b, float3(30, 59, 11)) ? t : b",
            BlendMode.LighterColor => "dot(t, float3(30, 59, 11)) > dot(b, float3(30, 59, 11)) ? t : b",
            BlendMode.Hue => "HueOf(t, b)",
            BlendMode.Saturation => "SatOf(t, b)",
            BlendMode.Color => "SetLum(t, Lum(b))",
            BlendMode.Luminosity => "SetLum(b, Lum(t))",
            _ => "t",
        };
    }

    // divisions get a small bias before rounding: results of the integer formulas never sit within 1/255 of a .5, so the bias only absorbs
    // the shader's reciprocal error
    const string ShaderLib = @"
sampler2D input : register(s0);
sampler2D below : register(s1);
float3 Rn(float3 v) { return floor(v + 0.5); }
float3 Burn(float3 b, float3 s) { return b == 255 ? 255 : (s == 0 ? 0 : max(0, 255 - floor((255 - b) * 255 / max(s, 1) + 0.5))); }
float3 Dodge(float3 b, float3 s) { return b == 0 ? 0 : (s == 255 ? 255 : min(255, floor(b * 255 / max(255 - s, 1) + 0.5))); }
    float3 Soft(float3 t, float3 b)
{
    float3 s = t / 255, d = b / 255;
    float3 D = b <= 63 ? ((16 * d - 12) * d + 4) * d : sqrt(d);
    float3 r = t <= 127 ? d - (1 - 2 * s) * d * (1 - d) : d + (2 * s - 1) * (D - d);
    return clamp(floor(r * 255 + 0.5), 0, 255);
}
float Lum(float3 c) { return 0.3 * c.r + 0.59 * c.g + 0.11 * c.b; }
float Sat(float3 c) { return max(max(c.r, c.g), c.b) - min(min(c.r, c.g), c.b); }
float3 ClipC(float3 c)
{
    float l = Lum(c);
    float n = min(min(c.r, c.g), c.b);
    float x = max(max(c.r, c.g), c.b);
    c = n < 0 ? l + (c - l) * l / max(l - n, 0.001) : c;
    l = Lum(c); x = max(max(c.r, c.g), c.b);
    c = x > 255 ? l + (c - l) * (255 - l) / max(x - l, 0.001) : c;
    return clamp(c, 0, 255);
}
float3 SetLum(float3 c, float l) { return ClipC(c + (l - Lum(c))); }
float3 SetSat(float3 c, float s)
{
    float mn = min(min(c.r, c.g), c.b), mx = max(max(c.r, c.g), c.b);
    return mx > mn ? (c - mn) * s / (mx - mn) : 0;
}
float3 HueOf(float3 t, float3 b) { float3 h = SetSat(t, Sat(b)); return clamp(h + (Lum(b) - Lum(h)), 0, 255); }
float3 SatOf(float3 t, float3 b) { float3 h = SetSat(b, Sat(t)); return clamp(h + (Lum(b) - Lum(h)), 0, 255); }
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 s = tex2D(input, uv);
    float4 d = tex2D(below, uv);
    float a = s.a;
    float3 t = floor(saturate(s.rgb / max(a, 0.002)) * 255 + 0.5);   // straight colour of the clip (WPF hands premultiplied pixels)
    float3 b = floor(d.rgb * 255 + 0.5);                               // the picture below (over black)
    float3 r = (BLEND) / 255;
    return float4(r * a, a);                                           // premultiplied: drawn over the picture below = b + (r - b)·a
}";

    static readonly Dictionary<BlendMode, PixelShader?> shaders = new();
    public static string? CompileError;

    /// <summary>The preview's pixel shader for a mode, compiled once with Windows' own HLSL compiler (d3dcompiler_47.dll, ps_2_0 so WPF's
    /// software renderer runs it too). Null if it can't be compiled (the preview then shows the clip normally).</summary>
    public static PixelShader? Shader(BlendMode m)
    {
        if (shaders.TryGetValue(m, out var ps)) return ps;
        ps = null;
        try
        {
            var src = ShaderLib.Replace("BLEND", Hlsl(m));
            var code = Compile(src, "ps_2_0");
            ps = new PixelShader();
            ps.SetStreamSource(new MemoryStream(code));
            ps.Freeze();
        }
        catch (Exception ex) { CompileError = $"{m}: {ex.Message}"; ps = null; }
        shaders[m] = ps;
        return ps;
    }

    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ID3DBlob { [PreserveSig] nint GetBufferPointer(); [PreserveSig] nint GetBufferSize(); }

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    static extern int D3DCompile(byte[] src, nint size, string? name, nint defines, nint include, string entry, string target, uint flags1, uint flags2,
                                 out ID3DBlob? code, out ID3DBlob? errors);

    internal static byte[] Compile(string hlsl, string target)
    {
        var src = Encoding.ASCII.GetBytes(hlsl);
        const uint Optimize3 = 1 << 15;
        int hr = D3DCompile(src, src.Length, "blend.hlsl", 0, 0, "main", target, Optimize3, 0, out var code, out var errors);
        try
        {
            if (hr < 0 || code == null)
            {
                string msg = errors != null ? Marshal.PtrToStringAnsi(errors.GetBufferPointer(), (int)errors.GetBufferSize()) ?? "" : $"HRESULT 0x{hr:X8}";
                throw new InvalidOperationException(msg.Trim());
            }
            var bytes = new byte[(int)code.GetBufferSize()];
            Marshal.Copy(code.GetBufferPointer(), bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            if (code != null) Marshal.ReleaseComObject(code);
            if (errors != null) Marshal.ReleaseComObject(errors);
        }
    }
}

/// <summary>The preview's blend: drawn on a full-frame host holding the clip's layer; <see cref="Below"/> = a brush of the tracks below
/// (frame-sized, absolute viewbox), so both samplers line up pixel for pixel.</summary>
public sealed class BlendEffect : ShaderEffect
{
    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(BlendEffect), 0, SamplingMode.NearestNeighbor);
    public static readonly DependencyProperty BelowProperty = RegisterPixelShaderSamplerProperty("Below", typeof(BlendEffect), 1, SamplingMode.NearestNeighbor);
    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public Brush Below { get => (Brush)GetValue(BelowProperty); set => SetValue(BelowProperty, value); }
    public readonly BlendMode Mode;
    public BlendEffect(BlendMode mode, PixelShader shader)
    {
        Mode = mode; PixelShader = shader;
        UpdateShaderValue(InputProperty); UpdateShaderValue(BelowProperty);
    }
}
