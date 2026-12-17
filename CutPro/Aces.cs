namespace CutPro;

/// <summary>
/// ACES colour maths used by <see cref="Ocio"/>: Rec.709 display-referred ↔ AP1 (ACEScg) / ACEScct / AP0 (ACES2065-1),
/// plus a simplified filmic RRT/ODT. Creative Lumetri looks ACES Cinema / Soft / Contrast still call <see cref="Look"/>.
/// Full config / display / view selection lives in <see cref="Ocio"/> (Sequence ▸ Settings → Colour).
/// </summary>
public static class Aces
{
    /// <summary>Legacy labels kept for older settings UI callers; prefer <see cref="Ocio.WorkingSpaces"/>.</summary>
    public static readonly string[] Spaces = Ocio.WorkingSpaces;

    public static int SpaceIndex
    {
        get => Ocio.WorkingIndex;
        set => Ocio.WorkingIndex = value;
    }

    public static bool FilmWorking => SpaceIndex == 1;

    /// <summary>Apply a filmic ACES-style look to display-referred Rec.709 RGB (0…1).</summary>
    public static (double r, double g, double b) Look(double r, double g, double b, double contrast, double sat, double warmth)
    {
        var (ar, ag, ab) = Rec709ToAp1(Lin709(r), Lin709(g), Lin709(b));
        double lr = ToCct(ar), lg = ToCct(ag), lb = ToCct(ab);
        static double Tone(double x, double c) { double m = 0.18; return m + (x - m) * c; }
        lr = Tone(lr + warmth * 0.04, contrast); lg = Tone(lg, contrast); lb = Tone(lb - warmth * 0.03, contrast);
        ar = FromCct(lr); ag = FromCct(lg); ab = FromCct(lb);
        var (rr, gg, bb) = Ap1ToRec709(ar, ag, ab);
        double y = 0.2126 * rr + 0.7152 * gg + 0.0722 * bb;
        rr = y + (rr - y) * sat; gg = y + (gg - y) * sat; bb = y + (bb - y) * sat;
        return (Enc709(rr), Enc709(gg), Enc709(bb));
    }

    /// <summary>Working-space + display/view via <see cref="Ocio.Process"/> (preview = export).</summary>
    public static (double r, double g, double b) Working(double r, double g, double b) => Ocio.Process(r, g, b);

    // ---- transfer helpers ----

    public static double Lin709(double v) => Math.Pow(Math.Clamp(v, 0, 1), 2.4);
    public static double Enc709(double x) => Math.Clamp(Math.Pow(Math.Max(0, x), 1 / 2.4), 0, 1);

    public static double ToCct(double x)
    {
        x = Math.Max(0, x);
        if (x <= 0.0078125) return 10.540237 * x + 0.072905;
        return (Math.Log2(x) + 9.72) / 17.52;
    }
    public static double FromCct(double x)
    {
        if (x <= 0.155251) return (x - 0.072905) / 10.540237;
        return Math.Pow(2, x * 17.52 - 9.72);
    }

    // Rec.709 linear ↔ AP1 (ACEScg), approximate ACES 1.x
    public static (double r, double g, double b) Rec709ToAp1(double R, double G, double B) =>
        (0.613383 * R + 0.339451 * G + 0.047166 * B,
         0.070279 * R + 0.916256 * G + 0.013465 * B,
         0.020620 * R + 0.109570 * G + 0.869810 * B);

    public static (double r, double g, double b) Ap1ToRec709(double ar, double ag, double ab) =>
        (1.641023 * ar - 0.557362 * ag + 0.015880 * ab,
        -0.116093 * ar + 1.137049 * ag - 0.025206 * ab,
        -0.018381 * ar - 0.100507 * ag + 1.079316 * ab);

    // AP1 ↔ AP0 (ACES2065-1)
    public static (double r, double g, double b) Ap1ToAp0(double r, double g, double b) =>
        (0.6954522414 * r + 0.1406786965 * g + 0.1638690622 * b,
         0.0447945634 * r + 0.8596711185 * g + 0.0955343182 * b,
        -0.0055258826 * r + 0.0040252103 * g + 1.0015006723 * b);

    public static (double r, double g, double b) Ap0ToAp1(double r, double g, double b) =>
        (1.4514393161 * r - 0.2365107469 * g - 0.2149285693 * b,
        -0.0765537734 * r + 1.1762296998 * g - 0.0996759264 * b,
         0.0083161484 * r - 0.0061214872 * g + 0.9978053388 * b);

    // AP1 linear → Display P3 linear (via XYZ approximation)
    public static (double r, double g, double b) Ap1ToP3(double ar, double ag, double ab)
    {
        // AP1 → Rec.709 linear, then Rec.709 → P3 (close enough for monitoring; not a full CAT)
        var (r, g, b) = Ap1ToRec709(ar, ag, ab);
        return (1.224940 * r - 0.224940 * g + 0.000000 * b,
               -0.042057 * r + 1.042057 * g + 0.000000 * b,
               -0.019638 * r - 0.078636 * g + 1.098274 * b);
    }

    public static (double r, double g, double b) ToAceScct(double r, double g, double b)
    {
        var (ar, ag, ab) = Rec709ToAp1(Lin709(r), Lin709(g), Lin709(b));
        return (ToCct(ar), ToCct(ag), ToCct(ab));
    }

    public static (double r, double g, double b) AceScctToLinear(double r, double g, double b) =>
        (FromCct(r), FromCct(g), FromCct(b));

    public static (double r, double g, double b) ToAceScg(double r, double g, double b) =>
        Rec709ToAp1(Lin709(r), Lin709(g), Lin709(b));

    public static (double r, double g, double b) ToAces2065(double r, double g, double b)
    {
        var (ar, ag, ab) = Rec709ToAp1(Lin709(r), Lin709(g), Lin709(b));
        return Ap1ToAp0(ar, ag, ab);
    }

    public static (double r, double g, double b) Aces2065ToAceScg(double r, double g, double b) => Ap0ToAp1(r, g, b);

    /// <summary>Simplified ACES 1.0 SDR RRT+ODT in linear AP1 → linear AP1 (display-referred light, still scene-linear units before encode).</summary>
    public static (double r, double g, double b) FilmicOdt(double ar, double ag, double ab)
    {
        // mild S-curve around mid grey in ACEScct, then back to linear — matches legacy Aces.Look(…, 1.02, 0.98, 0.02) tone
        double lr = ToCct(Math.Max(0, ar)), lg = ToCct(Math.Max(0, ag)), lb = ToCct(Math.Max(0, ab));
        static double Tone(double x) { double m = 0.18; return m + (x - m) * 1.05; }
        lr = Tone(lr + 0.02 * 0.04); lg = Tone(lg); lb = Tone(lb - 0.02 * 0.03);
        ar = FromCct(lr); ag = FromCct(lg); ab = FromCct(lb);
        double y = 0.272229 * ar + 0.674082 * ag + 0.053689 * ab;   // AP1 luma
        ar = y + (ar - y) * 0.96; ag = y + (ag - y) * 0.96; ab = y + (ab - y) * 0.96;
        return (ar, ag, ab);
    }
}
