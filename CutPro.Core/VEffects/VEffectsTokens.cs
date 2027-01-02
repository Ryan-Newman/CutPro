using System.Globalization;

namespace CutPro;

/// <summary>Studio Mode palette and sizes from the approved V-Effects B mockups. Screens read these; they do not hardcode hex.</summary>
public sealed record VEffectsPalette(
    string Bg, string Surface, string Raised, string Border, string Text, string Text2,
    string Gold, string GoldText, string OnGold, string Chrome, string Sel, string Scrim);

public static class VEffectsTokens
{
    public const string Format = "veffect/1";
    public const int FormatVersion = 1;
    public const int MobileLayerCap = 12;
    public const double DefaultFps = 30;
    public const double MotionBlurShutter = 180;
    public const string VideoGold = "#FFD25A";
    public const string HandleInk = "#2A2620";
    public const string SelectedKeyBorder = "#8A6A10";
    public const string SpeedGraph = "#7FC8FF";

    public static readonly VEffectsPalette Dark = new(
        "#0B0A08", "#15130F", "#221F19", "#3A342A", "#FFFFFF", "#ABA59B",
        "#FFD25A", "#FFD25A", "#140F00", "#000000", "#24FFD25A", "#8C000000");

    public static readonly VEffectsPalette Light = new(
        "#F6F4EF", "#FFFFFF", "#ECE8DF", "#D8D2C4", "#0F0E0B", "#57524A",
        "#E0B43A", "#7A5A00", "#140F00", "#E9E5DB", "#33E0B43A", "#52000000");

    public static readonly (string Id, string Hex)[] TrackColors =
    [
        ("video", "#3D5A8A"), ("text", "#7E4E96"), ("shape", "#2C6E7F"),
        ("matte", "#8A4B2E"), ("adj", "#6A5A2E"), ("audio", "#2F7A58"), ("cap", "#5A5247"),
        ("image", "#3D5A8A"),
    ];

    public static readonly string[] EaseNames = ["Linear", "Smooth", "Ease out", "Back", "Bounce", "Custom"];
    public static readonly string[] BlendModes = ["normal", "multiply", "screen", "overlay", "add", "softlight"];
    public static readonly string[] LayerTypes = ["video", "text", "shape", "image", "adjustment"];
    public static readonly string[] ReservedLayerTypes = ["cutout", "tracker"];

    public const double DeskWidth = 1440;
    public const double DeskWinHeight = 900;
    public const double DeskMacHeight = 942;
    public const double TitleWin = 32;
    public const double TitleMac = 24;
    public const double ToolbarWin = 50;
    public const double ToolbarMac = 52;
    public const double PaneRadius = 10;
    public const double PaneHeader = 36;
    public const double LayersWidth = 300;
    public const double InspectorWidth = 360;
    public const double ToolRail = 52;
    public const double ToolHit = 38;
    public const double LayerRow = 50;
    public const double PropRow = 32;
    public const double BottomHeight = 290;
    public const double GraphWidth = 560;
    public const double DopeHeader = 38;
    public const double BtnHeight = 30;
    public const double BtnRadius = 6;
    public const double ChipHeight = 26;
    public const double ChipRadius = 13;
    public const double Gap = 10;
    public const double BodyPad = 12;
    public const double FontBody = 13;
    public const double FontTitle = 15;
    public const double FontPane = 12;
    public const double PhoneLayerHit = 44;
    public const double PhoneToolH = 40;
    public const double IosSheetStudio = 520;
    public const double AndroidSheetStudio = 570;
    public const double IosViewer = 400;
    public const double AndroidViewer = 440;

    public static VEffectsPalette Palette(bool light) => light ? Light : Dark;

    public static string TrackColor(string type) => type switch
    {
        "text" => "#7E4E96",
        "shape" => "#2C6E7F",
        "adjustment" => "#6A5A2E",
        "cutout" or "matte" => "#8A4B2E",
        _ => "#3D5A8A",
    };

    public static double Contrast(string fg, string bg)
    {
        double l1 = Lum(fg), l2 = Lum(bg);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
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

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }
        One("dark bg matches mockup", Dark.Bg == "#0B0A08");
        One("dark gold matches mockup", Dark.Gold == "#FFD25A");
        One("light bg matches mockup", Light.Bg == "#F6F4EF");
        One("light gold text matches mockup", Light.GoldText == "#7A5A00");
        One("six blend modes", BlendModes.Length == 6);
        One("five mvp layer types", LayerTypes.Length == 5);
        One("cutout stays reserved", ReservedLayerTypes.Contains("cutout"));
        One("dark body contrast", Contrast(Dark.Text, Dark.Bg) >= 4.5, Contrast(Dark.Text, Dark.Bg).ToString("0.00"));
        One("light body contrast", Contrast(Light.Text, Light.Bg) >= 4.5, Contrast(Light.Text, Light.Bg).ToString("0.00"));
        One("gold label contrast", Contrast(Dark.OnGold, Dark.Gold) >= 4.5);
        return fail;
    }
}
