namespace CutPro;

/// <summary>CSS-style cubic bezier and named ease presets used by the keyframe evaluator.</summary>
public static class VEffectEase
{
    public static readonly double[] Linear = [0, 0, 1, 1];
    public static readonly double[] Smooth = [0.4, 0, 0.2, 1];
    public static readonly double[] EaseOut = [0, 0, 0.2, 1];
    public static readonly double[] Back = [0.34, 1.56, 0.64, 1];
    public static readonly double[] BounceOut = [0.34, 1.56, 0.64, 1];

    public static double[] CurveOf(string? preset) => (preset ?? "").Trim().ToLowerInvariant() switch
    {
        "smooth" => Smooth,
        "ease out" or "easeout" or "ease-out" => EaseOut,
        "back" => Back,
        "bounce" => BounceOut,
        "custom" => Smooth,
        _ => Linear,
    };

    public static double[] Resolve(VEffectEaseSpec? ease)
    {
        if (ease?.In is { Length: 4 }) return ease.In;
        if (ease?.Out is { Length: 4 }) return ease.Out;
        return CurveOf(ease?.Preset);
    }

    /// <summary>Evaluate y at time fraction x in 0..1 for cubic-bezier(x1,y1,x2,y2). Y may overshoot.</summary>
    public static double Cubic(double x, double x1, double y1, double x2, double y2)
    {
        x = Math.Clamp(x, 0, 1);
        if (x <= 0) return 0;
        if (x >= 1) return 1;
        double s = x;
        for (int i = 0; i < 8; i++)
        {
            double cx = Bez(0, x1, x2, 1, s) - x;
            double dx = DBez(0, x1, x2, 1, s);
            if (Math.Abs(cx) < 1e-7) break;
            if (Math.Abs(dx) < 1e-6) { s = double.NaN; break; }
            s -= cx / dx;
            if (s < 0 || s > 1) { s = double.NaN; break; }
        }
        if (double.IsNaN(s))
        {
            double lo = 0, hi = 1;
            for (int i = 0; i < 40; i++)
            {
                s = (lo + hi) / 2;
                if (Bez(0, x1, x2, 1, s) < x) lo = s; else hi = s;
            }
        }
        return Bez(0, y1, y2, 1, s);
    }

    public static double Apply(double u, double[] curve)
    {
        if (curve.Length < 4) return u;
        if (IsBounce(curve)) return Bounce(u);
        return Cubic(u, curve[0], curve[1], curve[2], curve[3]);
    }

    public static double Bounce(double u)
    {
        u = Math.Clamp(u, 0, 1);
        const double n1 = 7.5625, d1 = 2.75;
        if (u < 1 / d1) return n1 * u * u;
        if (u < 2 / d1) { u -= 1.5 / d1; return n1 * u * u + 0.75; }
        if (u < 2.5 / d1) { u -= 2.25 / d1; return n1 * u * u + 0.9375; }
        u -= 2.625 / d1;
        return n1 * u * u + 0.984375;
    }

    static bool IsBounce(double[] c) =>
        c.Length >= 4 && Math.Abs(c[0] - BounceOut[0]) < 1e-9 && Math.Abs(c[1] - BounceOut[1]) < 1e-9
        && Math.Abs(c[2] - 9) < 1e-9; // sentinel unused; bounce is selected by preset name

    public static double ApplyEase(double u, VEffectEaseSpec? ease)
    {
        if (string.Equals(ease?.Preset, "Bounce", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ease?.Preset, "bounce", StringComparison.OrdinalIgnoreCase))
            return Bounce(u);
        return Apply(u, Resolve(ease));
    }

    static double Bez(double p0, double p1, double p2, double p3, double s)
    {
        double r = 1 - s;
        return r * r * r * p0 + 3 * r * r * s * p1 + 3 * r * s * s * p2 + s * s * s * p3;
    }

    static double DBez(double p0, double p1, double p2, double p3, double s)
    {
        double r = 1 - s;
        return 3 * r * r * (p1 - p0) + 6 * r * s * (p2 - p1) + 3 * s * s * (p3 - p2);
    }
}
