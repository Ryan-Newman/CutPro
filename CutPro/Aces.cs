namespace CutPro;

/// <summary>
/// Lightweight ACES-style colour: Rec.709 display-referred → AP1 → ACEScct-ish log → ODTs back to display.
/// Not a full OCIO / ACES 1.3 pipeline (no NuGet OCIO) — enough for filmic grades and “ACES” looks that match preview = export.
/// Sequence ▸ Settings → Colour management, or Lumetri looks ACES Cinema / Soft / Contrast.
/// </summary>
public static class Aces
{
    public static readonly string[] Spaces = { "Rec.709 (display)", "ACEScct (filmic)" };

    /// <summary>Project / sequence working space from settings (0 = Rec.709, 1 = ACEScct).</summary>
    public static int SpaceIndex
    {
        get => Math.Clamp(AppSettings.Current.ColorSpace, 0, Spaces.Length - 1);
        set { AppSettings.Current.ColorSpace = Math.Clamp(value, 0, Spaces.Length - 1); AppSettings.Save(); }
    }

    public static bool FilmWorking => SpaceIndex == 1;

    /// <summary>Apply a filmic ACES-style look to display-referred Rec.709 RGB (0…1).</summary>
    public static (double r, double g, double b) Look(double r, double g, double b, double contrast, double sat, double warmth)
    {
        // linearize approx gamma 2.4
        double R = Math.Pow(Math.Clamp(r, 0, 1), 2.4), G = Math.Pow(Math.Clamp(g, 0, 1), 2.4), B = Math.Pow(Math.Clamp(b, 0, 1), 2.4);
        // Rec.709 → AP1 (approximate)
        double ar = 0.613383 * R + 0.339451 * G + 0.047166 * B;
        double ag = 0.070279 * R + 0.916256 * G + 0.013465 * B;
        double ab = 0.020620 * R + 0.109570 * G + 0.869810 * B;
        // ACEScct-ish log
        static double ToCct(double x)
        {
            x = Math.Max(0, x);
            if (x <= 0.0078125) return 10.540237 * x + 0.072905;
            return (Math.Log2(x) + 9.72) / 17.52;
        }
        static double FromCct(double x)
        {
            if (x <= 0.155251) return (x - 0.072905) / 10.540237;
            return Math.Pow(2, x * 17.52 - 9.72);
        }
        double lr = ToCct(ar), lg = ToCct(ag), lb = ToCct(ab);
        // mild S-curve + warmth in log
        static double Tone(double x, double c)
        {
            double m = 0.18;
            return m + (x - m) * c;
        }
        lr = Tone(lr + warmth * 0.04, contrast); lg = Tone(lg, contrast); lb = Tone(lb - warmth * 0.03, contrast);
        ar = FromCct(lr); ag = FromCct(lg); ab = FromCct(lb);
        // AP1 → Rec.709
        double rr = 1.641023 * ar - 0.557362 * ag + 0.015880 * ab;
        double gg = -0.116093 * ar + 1.137049 * ag - 0.025206 * ab;
        double bb = -0.018381 * ar - 0.100507 * ag + 1.079316 * ab;
        // saturation around Rec.709 luma
        double y = 0.2126 * rr + 0.7152 * gg + 0.0722 * bb;
        rr = y + (rr - y) * sat; gg = y + (gg - y) * sat; bb = y + (bb - y) * sat;
        // encode gamma
        static double Enc(double x) => Math.Clamp(Math.Pow(Math.Max(0, x), 1 / 2.4), 0, 1);
        return (Enc(rr), Enc(gg), Enc(bb));
    }

    /// <summary>When the sequence uses ACEScct working space, mild filmic remap on every grade LUT sample (identity grades still get a soft curve).</summary>
    public static (double r, double g, double b) Working(double r, double g, double b) =>
        FilmWorking ? Look(r, g, b, 1.02, 0.98, 0.02) : (r, g, b);
}
