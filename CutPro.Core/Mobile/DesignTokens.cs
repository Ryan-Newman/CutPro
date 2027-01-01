using System.Globalization;

namespace CutPro;

public enum MobileLayoutKind { StudioRail = 0, GuidedSteps = 1, ClipFirst = 2 }
public enum ThemeMode { Dark = 0, Light = 1 }

/// <summary>One Black &amp; Gold palette from the mobile redesign spec.</summary>
public sealed record Palette(
    string Bg, string Surface, string Raised, string Border,
    string Text, string Text2, string Gold, string GoldText, string OnGold,
    string Success, string Warning, string Danger, string Info);

public sealed record TypeStyle(string Name, double Size, double Line, int Weight, string Use);

public sealed record MotionToken(string Name, double DurationMs, string Curve, string ReduceMotion);

public sealed record HapticToken(string Moment, string Ios, string Android);

public sealed record ContrastPair(string Name, string Fg, string Bg, double Ratio, bool PassAa);

/// <summary>
/// Every color, type size, spacing, radius, shadow, motion duration/spring and haptic
/// for directions A, B and C. Screens read these tokens; they never hardcode hex or sizes.
/// </summary>
public static class DesignTokens
{
    public const string WordmarkFont = "VEditDisplay";
    public const double MinTouchIos = 44;
    public const double MinTouchAndroid = 48;
    public const double AaText = 4.5;

    public static readonly Palette[][] Palettes =
    {
        // A Studio Rail
        new[]
        {
            new Palette("#0A0A0A", "#17150F", "#221E15", "#3A3222", "#F4EEDF", "#B8AE95", "#E9BE3E", "#F0D05A", "#1A1408", "#5FD68A", "#F5B14A", "#FF7A6B", "#7CC0FF"),
            new Palette("#FAF7F0", "#FFFFFF", "#F1EBDD", "#DCD2BC", "#17140D", "#5E5544", "#C9A227", "#7A5C08", "#1A1408", "#1E7A43", "#855300", "#B8322A", "#1D5FA8"),
        },
        // B Guided Steps
        new[]
        {
            new Palette("#0D0B08", "#1B1711", "#262016", "#40372A", "#FFF8E7", "#CBBFA3", "#F2C94C", "#F2C94C", "#1A1408", "#7ED29A", "#F7B955", "#FF8A7A", "#8CC8FF"),
            new Palette("#FFFCF5", "#FFFFFF", "#F6EEDC", "#E2D6BC", "#1C170E", "#5A4F3B", "#D4A62A", "#7F5F0A", "#1A1408", "#1F7A45", "#8C5800", "#B03328", "#1B5E9E"),
        },
        // C Clip First (default)
        new[]
        {
            new Palette("#000000", "#121212", "#1E1C18", "#34302A", "#FFFFFF", "#ABA59B", "#FFD25A", "#FFD25A", "#140F00", "#6EE7A0", "#FFB347", "#FF6B6B", "#7FD1FF"),
            new Palette("#F6F4EF", "#FFFFFF", "#ECE8DF", "#D8D2C4", "#0F0E0B", "#57524A", "#E0B43A", "#7A5A00", "#140F00", "#16753F", "#8A5500", "#B42318", "#0F5C99"),
        },
    };

    public static Palette PaletteOf(MobileLayoutKind layout, ThemeMode mode) =>
        Palettes[(int)layout][(int)mode];

    public static string FontFamily(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => "Nunito",
        MobileLayoutKind.ClipFirst => "Inter",
        _ => "", // system SF Pro / Roboto
    };

    public static string FontFile(MobileLayoutKind layout, int weight) => layout switch
    {
        MobileLayoutKind.GuidedSteps => weight >= 800 ? "NunitoExtraBold" : weight >= 700 ? "NunitoBold" : weight >= 600 ? "NunitoSemiBold" : "NunitoRegular",
        MobileLayoutKind.ClipFirst => weight >= 800 ? "InterExtraBold" : weight >= 700 ? "InterBold" : weight >= 600 ? "InterSemiBold" : weight >= 500 ? "InterMedium" : "InterRegular",
        _ => weight >= 600 ? "OpenSansSemibold" : "OpenSansRegular",
    };

    public static IReadOnlyList<TypeStyle> TypeScale(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioRail => new[]
        {
            new TypeStyle("Large title", 28, 34, 700, "Home header"),
            new TypeStyle("Title", 20, 25, 600, "Sheet titles"),
            new TypeStyle("Headline", 17, 22, 600, "Section heads"),
            new TypeStyle("Body", 15, 20, 400, "Lists, settings"),
            new TypeStyle("Label", 13, 18, 500, "Chips, rail labels"),
            new TypeStyle("Caption", 11, 13, 500, "Timeline ruler, meta"),
            new TypeStyle("Timecode", 13, 16, 600, "00:12.4 / 00:48.0"),
            new TypeStyle("Score", 15, 18, 700, "Score rings"),
        },
        MobileLayoutKind.GuidedSteps => new[]
        {
            new TypeStyle("Screen question", 28, 34, 800, "What are you making today?"),
            new TypeStyle("Step title", 22, 28, 800, "Trim the start and end"),
            new TypeStyle("Card title", 17, 22, 800, "Sermon clip"),
            new TypeStyle("Body", 17, 24, 400, "Tips, descriptions"),
            new TypeStyle("Button", 17, 22, 700, "Next: Words"),
            new TypeStyle("Label", 15, 20, 600, "Step 2 of 5"),
            new TypeStyle("Caption", 13, 18, 400, "Durations, dates"),
            new TypeStyle("Score", 28, 34, 800, "92 Great hook"),
        },
        _ => new[]
        {
            new TypeStyle("Score hero", 34, 38, 800, "Ring on the feed"),
            new TypeStyle("Title", 22, 28, 700, "Turn a sermon into Shorts"),
            new TypeStyle("Clip title", 17, 22, 700, "When the storm doesn't stop"),
            new TypeStyle("Transcript", 17, 27, 400, "Editable words"),
            new TypeStyle("Body", 15, 20, 400, "Descriptions"),
            new TypeStyle("Chip", 13, 16, 600, "Hook 95"),
            new TypeStyle("Caption", 11, 14, 500, "12:04 · 0:52"),
        },
    };

    public static double TypeSize(MobileLayoutKind layout, string name) =>
        TypeScale(layout).First(t => t.Name == name).Size;

    public static IReadOnlyList<double> Spacing(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => new[] { 8.0, 16, 24, 32, 48 },
        MobileLayoutKind.ClipFirst => new[] { 4.0, 8, 12, 20, 28 },
        _ => new[] { 4.0, 8, 12, 16, 24, 32 },
    };

    public static double ScreenMargin(MobileLayoutKind layout) => layout == MobileLayoutKind.GuidedSteps ? 20 : 16;

    public static double RadiusClip(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => 14,
        MobileLayoutKind.ClipFirst => 12,
        _ => 6,
    };

    public static double RadiusControl(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => 14,
        MobileLayoutKind.ClipFirst => 12,
        _ => 8,
    };

    public static double RadiusCard(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => 18,
        MobileLayoutKind.ClipFirst => 16,
        _ => 12,
    };

    public static double RadiusSheet(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GuidedSteps => 28,
        MobileLayoutKind.ClipFirst => 22,
        _ => 16,
    };

    public static double PrimaryButtonHeight(MobileLayoutKind layout) => layout == MobileLayoutKind.GuidedSteps ? 56 : 44;

    public static double TrackHeight(MobileLayoutKind layout) => layout == MobileLayoutKind.StudioRail ? 36 : 34;

    public static string Elevation(MobileLayoutKind layout, ThemeMode mode) => layout switch
    {
        MobileLayoutKind.StudioRail => "flat-tonal",
        MobileLayoutKind.GuidedSteps => mode == ThemeMode.Light ? "card-shadow-0-2-8-6" : "raised-tone",
        _ => "glass-over-video",
    };

    public static (double y, double blur, double opacity) CardShadow(MobileLayoutKind layout, ThemeMode mode) =>
        layout == MobileLayoutKind.GuidedSteps && mode == ThemeMode.Light ? (2, 8, 0.06) : (0, 0, 0);

    public static IReadOnlyList<MotionToken> Motion(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioRail => new[]
        {
            new MotionToken("Tool rail swaps on selection", 220, "spring 0.30/0.86", "120 ms crossfade"),
            new MotionToken("Bottom sheet opens", 350, "spring 0.38/0.90", "150 ms fade"),
            new MotionToken("Clip snaps to an edit point", 90, "ease out (0.2, 0, 0, 1)", "instant"),
            new MotionToken("Scrub and pinch-zoom", 0, "follow finger 1:1, deceleration 0.998", "same, no fling"),
            new MotionToken("Split", 160, "spring 0.25/0.80", "no gap animation"),
            new MotionToken("Export progress", 0, "linear ring", "percentage text only"),
        },
        MobileLayoutKind.GuidedSteps => new[]
        {
            new MotionToken("Next step", 280, "slide+fade ease in-out (0.4, 0, 0.2, 1)", "150 ms crossfade"),
            new MotionToken("Tip appears", 200, "fade and rise 6 pt ease out", "fade only"),
            new MotionToken("Checklist item completes", 240, "spring 0.35/0.70", "swap the icon"),
            new MotionToken("Choice card selected", 150, "border and fill ease out", "instant"),
            new MotionToken("Clip ready", 400, "gold check 1 to 1.08 to 1", "static check"),
        },
        _ => new[]
        {
            new MotionToken("Found clip card appears", 320, "spring 0.42/0.82, scale 0.96 to 1, 60 ms stagger", "fade in, no stagger"),
            new MotionToken("Score ring fills", 600, "ease out (0.22, 1, 0.36, 1)", "final value"),
            new MotionToken("Feed swipe to next clip", 0, "paging spring 0.35/1.0", "same, no parallax"),
            new MotionToken("Word struck out", 160, "strike line draws left to right", "instant strike"),
            new MotionToken("Transcript to timeline", 320, "shared-element morph", "crossfade"),
        },
    };

    public static IReadOnlyList<HapticToken> Haptics(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioRail => new[]
        {
            new HapticToken("Clip edge or playhead snaps", "Selection changed", "SEGMENT_TICK"),
            new HapticToken("Split", "Impact rigid", "CONTEXT_CLICK"),
            new HapticToken("Grab a trim handle", "Impact light", "GESTURE_START"),
            new HapticToken("Trim hits the end of the source", "Notification warning", "REJECT"),
            new HapticToken("Long-press to reorder", "Impact medium", "LONG_PRESS"),
            new HapticToken("Pick a caption preset", "Selection changed", "CLOCK_TICK"),
            new HapticToken("Export finished", "Notification success", "CONFIRM"),
            new HapticToken("Whisper or export failed", "Notification error", "REJECT"),
        },
        MobileLayoutKind.GuidedSteps => new[]
        {
            new HapticToken("Step completed", "Impact light", "CONFIRM"),
            new HapticToken("Choice card selected", "Selection changed", "CLOCK_TICK"),
            new HapticToken("Trim handle grabbed", "Impact medium", "GESTURE_START"),
            new HapticToken("Trim handle snaps to a sentence", "Selection changed", "SEGMENT_TICK"),
            new HapticToken("Split here", "Impact rigid", "CONTEXT_CLICK"),
            new HapticToken("Clips ready", "Notification success", "CONFIRM"),
            new HapticToken("Something went wrong", "Notification error", "REJECT"),
        },
        _ => new[]
        {
            new HapticToken("Score revealed on a new card", "Impact soft", "CLOCK_TICK"),
            new HapticToken("Like a clip", "Impact light", "VIRTUAL_KEY"),
            new HapticToken("Selection snaps to a sentence edge", "Selection changed", "SEGMENT_TICK"),
            new HapticToken("Words cut", "Impact rigid", "CONTEXT_CLICK"),
            new HapticToken("Feed reaches the last clip", "Notification warning", "REJECT"),
            new HapticToken("All Shorts exported", "Notification success", "CONFIRM"),
            new HapticToken("Processing failed", "Notification error", "REJECT"),
        },
    };

    public static readonly string[] CaptionPresets =
        { "Karaoke gold", "Karaoke pop", "Keyword punch", "Karaoke box", "Word bounce", "Outline viral" };

    public static readonly string[] CaptionPresetIds =
        { "karaoke-gold", "karaoke-pop", "keyword-punch", "karaoke-box", "bounce", "outline-viral" };

    public static readonly string[] CaptionPlain =
    {
        "Gold word follows the speaker",
        "Spoken word grows",
        "One big word per line",
        "Gold box behind each word",
        "Words hop as they're said",
        "Bold outline, all caps",
    };

    public static readonly string[] HighlightColors = { "#FFD25A", "#FFFFFF", "#FF8A3D", "#7FD1FF" };

    public static string LayoutName(MobileLayoutKind k) => k switch
    {
        MobileLayoutKind.StudioRail => "Studio Rail",
        MobileLayoutKind.GuidedSteps => "Guided Steps",
        _ => "Clip First",
    };

    public static MobileLayoutKind ParseLayout(string? s) => s?.Trim().ToUpperInvariant() switch
    {
        "A" or "STUDIO" or "STUDIO RAIL" or "0" => MobileLayoutKind.StudioRail,
        "B" or "GUIDED" or "GUIDED STEPS" or "1" => MobileLayoutKind.GuidedSteps,
        _ => MobileLayoutKind.ClipFirst,
    };

    public static ThemeMode ParseMode(string? s) =>
        string.Equals(s, "light", StringComparison.OrdinalIgnoreCase) ? ThemeMode.Light : ThemeMode.Dark;

    public static double Luminance(string hex)
    {
        hex = hex.TrimStart('#');
        double C(int i)
        {
            double v = int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * C(0) + 0.7152 * C(2) + 0.0722 * C(4);
    }

    public static double Contrast(string a, string b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static IReadOnlyList<ContrastPair> ContrastReport(MobileLayoutKind layout, ThemeMode mode)
    {
        var p = PaletteOf(layout, mode);
        (string n, string fg, string bg)[] pairs =
        {
            ("Text on background", p.Text, p.Bg),
            ("Text on surface", p.Text, p.Surface),
            ("Secondary text on background", p.Text2, p.Bg),
            ("Secondary text on raised", p.Text2, p.Raised),
            ("Gold text on background", p.GoldText, p.Bg),
            ("Gold text on surface", p.GoldText, p.Surface),
            ("Text on gold buttons", p.OnGold, p.Gold),
            ("Success on surface", p.Success, p.Surface),
            ("Danger on surface", p.Danger, p.Surface),
            ("Warning on surface", p.Warning, p.Surface),
            ("Info on surface", p.Info, p.Surface),
        };
        return pairs.Select(x =>
        {
            double r = Contrast(x.fg, x.bg);
            return new ContrastPair(x.n, x.fg, x.bg, r, r + 1e-9 >= AaText);
        }).ToList();
    }

    /// <summary>Resource-dictionary keys written by the mobile ThemeService.</summary>
    public static IReadOnlyDictionary<string, string> ColorMap(MobileLayoutKind layout, ThemeMode mode)
    {
        var p = PaletteOf(layout, mode);
        return new Dictionary<string, string>
        {
            ["Bg"] = p.Bg, ["Surface"] = p.Surface, ["Raised"] = p.Raised, ["Border"] = p.Border,
            ["Text"] = p.Text, ["Text2"] = p.Text2, ["Gold"] = p.Gold, ["GoldText"] = p.GoldText,
            ["OnGold"] = p.OnGold, ["Success"] = p.Success, ["Warning"] = p.Warning,
            ["Danger"] = p.Danger, ["Info"] = p.Info,
            ["VideoWhite"] = "#FFFFFF", ["VideoGold"] = "#FFD25A", ["VideoInk"] = "#0B0B0B",
            ["PreviewBlack"] = "#000000", ["Scrim"] = "#66000000",
        };
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }

        C("default layout is Clip First", ParseLayout(null) == MobileLayoutKind.ClipFirst);
        C("parse A", ParseLayout("A") == MobileLayoutKind.StudioRail);
        C("parse B", ParseLayout("Guided Steps") == MobileLayoutKind.GuidedSteps);
        C("C dark bg is black", PaletteOf(MobileLayoutKind.ClipFirst, ThemeMode.Dark).Bg == "#000000");
        C("C dark gold", PaletteOf(MobileLayoutKind.ClipFirst, ThemeMode.Dark).Gold == "#FFD25A");
        C("C light bg", PaletteOf(MobileLayoutKind.ClipFirst, ThemeMode.Light).Bg == "#F6F4EF");
        C("A dark bg", PaletteOf(MobileLayoutKind.StudioRail, ThemeMode.Dark).Bg == "#0A0A0A");
        C("B dark gold", PaletteOf(MobileLayoutKind.GuidedSteps, ThemeMode.Dark).Gold == "#F2C94C");
        C("six caption presets", CaptionPresets.Length == 6);
        C("C uses Inter", FontFamily(MobileLayoutKind.ClipFirst) == "Inter");
        C("B uses Nunito", FontFamily(MobileLayoutKind.GuidedSteps) == "Nunito");
        C("C screen margin 16", ScreenMargin(MobileLayoutKind.ClipFirst) == 16);
        C("B primary button 56", PrimaryButtonHeight(MobileLayoutKind.GuidedSteps) == 56);
        C("C sheet radius 22", RadiusSheet(MobileLayoutKind.ClipFirst) == 22);
        C("A motion has 6 rows", Motion(MobileLayoutKind.StudioRail).Count == 6);
        C("C haptics include like", Haptics(MobileLayoutKind.ClipFirst).Any(h => h.Moment.Contains("Like")));

        foreach (MobileLayoutKind layout in Enum.GetValues<MobileLayoutKind>())
        foreach (ThemeMode mode in Enum.GetValues<ThemeMode>())
        {
            var report = ContrastReport(layout, mode);
            var failPair = report.FirstOrDefault(p => !p.PassAa);
            C($"{LayoutName(layout)} {mode} WCAG AA", failPair == null,
                failPair == null ? "" : $"{failPair.Name} {failPair.Ratio:0.00}");
        }
        return fail;
    }
}
