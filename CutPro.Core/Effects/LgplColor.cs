using System.Globalization;

namespace CutPro;

/// <summary>
/// Brightness, contrast and saturation without ffmpeg's GPL <c>eq</c> filter.
/// The Mac app ships an LGPL ffmpeg, which does not include <c>eq</c>.
/// Saturation uses <c>huesaturation</c>; contrast and brightness use <c>lutrgb</c>.
/// </summary>
public static class LgplColor
{
    static string F(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>
    /// ffmpeg <c>eq</c> equivalent. <paramref name="brightness"/> is the eq brightness (−1…1, default 0).
    /// <paramref name="contrast"/> is the eq contrast (1 = unchanged). <paramref name="saturation"/> is the eq
    /// saturation multiplier (1 = unchanged).
    /// </summary>
    public static string Eq(double brightness = 0, double contrast = 1, double saturation = 1)
    {
        var parts = new List<string>();
        if (Math.Abs(saturation - 1) > 1e-6)
        {
            // huesaturation saturation is a shift in −1…1, where 0 leaves the picture unchanged.
            double shift = Math.Clamp(saturation - 1, -1, 1);
            parts.Add($"huesaturation=saturation={F(shift)}");
        }
        if (Math.Abs(contrast - 1) > 1e-6 || Math.Abs(brightness) > 1e-6)
        {
            // eq: ((val/255 − 0.5) * contrast + 0.5 + brightness) * 255
            string expr = $"clip(((val/255-0.5)*{F(contrast)}+0.5+{F(brightness)})*255,0,255)";
            parts.Add($"lutrgb=r='{expr}':g='{expr}':b='{expr}'");
        }
        return parts.Count == 0 ? "null" : string.Join(",", parts);
    }
}
