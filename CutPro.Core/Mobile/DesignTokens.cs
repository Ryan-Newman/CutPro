using System.Globalization;

namespace CutPro;

/// <summary>A Studio Bar, B Clip Feed 2.0 (default), C Gold Glass.</summary>
public enum MobileLayoutKind { StudioBar = 0, ClipFeed = 1, GoldGlass = 2 }
public enum ThemeMode { Dark = 0, Light = 1 }

/// <summary>One Black &amp; Gold palette from the mobile UX audit spec.</summary>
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
    public const string CaptionFont = "MontserratExtraBold";
    public const double MinTouchIos = 44;
    public const double MinTouchAndroid = 48;
    public const double AaText = 4.5;
    public const string VideoWhite = "#FFFFFF";
    public const string VideoGold = "#FFD25A";
    public const string VideoInk = "#0B0B0B";

    public static readonly Palette[][] Palettes =
    {
        // A Studio Bar
        new[]
        {
            new Palette("#0A0A0A", "#161616", "#222222", "#333333", "#F5F5F5", "#A6A6A6", "#FFC83D", "#FFC83D", "#1A1300", "#5EDB94", "#FFB347", "#FF7A70", "#7FC8FF"),
            new Palette("#F7F7F5", "#FFFFFF", "#EDEDEA", "#D6D6D1", "#121212", "#5A5A56", "#F0B72A", "#765500", "#1A1300", "#14713B", "#8A5300", "#B42318", "#0F5C99"),
        },
        // B Clip Feed 2.0 (default). Black and Gold.
        new[]
        {
            new Palette("#000000", "#121212", "#1E1C18", "#34302A", "#FFFFFF", "#ABA59B", "#FFD25A", "#FFD25A", "#140F00", "#5EDB94", "#FFB347", "#FF7A70", "#7FC8FF"),
            new Palette("#F6F4EF", "#FFFFFF", "#ECE8DF", "#D8D2C4", "#0F0E0B", "#57524A", "#E0B43A", "#7A5A00", "#140F00", "#14713B", "#8A5300", "#B42318", "#0F5C99"),
        },
        // C Gold Glass
        new[]
        {
            new Palette("#0B0A08", "#1A1713", "#262119", "#3D362A", "#FBF7EE", "#BDB39E", "#F5C451", "#F5C451", "#1C1400", "#5EDB94", "#FFB347", "#FF7A70", "#7FC8FF"),
            new Palette("#FBF8F1", "#FFFFFF", "#F2ECDF", "#E0D6C2", "#1B160D", "#5B513E", "#D9A935", "#7D5C06", "#1C1400", "#14713B", "#8A5300", "#B42318", "#0F5C99"),
        },
    };

    public static Palette PaletteOf(MobileLayoutKind layout, ThemeMode mode) =>
        Palettes[(int)layout][(int)mode];

    public static string FontFamily(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GoldGlass => "",
        _ => "Inter",
    };

    public static string FontFile(MobileLayoutKind layout, int weight)
    {
        if (layout == MobileLayoutKind.GoldGlass) return "";
        return weight >= 800 ? "InterExtraBold" : weight >= 700 ? "InterBold" : weight >= 600 ? "InterSemiBold" : weight >= 500 ? "InterMedium" : "InterRegular";
    }

    public static double StrokeWidth(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => 1.5,
        MobileLayoutKind.GoldGlass => 1.3,
        _ => 2.0,
    };

    public static IReadOnlyList<TypeStyle> TypeScale(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => new[]
        {
            new TypeStyle("Display", 28, 34, 800, "Screen titles (Projects)"),
            new TypeStyle("Title", 20, 26, 700, "Sheet titles"),
            new TypeStyle("Headline", 17, 22, 650, "Section heads, clip names"),
            new TypeStyle("Body", 15, 20, 400, "Lists, settings"),
            new TypeStyle("Callout", 13, 18, 600, "Chips, toolbar labels"),
            new TypeStyle("Caption", 11, 14, 600, "Badges, ruler"),
            new TypeStyle("Timecode", 12, 16, 650, "00:12.4 / 00:52.0"),
        },
        MobileLayoutKind.GoldGlass => new[]
        {
            new TypeStyle("Large title", 34, 41, 800, "Projects, 8 Shorts"),
            new TypeStyle("Title", 22, 28, 750, "Card titles"),
            new TypeStyle("Headline", 17, 22, 700, "Section heads"),
            new TypeStyle("Body", 16, 21, 400, "Lists"),
            new TypeStyle("Footnote", 13, 18, 600, "Capsule labels"),
            new TypeStyle("Caption 2", 11, 13, 650, "Tool labels"),
            new TypeStyle("Progress", 28, 28, 800, "68%"),
        },
        _ => new[]
        {
            new TypeStyle("Wordmark", 17, 20, 850, "V-Edit, gold"),
            new TypeStyle("Display", 26, 32, 800, "Results headline"),
            new TypeStyle("Title", 19, 24, 800, "Sheet titles, clip title on video"),
            new TypeStyle("Body", 15, 21, 450, "Transcript, lists"),
            new TypeStyle("Callout", 13, 18, 650, "Chips, grades"),
            new TypeStyle("Caption", 11, 14, 600, "Meta lines, badges"),
            new TypeStyle("Score", 15, 15, 800, "92 inside the ring"),
        },
    };

    public static double TypeSize(MobileLayoutKind layout, string name) =>
        TypeScale(layout).First(t => t.Name == name).Size;

    public static IReadOnlyList<double> Spacing(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.GoldGlass => new[] { 8.0, 16, 24, 32 },
        MobileLayoutKind.ClipFeed => new[] { 4.0, 8, 12, 16, 20, 28 },
        _ => new[] { 4.0, 8, 12, 16, 24, 32 },
    };

    public static double ScreenMargin(MobileLayoutKind layout) => 16;

    public static double RadiusClip(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => 5,
        MobileLayoutKind.GoldGlass => 16,
        _ => 12,
    };

    public static double RadiusControl(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => 8,
        _ => 999,
    };

    public static double RadiusCard(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => 12,
        MobileLayoutKind.GoldGlass => 22,
        _ => 16,
    };

    public static double RadiusSheet(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => 18,
        MobileLayoutKind.GoldGlass => 30,
        _ => 24,
    };

    public static double PrimaryButtonHeight(MobileLayoutKind layout) => layout == MobileLayoutKind.GoldGlass ? 44 : 42;

    public static double TrackHeight(MobileLayoutKind layout) => layout == MobileLayoutKind.StudioBar ? 30 : 28;

    public static double MinTouch(bool android) => android ? MinTouchAndroid : MinTouchIos;

    public static string Elevation(MobileLayoutKind layout, ThemeMode mode) => layout switch
    {
        MobileLayoutKind.StudioBar => "flat-border",
        MobileLayoutKind.GoldGlass => "glass-18-blur",
        _ => "tonal-steps",
    };

    public static (double y, double blur, double opacity) CardShadow(MobileLayoutKind layout, ThemeMode mode) =>
        layout == MobileLayoutKind.GoldGlass ? (8, 28, 0.28) : (0, 0, 0);

    public static IReadOnlyList<MotionToken> Motion(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => new[]
        {
            new MotionToken("Toolbar swaps to clip tools", 200, "cubic-bezier(.2,0,0,1), slide 12 pt + fade", "Crossfade 100 ms"),
            new MotionToken("Clip select border", 100, "ease-out", "Instant"),
            new MotionToken("Sheet open", 350, "spring response .35, damping .9", "Fade 150 ms"),
            new MotionToken("Snap to playhead", 80, "ease-out pull", "Instant"),
            new MotionToken("Tab change", 150, "crossfade", "Instant"),
            new MotionToken("Timeline pinch zoom", 0, "follows fingers at 60 fps", "Same, no inertia"),
        },
        MobileLayoutKind.GoldGlass => new[]
        {
            new MotionToken("Project card to editor", 420, "shared-element zoom, spring bounce .15", "Crossfade 150 ms"),
            new MotionToken("Tab capsule highlight", 350, "spring morph between icons", "Instant"),
            new MotionToken("Card stack swipe", 450, "spring response .45, damping .8", "Crossfade, no scale"),
            new MotionToken("Style wheel", 240, "snap, center grows 42 to 56 pt", "Instant select"),
            new MotionToken("Glass on scroll", 0, "blur follows content at 60 fps", "Reduce Transparency: solid surface"),
            new MotionToken("Export ring", 0, "linear, tracks real progress", "Same"),
        },
        _ => new[]
        {
            new MotionToken("Swipe to next clip", 380, "spring response .38, damping .86, vertical paging", "Crossfade 120 ms, no slide"),
            new MotionToken("Like", 280, "scale 1 to 1.25 to 1 spring + fill", "Fill only"),
            new MotionToken("Score ring on appear", 600, "ease-out arc sweep", "Drawn full"),
            new MotionToken("Filler word struck", 120, "strike line wipes left to right", "Instant"),
            new MotionToken("Sheet open", 400, "spring response .4, damping .88", "Fade 150 ms"),
            new MotionToken("Auto Clip progress", 1600, "ring breathes 0.9 to 1", "Static ring"),
        },
    };

    public static IReadOnlyList<HapticToken> Haptics(MobileLayoutKind layout) => layout switch
    {
        MobileLayoutKind.StudioBar => new[]
        {
            new HapticToken("Clip selected", "Light impact", "CONTEXT_CLICK"),
            new HapticToken("Edge snaps to playhead", "Selection tick", "CLOCK_TICK"),
            new HapticToken("Split", "Medium impact", "KEYBOARD_TAP"),
            new HapticToken("Trim handle grab / release", "Soft / rigid impact", "GESTURE_START / END"),
            new HapticToken("Export finished", "Success notification", "CONFIRM"),
            new HapticToken("Action failed", "Error notification", "REJECT"),
        },
        MobileLayoutKind.GoldGlass => new[]
        {
            new HapticToken("Tab change", "Selection tick", "CLOCK_TICK"),
            new HapticToken("Card stack snaps", "Soft impact", "GESTURE_END"),
            new HapticToken("Style wheel detent", "Selection tick", "CLOCK_TICK"),
            new HapticToken("Split / delete", "Medium / rigid impact", "KEYBOARD_TAP"),
            new HapticToken("Export done", "Success notification", "CONFIRM"),
            new HapticToken("Can't post (not signed in)", "Warning notification", "REJECT"),
        },
        _ => new[]
        {
            new HapticToken("Swipe lands on next clip", "Selection tick", "CLOCK_TICK"),
            new HapticToken("Like", "Light impact", "CONTEXT_CLICK"),
            new HapticToken("Skip", "Soft impact", "VIRTUAL_KEY"),
            new HapticToken("Cut filler words", "Rigid impact", "KEYBOARD_TAP"),
            new HapticToken("Caption preset applied", "Selection tick", "CLOCK_TICK"),
            new HapticToken("Shorts ready or post published", "Success notification", "CONFIRM"),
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

    public static readonly string[] HighlightColors = { "#FFD25A", "#FFFFFF", "#6EE7A0", "#7FD1FF", "#FF7EB6" };

    public static string LayoutName(MobileLayoutKind k) => k switch
    {
        MobileLayoutKind.StudioBar => "Studio Bar",
        MobileLayoutKind.GoldGlass => "Gold Glass",
        _ => "Clip Feed 2.0",
    };

    public static string LayoutLetter(MobileLayoutKind k) => k switch
    {
        MobileLayoutKind.StudioBar => "A",
        MobileLayoutKind.GoldGlass => "C",
        _ => "B",
    };

    public static MobileLayoutKind ParseLayout(string? s) => s?.Trim().ToUpperInvariant() switch
    {
        "A" or "STUDIO" or "STUDIO BAR" or "STUDIO RAIL" or "0" => MobileLayoutKind.StudioBar,
        "C" or "GLASS" or "GOLD GLASS" => MobileLayoutKind.GoldGlass,
        "B" or "CLIP" or "CLIP FEED" or "CLIP FEED 2.0" or "CLIP FIRST" or "1" => MobileLayoutKind.ClipFeed,
        _ => MobileLayoutKind.ClipFeed,
    };

    public static ThemeMode ParseMode(string? s) =>
        string.Equals(s, "light", StringComparison.OrdinalIgnoreCase) ? ThemeMode.Light : ThemeMode.Dark;

    /// <summary>Letter grade for a 0–100 Hook, Flow or Value score.</summary>
    public static string Grade(int score) => score switch
    {
        >= 93 => "A",
        >= 90 => "A−",
        >= 87 => "B+",
        >= 83 => "B",
        >= 80 => "B−",
        >= 73 => "C+",
        >= 67 => "C",
        _ => "C−",
    };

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
            ["VideoWhite"] = VideoWhite, ["VideoGold"] = VideoGold, ["VideoInk"] = VideoInk,
            ["PreviewBlack"] = "#000000", ["Scrim"] = "#66000000",
        };
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }

        C("default layout is Clip Feed", ParseLayout(null) == MobileLayoutKind.ClipFeed);
        C("parse A", ParseLayout("A") == MobileLayoutKind.StudioBar);
        C("parse B", ParseLayout("Clip Feed") == MobileLayoutKind.ClipFeed);
        C("parse C", ParseLayout("C") == MobileLayoutKind.GoldGlass);
        C("old Clip First maps to B", ParseLayout("Clip First") == MobileLayoutKind.ClipFeed);
        C("B dark bg is black", PaletteOf(MobileLayoutKind.ClipFeed, ThemeMode.Dark).Bg == "#000000");
        C("B dark gold", PaletteOf(MobileLayoutKind.ClipFeed, ThemeMode.Dark).Gold == "#FFD25A");
        C("B light bg", PaletteOf(MobileLayoutKind.ClipFeed, ThemeMode.Light).Bg == "#F6F4EF");
        C("A dark bg", PaletteOf(MobileLayoutKind.StudioBar, ThemeMode.Dark).Bg == "#0A0A0A");
        C("A dark surface", PaletteOf(MobileLayoutKind.StudioBar, ThemeMode.Dark).Surface == "#161616");
        C("C dark bg", PaletteOf(MobileLayoutKind.GoldGlass, ThemeMode.Dark).Bg == "#0B0A08");
        C("C dark gold", PaletteOf(MobileLayoutKind.GoldGlass, ThemeMode.Dark).Gold == "#F5C451");
        C("six caption presets", CaptionPresets.Length == 6);
        C("A and B use Inter", FontFamily(MobileLayoutKind.ClipFeed) == "Inter" && FontFamily(MobileLayoutKind.StudioBar) == "Inter");
        C("C uses system font", FontFamily(MobileLayoutKind.GoldGlass) == "");
        C("B screen margin 16", ScreenMargin(MobileLayoutKind.ClipFeed) == 16);
        C("A clip radius 5", RadiusClip(MobileLayoutKind.StudioBar) == 5);
        C("B sheet radius 24", RadiusSheet(MobileLayoutKind.ClipFeed) == 24);
        C("C sheet radius 30", RadiusSheet(MobileLayoutKind.GoldGlass) == 30);
        C("B stroke 2", StrokeWidth(MobileLayoutKind.ClipFeed) == 2);
        C("A stroke 1.5", StrokeWidth(MobileLayoutKind.StudioBar) == 1.5);
        C("C stroke 1.3", StrokeWidth(MobileLayoutKind.GoldGlass) == 1.3);
        C("A motion has 6 rows", Motion(MobileLayoutKind.StudioBar).Count == 6);
        C("B haptics include like", Haptics(MobileLayoutKind.ClipFeed).Any(h => h.Moment.Contains("Like")));
        C("grade 95 is A", Grade(95) == "A");
        C("grade 88 is B+", Grade(88) == "B+");
        C("five highlight colors", HighlightColors.Length == 5);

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
