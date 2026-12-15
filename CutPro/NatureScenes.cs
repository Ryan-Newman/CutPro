using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>
/// Nature theme photograph catalog (CC0 Poly Haven scenes + detail tiles) and per-panel assignments.
/// Surfaces are darkened for text readability; the user picks which photo goes on which panel via
/// <see cref="NatureBgUi"/>.
/// </summary>
public static class NatureScenes
{
    public sealed record Item(string Id, string Title, string Category, bool Detail = false);

    /// <summary>Panel regions that can receive a Nature photo (matches <c>Surf.*</c> / Card.Region, plus Win).</summary>
    public static readonly (string Key, string Label)[] Regions =
    {
        ("Win", "Window backdrop"),
        ("Title", "Title bar"),
        ("Activity", "Activity bar"),
        ("Side", "Side bar"),
        ("Editor", "Program monitor"),
        ("Panel", "Timeline"),
        ("Insp", "Inspector"),
        ("Status", "Status bar"),
    };

    public static readonly Item[] All =
    {
        // Landscapes (Poly Haven HDRI crops)
        new("blouberg_sunrise_1", "Blouberg sunrise", "Beach"),
        new("secluded_beach", "Secluded beach", "Beach"),
        new("umhlanga_sunrise", "Umhlanga sunrise", "Beach"),
        new("fish_hoek_beach", "Fish Hoek beach", "Beach"),
        new("spiaggia_di_mondello", "Mondello shore", "Island"),
        new("rainforest_trail", "Rainforest trail", "Jungle"),
        new("spooky_bamboo_morning", "Bamboo morning", "Jungle"),
        new("mossy_forest", "Mossy forest", "Jungle"),
        new("forest_slope", "Forest slope", "Forest"),
        new("niederwihl_forest", "Niederwihl forest", "Forest"),
        new("misty_pines", "Misty pines", "Forest"),
        new("snowy_forest", "Snowy forest", "Mountain"),
        new("valley_of_desolation", "Valley of Desolation", "Mountain"),
        new("meadow", "Mountain meadow", "Mountain"),
        new("lauter_waterfall", "Lauter waterfall", "Water"),
        new("crystal_falls", "Crystal Falls", "Water"),
        new("blue_grotto", "Blue grotto", "Water"),
        new("lake_pier", "Lake pier", "Water"),
        new("goegap", "Goegap desert", "Desert"),
        new("dry_cracked_lake", "Cracked lake bed", "Desert"),
        // Close-up tiles (optional)
        new("grass", "Grass & moss ground", "Detail", true),
        new("bark", "Tree bark", "Detail", true),
        new("dirt", "Damp earth", "Detail", true),
        new("moss", "Forest moss", "Detail", true),
        new("leaves", "Fallen leaves", "Detail", true),
        new("sand", "Coast sand", "Detail", true),
        new("water", "Lake water", "Detail", true),
        new("forest", "Forest vista", "Detail", true),
    };

    /// <summary>Sensible defaults: calmer / darker scenes for text-heavy panels.</summary>
    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["Win"] = "misty_pines",
        ["Title"] = "meadow",
        ["Activity"] = "goegap",
        ["Side"] = "rainforest_trail",
        ["Editor"] = "blue_grotto",
        ["Panel"] = "lake_pier",
        ["Insp"] = "secluded_beach",
        ["Status"] = "blouberg_sunrise_1",
    };

    static readonly Dictionary<string, BitmapSource> cache = new();
    static readonly object gate = new();

    public static Item? Of(string id) => All.FirstOrDefault(x => x.Id == id);
    public static IEnumerable<string> Categories => All.Select(x => x.Category).Distinct();

    /// <summary>Region → photo id from settings, falling back to defaults.</summary>
    public static Dictionary<string, string> EffectiveMap()
    {
        var map = new Dictionary<string, string>(Defaults);
        var saved = AppSettings.Current.NatureSurfaces;
        if (saved != null)
            foreach (var (k, v) in saved)
                if (!string.IsNullOrWhiteSpace(v) && Of(v) != null) map[k] = v;
        return map;
    }

    public static string IdFor(string region) => EffectiveMap().GetValueOrDefault(region, Defaults.GetValueOrDefault(region, "forest_slope"));

    /// <summary>0–255: how dark the photo overlay is (higher = more readable, less photo). Default 168.</summary>
    public static byte DimAmount
    {
        get
        {
            int d = AppSettings.Current.NatureDim;
            return (byte)Math.Clamp(d <= 0 ? 168 : d, 80, 230);
        }
    }

    public static void Set(string region, string id)
    {
        if (Of(id) == null) return;
        var s = AppSettings.Current;
        s.NatureSurfaces ??= new();
        s.NatureSurfaces[region] = id;
        AppSettings.Save();
        ClearCache();
    }

    public static void SetDim(byte dim)
    {
        AppSettings.Current.NatureDim = dim;
        AppSettings.Save();
        ClearCache();
    }

    public static void ResetDefaults()
    {
        AppSettings.Current.NatureSurfaces = new Dictionary<string, string>(Defaults);
        AppSettings.Current.NatureDim = 168;
        AppSettings.Save();
        ClearCache();
    }

    public static void ClearCache() { lock (gate) cache.Clear(); }

    /// <summary>Applies saved Nature photos onto <c>B.Surf.*</c> (call from <see cref="ThemeManager.Apply"/>).</summary>
    public static void ApplyToResources(ResourceDictionary res)
    {
        foreach (var (key, _) in Regions)
        {
            string id = IdFor(key);
            var item = Of(id);
            bool tiled = item?.Detail == true && key is not ("Win" or "Status" or "Editor");
            // Wide panels stretch; narrow detail bars can tile close-ups
            if (key is "Win" or "Status" or "Editor" or "Title") tiled = false;
            res["B.Surf." + key] = Brush(id, tiled);
            res["C.Surf." + key] = Average(id);
        }
    }

    public static Brush Brush(string id, bool tiled, byte? dim = null) => BrushFromSource(Bitmap(id), dim ?? DimAmount, !tiled);

    /// <summary>Photo brush with a baked readability veil (shared by Nature + Custom theme uploads).</summary>
    public static Brush BrushFromSource(BitmapSource src, byte dim, bool stretch)
    {
        var dimmed = Dimmed(src, dim);
        Brush b = stretch
            ? new ImageBrush(dimmed) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center }
            : new ImageBrush(dimmed) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Math.Min(512, dimmed.PixelWidth), Math.Min(512, dimmed.PixelHeight)), Stretch = Stretch.None };
        RenderOptions.SetCachingHint(b, CachingHint.Cache);
        b.Freeze();
        return b;
    }

    static BitmapSource Dimmed(BitmapSource src, byte veilAlpha)
    {
        string key = src.GetHashCode() + "|" + veilAlpha;
        lock (gate) if (cache.TryGetValue("dim:" + key, out var hit)) return hit;
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        var fmt = src.Format == PixelFormats.Pbgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
        fmt.CopyPixels(px, w * 4, 0);
        float keep = 1f - veilAlpha / 255f;
        // Lift crushed blacks slightly so panels don't go pure black
        const float lift = 8f;
        for (int i = 0; i < px.Length; i += 4)
        {
            px[i] = (byte)Math.Clamp(px[i] * keep + lift * 0.35f, 0, 255);       // B
            px[i + 1] = (byte)Math.Clamp(px[i + 1] * keep + lift * 0.45f, 0, 255); // G
            px[i + 2] = (byte)Math.Clamp(px[i + 2] * keep + lift * 0.3f, 0, 255);  // R
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        bmp.Freeze();
        lock (gate) cache["dim:" + key] = bmp;
        return bmp;
    }

    public static Color Average(string id)
    {
        var src = Bitmap(id);
        int w = src.PixelWidth, h = src.PixelHeight, step = 11;
        var px = new byte[w * h * 4]; src.CopyPixels(px, w * 4, 0);
        double r = 0, g = 0, b = 0; int n = 0;
        float keep = 1 - DimAmount / 255f;
        for (int i = 0; i < px.Length; i += 4 * step)
        {
            b += px[i] * keep; g += px[i + 1] * keep; r += px[i + 2] * keep; n++;
        }
        return Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }

    public static BitmapSource Bitmap(string id)
    {
        lock (gate) if (cache.TryGetValue(id, out var c)) return c;
        var item = Of(id) ?? All[0];
        BitmapSource? bmp = null;
        try
        {
            string pack = item.Detail
                ? $"pack://application:,,,/Assets/Textures/{item.Id}.jpg"
                : $"pack://application:,,,/Assets/Textures/Scenes/{item.Id}.jpg";
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(pack, UriKind.Absolute);
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.EndInit();
            bmp = bi.Format == PixelFormats.Pbgra32 ? bi : new FormatConvertedBitmap(bi, PixelFormats.Pbgra32, null, 0);
            bmp.Freeze();
        }
        catch { bmp = null; }
        bmp ??= Materials.Get(item.Detail ? item.Id : "forest");
        lock (gate) cache[id] = bmp;
        return bmp;
    }

    /// <summary>Thumbnail for the picker (stretched cover).</summary>
    public static ImageSource Thumb(string id)
    {
        var src = Bitmap(id);
        var bi = new TransformedBitmap(src, new ScaleTransform(Math.Min(1, 220.0 / src.PixelWidth), Math.Min(1, 124.0 / src.PixelHeight)));
        bi.Freeze();
        return bi;
    }
}
