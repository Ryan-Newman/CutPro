using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CutPro;

/// <summary>Procedural 3D LUT generator. Math matches <c>tools/effects/luts.py</c>.</summary>
public static class LookLut
{
    public static double Clamp(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
    public static double Luma(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
    static double Sig(double z) => 1 / (1 + Math.Exp(-z));

    public static (double r, double g, double b) Apply(JsonElement ops, double r, double g, double b)
    {
        if (ops.ValueKind != JsonValueKind.Array) return (r, g, b);
        var c = new[] { r, g, b };
        foreach (var op in ops.EnumerateArray())
        {
            if (op.ValueKind != JsonValueKind.Array || op.GetArrayLength() < 1) continue;
            string k = op[0].GetString() ?? "";
            switch (k)
            {
                case "temp":
                {
                    double t = op[1].GetDouble();
                    c[0] *= 1 + 0.18 * t; c[1] *= 1 + 0.04 * t; c[2] *= 1 - 0.18 * t;
                    break;
                }
                case "split":
                {
                    var S = Triple(op[1]); var Hh = Triple(op[3]);
                    double a_s = op[2].GetDouble(), a_h = op[4].GetDouble();
                    double L = Luma(c[0], c[1], c[2]);
                    double ws = (1 - L) * (1 - L), wh = L * L;
                    double ms = (S[0] + S[1] + S[2]) / 3, mh = (Hh[0] + Hh[1] + Hh[2]) / 3;
                    for (int i = 0; i < 3; i++)
                        c[i] = c[i] + a_s * ws * (S[i] - ms) + a_h * wh * (Hh[i] - mh);
                    break;
                }
                case "contrast":
                {
                    double kk = op[1].GetDouble();
                    if (kk > 1e-3)
                    {
                        double lo = Sig(-kk / 2), hi = Sig(kk / 2);
                        for (int i = 0; i < 3; i++)
                            c[i] = (Sig(kk * (c[i] - 0.5)) - lo) / (hi - lo);
                    }
                    else if (kk < -1e-3)
                    {
                        for (int i = 0; i < 3; i++)
                            c[i] = c[i] + (0.5 - c[i]) * (-kk) * 0.05;
                    }
                    break;
                }
                case "sat":
                {
                    double L = Luma(c[0], c[1], c[2]);
                    double s = op[1].GetDouble();
                    for (int i = 0; i < 3; i++) c[i] = L + s * (c[i] - L);
                    break;
                }
                case "lift":
                {
                    var v = Triple(op[1]);
                    for (int i = 0; i < 3; i++) c[i] = c[i] + v[i] * (1 - c[i]);
                    break;
                }
                case "gamma":
                case "chan_gamma":
                {
                    var v = Triple(op[1]);
                    for (int i = 0; i < 3; i++) c[i] = Math.Pow(Math.Max(c[i], 0), 1 / v[i]);
                    break;
                }
                case "fade":
                {
                    double f = op[1].GetDouble();
                    for (int i = 0; i < 3; i++) c[i] = f + c[i] * (1 - f);
                    break;
                }
                case "cap":
                {
                    double f = op[1].GetDouble();
                    for (int i = 0; i < 3; i++) c[i] *= f;
                    break;
                }
                case "mono":
                {
                    var w = Triple(op[1]);
                    double m = w[0] * c[0] + w[1] * c[1] + w[2] * c[2];
                    c[0] = c[1] = c[2] = m;
                    break;
                }
                case "mixmono":
                {
                    double L = Luma(c[0], c[1], c[2]);
                    double a = op[1].GetDouble();
                    for (int i = 0; i < 3; i++) c[i] = c[i] + (L - c[i]) * a;
                    break;
                }
                case "tintmono":
                {
                    var v = Triple(op[1]);
                    for (int i = 0; i < 3; i++) c[i] *= v[i];
                    break;
                }
                default:
                    throw new InvalidOperationException("Unknown look op: " + k);
            }
            for (int i = 0; i < 3; i++) c[i] = Clamp(c[i]);
        }
        return (c[0], c[1], c[2]);
    }

    static double[] Triple(JsonElement e)
    {
        var a = new double[3];
        int i = 0;
        foreach (var x in e.EnumerateArray())
        {
            if (i < 3) a[i++] = x.GetDouble();
        }
        return a;
    }

    public static string WriteCube(string title, JsonElement ops, int n = 33)
    {
        var sb = new StringBuilder();
        sb.Append("TITLE \"").Append(title.Replace("\"", "")).Append("\"\n");
        sb.Append("LUT_3D_SIZE ").Append(n).Append('\n');
        sb.Append("DOMAIN_MIN 0 0 0\nDOMAIN_MAX 1 1 1\n");
        for (int bi = 0; bi < n; bi++)
        for (int gi = 0; gi < n; gi++)
        for (int ri = 0; ri < n; ri++)
        {
            var o = Apply(ops, ri / (double)(n - 1), gi / (double)(n - 1), bi / (double)(n - 1));
            sb.Append(o.r.ToString("0.000000", CultureInfo.InvariantCulture)).Append(' ')
              .Append(o.g.ToString("0.000000", CultureInfo.InvariantCulture)).Append(' ')
              .Append(o.b.ToString("0.000000", CultureInfo.InvariantCulture)).Append('\n');
        }
        return sb.ToString();
    }

    public static void WriteCubeFile(string path, string title, JsonElement ops, int n = 33) =>
        File.WriteAllText(path, WriteCube(title, ops, n));
}
