using System.Globalization;

namespace CutPro;

/// <summary>Direction B · Card Gallery tokens. Platform-neutral so the Avalonia port can reuse them.</summary>
public static class EffectsTokens
{
    public const double ControlRadius = 8;
    public const double CardRadius = 12;
    public const double PanelRadius = 14;
    public const double ChipRadius = 999;
    public const double BadgeRadius = 8;
    public const double RailWidth = 70;
    public const double LibraryWidth = 640;
    public const double InspectorWidth = 340;
    public const double PackAboutWidth = 300;
    public const double CardWidth = 166;
    public const double CardHeight = 93;
    public const double CardGap = 14;
    public const double CardRowGap = 12;
    public const double PanePad = 12;
    public const double MinHit = 32;
    public const double SearchHeight = 32;
    public const double ChipHeight = 26;
    public const double HeaderHeight = 40;
    public const double HoverLift = 2;
    public const double FocusRing = 2;
    public const double FocusOffset = 2;
    public const string UiFont = "Segoe UI";
    public const string DisplayFont = "VEdit Display";
    public const string MonoFont = "Cascadia Mono, Consolas";
    public const string VGold = "#FFD25A";

    public static readonly EffectsPalette Dark = new(
        "#0D0B08", "#14110C", "#1B1711", "#262016", "#40372A",
        "#FFF8E7", "#CBBFA3", "#F2C94C", "#F2C94C", "#1A1408",
        "#8CC8FF", "#7ED29A", "#FF8A7A", "#C9A7FF", "#FFB070", "#F2C94C");

    public static readonly EffectsPalette Light = new(
        "#FFFCF5", "#F7F0E2", "#FFFFFF", "#F6EEDC", "#E2D6BC",
        "#1C170E", "#5A4F3B", "#D4A62A", "#7F5F0A", "#1A1408",
        "#1B5E9E", "#1F7A45", "#B03328", "#6B3FA0", "#9A4A0C", "#7F5F0A");

    public static EffectsPalette Palette(bool light) => light ? Light : Dark;

    public static readonly (string Name, double Size, double Line, int Weight)[] TypeScale =
    [
        ("Panel title", 15, 20, 700),
        ("Item name", 12.5, 16, 600),
        ("Body", 12, 18, 400),
        ("Meta", 11, 14, 400),
        ("Badge", 9.5, 16, 700),
        ("Pack title", 30, 36, 600),
        ("Timecode", 13, 18, 500),
    ];

    public static readonly EffectsMotion[] Motion =
    [
        new("Card hover", 140, "lift 2 px, shadow, gold ring", "Ring only, no lift"),
        new("Scrub preview", 0, "frame = pointer x across the tile", "Poster; P plays once"),
        new("Drag ghost", 120, "spring, 96 px card, −3°", "Plain outline, no tilt"),
        new("Drop settles", 220, "spring into the cut, cut glows", "Instant place"),
        new("Store hero change", 300, "crossfade", "Instant swap"),
        new("Skeleton shimmer", 1200, "linear gradient sweep", "Static skeleton"),
        new("Toast", 200, "fade and 8 px rise, 4 s, 150 ms out", "Fade only"),
    ];

    /// <summary>Spec keys after checking existing bindings. Ctrl+5 already opens Guided Script Share
    /// (<c>HandleLayoutKey</c>), so Effects uses Ctrl+Shift+5. Ctrl+F, Alt+1–5, P, Alt+D and Shift+F stay as specified.</summary>
    public static readonly (string Action, string Windows, string Mac)[] Keys =
    [
        ("Open or close Effects", "Ctrl+Shift+5", "⌘⇧5"),
        ("Search in Effects", "Ctrl+F", "⌘F"),
        ("Jump to category 1 to 5", "Alt+1 … Alt+5", "⌥1 … ⌥5"),
        ("Move between items", "Arrow keys, Home, End", "Arrow keys, Home, End"),
        ("Preview the focused item", "P (hold to loop)", "P (hold to loop)"),
        ("Apply to selection or at playhead", "Enter", "Return"),
        ("Apply default transition (unchanged)", "Ctrl+D, Ctrl+Shift+D, Shift+D", "⌘D, ⇧⌘D, ⇧D"),
        ("Make focused transition the default", "Alt+D", "⌥D"),
        ("Favorite", "Shift+F", "⇧F"),
        ("Open the inspector", "Ctrl+Alt+B (unchanged)", "⌥⌘B"),
        ("Get the focused pack", "Enter on the button", "Return on the button"),
        ("Close popover or panel", "Esc", "Esc"),
    ];

    public static readonly (string Track, string Hex)[] Tracks =
    [
        ("video", "#3D5A8A"), ("audio", "#2F7A58"), ("title", "#7E4E96"),
        ("music", "#6A5A2E"), ("sfx", "#2C6E7F"), ("over", "#8A4B2E"),
    ];

    public static IReadOnlyList<DesktopContrast> ContrastChecks(bool light)
    {
        var p = Palette(light);
        (string Name, string Fg, string Bg)[] pairs =
        [
            ("Primary text on window", p.Text, p.Bg),
            ("Secondary text on panel", p.Text2, p.Surface),
            ("Gold text on panel", p.GoldText, p.Surface),
            ("Button text on gold", p.OnGold, p.Gold),
            ("Recorded badge", p.Info, p.Surface),
            ("Free, Installed", p.Success, p.Surface),
            ("Error text", p.Danger, p.Surface),
            ("Text in inputs", p.Text, p.Raised),
        ];
        return pairs.Select(x =>
        {
            double r = DesktopTokens.ContrastRatio(x.Fg, x.Bg);
            return new DesktopContrast(x.Name, x.Fg, x.Bg, r, r >= DesktopTokens.AaText);
        }).ToList();
    }

    public static double RingContrast(bool light)
    {
        var p = Palette(light);
        return DesktopTokens.ContrastRatio(p.Ring, p.Surface);
    }
}

public sealed record EffectsPalette(
    string Bg, string Chrome, string Surface, string Raised, string Border,
    string Text, string Text2, string Gold, string GoldText, string OnGold,
    string Info, string Success, string Danger, string Purple, string Coral, string Ring);

public sealed record EffectsMotion(string Name, double DurationMs, string Curve, string ReduceMotion);
