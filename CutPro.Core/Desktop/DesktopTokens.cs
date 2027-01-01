using System.Globalization;

namespace CutPro;

/// <summary>Windows desktop layout. Names stay distinct from <c>MobileLayoutKind</c> and the Win32 <c>LayoutKind</c> P/Invoke enum.</summary>
public enum DesktopLayoutKind
{
    /// <summary>A · Studio Pages — five task pages along the bottom.</summary>
    StudioPages = 0,
    /// <summary>B · Guided Script — transcript-first, five-step bar. Default.</summary>
    GuidedScript = 1,
    /// <summary>C · Clip First Desk — sidebar, Auto Clip leads.</summary>
    ClipFirstDesk = 2,
}

/// <summary>Task screens the desktop layouts can show. Calendar is the Clip First Desk sixth page.</summary>
public enum DesktopScreen
{
    Home = 0,
    Edit = 1,
    AutoClip = 2,
    Captions = 3,
    Export = 4,
    Calendar = 5,
}

public enum DesktopThemeMode { Dark = 0, Light = 1 }

/// <summary>One palette from the desktop redesign spec. Hex values are RRGGBB.</summary>
public sealed record DesktopPalette(
    string Bg, string Chrome, string Surface, string Raised, string Border,
    string Text, string Text2, string Gold, string GoldText, string OnGold,
    string Info, string Success, string Danger);

public sealed record DesktopRadii(double Control, double Card, double Panel);

public sealed record DesktopTypeRole(string Name, double Size, double Line, int Weight);

public sealed record DesktopMotion(string Name, double DurationMs, string Curve, string ReduceMotion);

public sealed record DesktopContrast(string Name, string Fg, string Bg, double Ratio, bool PassAa);

/// <summary>
/// Shared, swappable design tokens for the three desktop layouts.
/// Screens read these values; they do not hardcode a layout's hex or sizes.
/// WPF and Avalonia read the same tables.
/// </summary>
public static class DesktopTokens
{
    public const double AaText = 4.5;
    public const double CompactWidth = 1000;
    public const double CompactHeight = 480;
    public const string DisplayFont = "VEdit Display";
    public const string UiFont = "Segoe UI";
    public const string ScriptFont = "Segoe UI";
    public const string MonoFont = "Cascadia Mono, Consolas";
    public const string InterFont = "Inter";
    public const string WinUiFont = "Segoe UI Variable Text, Segoe UI";
    public const string MacUiFont = ".AppleSystemUIFont, SF Pro Text, Helvetica Neue";
    public const string WinMonoFont = "Cascadia Mono, Consolas";
    public const string MacMonoFont = "SF Mono, Menlo";

    public static readonly string[] StepNames = ["Import", "Script", "Clips", "Captions", "Share"];
    public static readonly string[] PageNames = ["Home", "Auto Clip", "Edit", "Captions", "Export"];
    public static readonly string[] SideNames = ["Home", "Auto Clip", "Edit", "Captions", "Export", "Calendar"];

    public static readonly DesktopPalette[][] Palettes =
    {
        // A Studio Pages
        [
            new("#0A0A0A", "#121008", "#15130E", "#201C14", "#3A3222", "#F4EEDF", "#B8AE95", "#E9BE3E", "#F0D05A", "#1A1408", "#7CC0FF", "#5FD68A", "#FF7A6B"),
            new("#FAF7F0", "#F1ECE0", "#FFFFFF", "#F1EBDD", "#DCD2BC", "#17140D", "#5E5544", "#C9A227", "#7A5C08", "#1A1408", "#1D5FA8", "#1E7A43", "#B8322A"),
        ],
        // B Guided Script
        [
            new("#0D0B08", "#14110C", "#1B1711", "#262016", "#40372A", "#FFF8E7", "#CBBFA3", "#F2C94C", "#F2C94C", "#1A1408", "#8CC8FF", "#7ED29A", "#FF8A7A"),
            new("#FFFCF5", "#F7F0E2", "#FFFFFF", "#F6EEDC", "#E2D6BC", "#1C170E", "#5A4F3B", "#D4A62A", "#7F5F0A", "#1A1408", "#1B5E9E", "#1F7A45", "#B03328"),
        ],
        // C Clip First Desk
        [
            new("#000000", "#0E0E0D", "#121212", "#1E1C18", "#34302A", "#FFFFFF", "#ABA59B", "#FFD25A", "#FFD25A", "#140F00", "#7FD1FF", "#6EE7A0", "#FF6B6B"),
            new("#F6F4EF", "#ECE8DF", "#FFFFFF", "#ECE8DF", "#D8D2C4", "#0F0E0B", "#57524A", "#E0B43A", "#7A5A00", "#140F00", "#0F5C99", "#16753F", "#B42318"),
        ],
    };

    public static DesktopLayoutKind DefaultLayout => DesktopLayoutKind.GuidedScript;

    public static DesktopPalette PaletteOf(DesktopLayoutKind layout, DesktopThemeMode mode) =>
        Palettes[(int)layout][(int)mode];

    public static DesktopRadii RadiiOf(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages => new(4, 6, 0),
        DesktopLayoutKind.GuidedScript => new(8, 14, 14),
        _ => new(6, 10, 10),
    };

    public static double SpacingOf(DesktopLayoutKind layout) => layout == DesktopLayoutKind.GuidedScript ? 8 : 4;

    public static double PagePadOf(DesktopLayoutKind layout) => layout == DesktopLayoutKind.GuidedScript ? 20 : 8;

    public static double MinHitOf(DesktopLayoutKind layout) => layout == DesktopLayoutKind.GuidedScript ? 32 : 24;

    /// <summary>WPF font stack. Avalonia uses the platform overload.</summary>
    public static string FontOf(DesktopLayoutKind layout) =>
        layout == DesktopLayoutKind.GuidedScript ? ScriptFont : UiFont;

    public static string FontOf(DesktopLayoutKind layout, bool mac) =>
        layout == DesktopLayoutKind.GuidedScript ? InterFont : mac ? MacUiFont : WinUiFont;

    public static string MonoOf(bool mac) => mac ? MacMonoFont : WinMonoFont;

    public static IReadOnlyList<DesktopTypeRole> TypeScale(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages =>
        [
            new("Caption", 11, 14, 400), new("Body", 13, 18, 400), new("Panel header", 11, 14, 600),
            new("Section title", 15, 20, 600), new("Page title", 20, 26, 600), new("Timecode", 15, 18, 500),
        ],
        DesktopLayoutKind.GuidedScript =>
        [
            new("Caption", 12, 16, 400), new("Body", 14, 20, 400), new("Transcript", 16, 26, 400),
            new("Step label", 14, 20, 600), new("Page title", 30, 38, 600), new("Timecode", 14, 18, 500),
        ],
        _ =>
        [
            new("Caption", 12, 16, 400), new("Body", 14, 20, 400), new("Body strong", 14, 20, 600),
            new("Subtitle", 20, 26, 600), new("Title", 28, 34, 700), new("Timecode", 16, 20, 500),
        ],
    };

    public static IReadOnlyList<DesktopMotion> MotionOf(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages =>
        [
            new("Page switch", 150, "cubic-bezier(0.2, 0, 0, 1)", "Instant swap"),
            new("Dock preview", 120, "ease-out", "Outline only"),
            new("Clip snap", 80, "linear", "Jump"),
            new("Toast", 200, "decelerate", "100 ms fade"),
        ],
        DesktopLayoutKind.GuidedScript =>
        [
            new("Step change", 240, "cubic-bezier(0.1, 0.9, 0.2, 1)", "100 ms crossfade"),
            new("Delete words", 180, "ease-in-out", "Strike, instant collapse"),
            new("Selection popover", 120, "decelerate", "Fade only"),
            new("Clip rows arrive", 200, "decelerate", "All appear at once"),
            new("Drop zone hover", 120, "ease-out", "Color only"),
        ],
        _ =>
        [
            new("Sidebar rail", 200, "cubic-bezier(0, 0, 0, 1)", "Instant"),
            new("Command palette", 150, "decelerate", "Fade only"),
            new("Gallery results", 250, "decelerate", "Appear at once"),
            new("Card select", 120, "ease-out", "Ring instant"),
        ],
    };

    public static string LayoutName(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages => "Studio Pages",
        DesktopLayoutKind.ClipFirstDesk => "Clip First Desk",
        _ => "Guided Script",
    };

    public static string LayoutLetter(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages => "A",
        DesktopLayoutKind.ClipFirstDesk => "C",
        _ => "B",
    };

    public static string LayoutPitch(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages => "Five task pages along the bottom: Home, Auto Clip, Edit, Captions, Export.",
        DesktopLayoutKind.ClipFirstDesk => "A sidebar app where Auto Clip leads, with ranked Shorts and a magnetic timeline.",
        _ => "Edit the video like a document. The transcript is the main surface, and five steps walk you from import to share.",
    };

    public static DesktopLayoutKind ParseLayout(string? raw) => raw?.Trim().ToUpperInvariant() switch
    {
        "A" or "STUDIOPAGES" or "STUDIO PAGES" => DesktopLayoutKind.StudioPages,
        "C" or "CLIPFIRSTDESK" or "CLIP FIRST DESK" or "CLIP FIRST" => DesktopLayoutKind.ClipFirstDesk,
        _ => DesktopLayoutKind.GuidedScript,
    };

    public static string StoreLayout(DesktopLayoutKind layout) => LayoutLetter(layout);

    public static DesktopScreen ScreenOfStep(int step) => step switch
    {
        1 => DesktopScreen.Edit,
        2 => DesktopScreen.AutoClip,
        3 => DesktopScreen.Captions,
        4 => DesktopScreen.Export,
        _ => DesktopScreen.Home,
    };

    public static int StepOf(DesktopScreen screen) => screen switch
    {
        DesktopScreen.Edit => 1,
        DesktopScreen.AutoClip => 2,
        DesktopScreen.Captions => 3,
        DesktopScreen.Export => 4,
        _ => 0,
    };

    public static DesktopScreen ScreenOfPage(int page) => page switch
    {
        1 => DesktopScreen.AutoClip,
        2 => DesktopScreen.Edit,
        3 => DesktopScreen.Captions,
        4 => DesktopScreen.Export,
        _ => DesktopScreen.Home,
    };


    public static bool Compact(double width, double height) => width < CompactWidth || height <= CompactHeight + 8;

    public static double ContrastRatio(string fg, string bg)
    {
        double l1 = Lum(fg), l2 = Lum(bg);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    public static IReadOnlyList<DesktopContrast> ContrastChecks(DesktopLayoutKind layout, DesktopThemeMode mode)
    {
        var p = PaletteOf(layout, mode);
        (string Name, string Fg, string Bg)[] pairs =
        [
            ("Body text on window", p.Text, p.Bg),
            ("Secondary text on window", p.Text2, p.Bg),
            ("Secondary text on panel", p.Text2, p.Surface),
            ("Secondary text on raised control", p.Text2, p.Raised),
            ("Text on title bar / sidebar", p.Text, p.Chrome),
            ("Gold text on window", p.GoldText, p.Bg),
            ("Gold text on panel", p.GoldText, p.Surface),
            ("Label on gold button", p.OnGold, p.Gold),
            ("Info", p.Info, p.Surface),
            ("Success", p.Success, p.Surface),
            ("Error", p.Danger, p.Surface),
        ];
        return pairs.Select(x =>
        {
            double r = ContrastRatio(x.Fg, x.Bg);
            return new DesktopContrast(x.Name, x.Fg, x.Bg, r, r >= AaText);
        }).ToList();
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        One("default desktop layout is Guided Script", DefaultLayout == DesktopLayoutKind.GuidedScript);
        One("layout letters parse", ParseLayout("A") == DesktopLayoutKind.StudioPages && ParseLayout("B") == DesktopLayoutKind.GuidedScript && ParseLayout("C") == DesktopLayoutKind.ClipFirstDesk);
        One("unknown layout falls back to Guided Script", ParseLayout(null) == DesktopLayoutKind.GuidedScript && ParseLayout("nope") == DesktopLayoutKind.GuidedScript);
        One("five guided steps", StepNames.Length == 5 && StepNames[0] == "Import" && StepNames[4] == "Share");
        One("compact breakpoint is under 1000", Compact(853, 480) && !Compact(1280, 720));
        One("WPF Guided Script font stays Segoe UI", FontOf(DesktopLayoutKind.GuidedScript) == ScriptFont);
        One("Avalonia Guided Script uses Inter", FontOf(DesktopLayoutKind.GuidedScript, false) == InterFont);

        foreach (DesktopLayoutKind layout in Enum.GetValues<DesktopLayoutKind>())
        foreach (DesktopThemeMode mode in Enum.GetValues<DesktopThemeMode>())
        {
            foreach (var c in ContrastChecks(layout, mode))
                One($"{LayoutLetter(layout)} {mode} {c.Name} ≥ 4.5", c.PassAa, $"{c.Ratio:0.00}:1");
            var radii = RadiiOf(layout);
            One($"{LayoutLetter(layout)} radii are positive", radii.Control > 0 && radii.Card > 0);
            One($"{LayoutLetter(layout)} type scale has six roles", TypeScale(layout).Count == 6);
            One($"{LayoutLetter(layout)} motion lists Reduce Motion fallbacks", MotionOf(layout).All(m => m.ReduceMotion.Length > 0));
        }
        return fail;
    }

    static double Lum(string hex)
    {
        hex = hex.Trim().TrimStart('#');
        if (hex.Length == 8) hex = hex[2..];
        int r = int.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int g = int.Parse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int b = int.Parse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        static double F(int v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * F(r) + 0.7152 * F(g) + 0.0722 * F(b);
    }
}
