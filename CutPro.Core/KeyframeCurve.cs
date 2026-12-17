using System.Text.Json.Serialization;

namespace CutPro;

/// <summary>Clip properties that can be keyframed / driven by a formula (Premiere's stopwatch properties).</summary>
public enum AnimProp { Scale, X, Y, Rotation, Opacity, Blur, Volume, Pan, Speed, CropL, CropT, CropR, CropB, AnchorX, AnchorY, PinTLX, PinTLY, PinTRX, PinTRY, PinBLX, PinBLY, PinBRX, PinBRY, LensCurve, LensEdge, LensCX, LensCY, DistAmount, DistRadius, DistCX, DistCY, DistWave, DistDir, DistSpeed }

/// <summary>Tangent type of one side of a keyframe. Hold (outgoing only) steps to the next key.</summary>
public enum KeyType { Linear, Bezier, Auto, Hold }

/// <summary>A keyframe on a clip property. T is SOURCE time (seconds), like mask outlines, so keys stay on the same
/// picture through trims, moves and razor cuts. Bezier tangents: slope in value units per second and influence as a
/// fraction (0..1) of the neighbouring segment, so they stay valid when keys are retimed.</summary>
public class Keyframe
{
    public double T { get; set; }
    public double V { get; set; }
    public KeyType In { get; set; } = KeyType.Linear;
    public KeyType Out { get; set; } = KeyType.Linear;
    public double InSlope { get; set; }
    public double InInfl { get; set; } = 1.0 / 3;
    public double OutSlope { get; set; }
    public double OutInfl { get; set; } = 1.0 / 3;
    public Keyframe Clone() => (Keyframe)MemberwiseClone();
}

/// <summary>Animation of one property: keyframes (sorted by T) and an optional formula (see <see cref="Formula"/>).</summary>
public class PropTrack
{
    public List<Keyframe> Keys { get; set; } = new();
    public string? Formula { get; set; }
    public bool FormulaOn { get; set; } = true;
    [JsonIgnore] public bool IsEmpty => Keys.Count == 0 && string.IsNullOrWhiteSpace(Formula);
}

/// <summary>Keyframe curve evaluation (1D cubic Bézier segments in time/value, like After Effects' value graph).</summary>
public static class Curve
{
    public static double Eval(IReadOnlyList<Keyframe> k, double t)
    {
        if (k.Count == 0) return 0;
        if (t <= k[0].T) return k[0].V;
        if (t >= k[^1].T) return k[^1].V;
        int lo = 0, hi = k.Count - 1;                               // last key with T <= t
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (k[mid].T <= t) lo = mid; else hi = mid; }
        return Segment(k, lo, t);
    }

    static double Segment(IReadOnlyList<Keyframe> k, int i, double t)
    {
        var a = k[i]; var b = k[i + 1];
        double dt = b.T - a.T;
        if (dt <= 1e-9) return b.V;
        if (a.Out == KeyType.Hold) return a.V;
        double u = (t - a.T) / dt;
        if (a.Out == KeyType.Linear && b.In == KeyType.Linear) return a.V + (b.V - a.V) * u;
        var (s0, w0) = Tangent(k, i, outgoing: true);
        var (s1, w1) = Tangent(k, i + 1, outgoing: false);
        w0 = Math.Clamp(w0, 0, 1); w1 = Math.Clamp(w1, 0, 1);
        if (w0 + w1 > 1) { double f = 1 / (w0 + w1); w0 *= f; w1 *= f; }    // keep time monotonic
        // control points in (u, value): P0 (0, a), P1 (w0, a + s0·w0·dt), P2 (1 − w1, b − s1·w1·dt), P3 (1, b)
        double y0 = a.V, y1 = a.V + s0 * w0 * dt, y2 = b.V - s1 * w1 * dt, y3 = b.V;
        double x1 = w0, x2 = 1 - w1;
        double s = u;                                                // solve x(s) = u: Newton, bisection fallback
        for (int it = 0; it < 8; it++)
        {
            double x = Bez(0, x1, x2, 1, s) - u, dx = DBez(0, x1, x2, 1, s);
            if (Math.Abs(x) < 1e-7) break;
            if (Math.Abs(dx) < 1e-6) { s = double.NaN; break; }
            s -= x / dx;
            if (s < 0 || s > 1) { s = double.NaN; break; }
        }
        if (double.IsNaN(s))
        {
            double l = 0, h = 1;
            for (int it = 0; it < 40; it++) { s = (l + h) / 2; if (Bez(0, x1, x2, 1, s) < u) l = s; else h = s; }
        }
        return Bez(y0, y1, y2, y3, s);
    }

    static double Bez(double p0, double p1, double p2, double p3, double s)
    { double r = 1 - s; return r * r * r * p0 + 3 * r * r * s * p1 + 3 * r * s * s * p2 + s * s * s * p3; }
    static double DBez(double p0, double p1, double p2, double p3, double s)
    { double r = 1 - s; return 3 * r * r * (p1 - p0) + 6 * r * s * (p2 - p1) + 3 * s * s * (p3 - p2); }

    /// <summary>(slope value/s, influence) of key i's outgoing or incoming side.</summary>
    public static (double slope, double infl) Tangent(IReadOnlyList<Keyframe> k, int i, bool outgoing)
    {
        var key = k[i];
        var type = outgoing ? key.Out : key.In;
        int j = outgoing ? i + 1 : i - 1;
        double straight = j >= 0 && j < k.Count && Math.Abs(k[j].T - key.T) > 1e-9 ? (k[j].V - key.V) / (k[j].T - key.T) : 0;
        return type switch
        {
            KeyType.Bezier => outgoing ? (key.OutSlope, key.OutInfl) : (key.InSlope, key.InInfl),
            KeyType.Auto => (AutoSlope(k, i), 1.0 / 3),
            _ => (straight, 1.0 / 3),
        };
    }

    /// <summary>Auto Bézier: Catmull-Rom slope through the neighbours; flat at the ends and at local peaks (no overshoot).</summary>
    public static double AutoSlope(IReadOnlyList<Keyframe> k, int i)
    {
        if (i <= 0 || i >= k.Count - 1) return 0;
        double a = k[i - 1].V, b = k[i].V, c = k[i + 1].V;
        if ((b - a) * (c - b) <= 0) return 0;
        double dt = k[i + 1].T - k[i - 1].T;
        return dt > 1e-9 ? (c - a) / dt : 0;
    }
}
