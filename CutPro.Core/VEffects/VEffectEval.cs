namespace CutPro;

/// <summary>Evaluates .veffect properties at a composition time. Phase 2 expressions stay unused.</summary>
public static class VEffectEval
{
    public static double[] At(VEffectProp prop, double t)
    {
        if (prop.Keys.Count == 0) return prop.Value.Length == 0 ? [0] : prop.Value;
        var keys = prop.Keys;
        if (t <= keys[0].T) return keys[0].V;
        if (t >= keys[^1].T) return keys[^1].V;
        int i = 0;
        while (i < keys.Count - 2 && keys[i + 1].T <= t) i++;
        var a = keys[i];
        var b = keys[i + 1];
        if (a.Hold) return a.V;
        double dt = b.T - a.T;
        double u = dt <= 1e-9 ? 1 : (t - a.T) / dt;
        double e = VEffectEase.ApplyEase(u, b.Ease ?? a.Ease);
        int n = Math.Max(a.V.Length, b.V.Length);
        var o = new double[n];
        for (int k = 0; k < n; k++)
        {
            double av = k < a.V.Length ? a.V[k] : a.V[^1];
            double bv = k < b.V.Length ? b.V[k] : b.V[^1];
            o[k] = av + (bv - av) * e;
        }
        return o;
    }

    public static double Num(VEffectProp prop, double t, double fallback = 0)
    {
        var v = At(prop, t);
        return v.Length == 0 ? fallback : v[0];
    }

    public static (double x, double y) Vec(VEffectProp prop, double t)
    {
        var v = At(prop, t);
        if (v.Length >= 2) return (v[0], v[1]);
        if (v.Length == 1) return (v[0], v[0]);
        return (0, 0);
    }

    public static string Bind(string? text, VEffectDoc doc, IReadOnlyDictionary<string, string>? values)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string s = text;
        foreach (var c in doc.Controls)
        {
            string val = values != null && values.TryGetValue(c.Id, out var given) ? given : c.Default;
            s = s.Replace("{" + c.Id + "}", val, StringComparison.Ordinal);
        }
        return s;
    }

    public static VEffectDoc ApplyControls(VEffectDoc doc, IReadOnlyDictionary<string, string>? values)
    {
        var json = VEffectIo.Write(doc);
        var copy = VEffectIo.Read(json);
        foreach (var layer in copy.Layers)
        {
            layer.Text = Bind(layer.Text, copy, values);
            layer.Fill = Bind(layer.Fill, copy, values);
            if (layer.Shape != null) layer.Shape.Fill = Bind(layer.Shape.Fill, copy, values);
            if (layer.Stroke != null) layer.Stroke.Color = Bind(layer.Stroke.Color, copy, values);
        }
        return copy;
    }

    /// <summary>Motion path samples between the first and last position key, in canvas pixels.</summary>
    public static List<(double t, double x, double y)> MotionPath(VEffectLayer layer, int samples = 24)
    {
        var keys = layer.Transform.Position.Keys;
        var path = new List<(double, double, double)>();
        if (keys.Count == 0)
        {
            var (x, y) = Vec(layer.Transform.Position, 0);
            path.Add((0, x, y));
            return path;
        }
        double t0 = keys[0].T, t1 = keys[^1].T;
        int n = Math.Max(2, samples);
        for (int i = 0; i < n; i++)
        {
            double t = t0 + (t1 - t0) * i / (n - 1);
            var (x, y) = Vec(layer.Transform.Position, t);
            path.Add((t, x, y));
        }
        return path;
    }
}
