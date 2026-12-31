using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CutPro;

/// <summary>Persisted custom theme: mix chrome from existing material themes + per-panel surfaces (built-in or uploaded).</summary>
public sealed class CustomThemeState
{
    /// <summary>Play / pause / thumb / track art: classic | glass | stone | metal | nature.</summary>
    public string Chrome { get; set; } = "nature";
    public string Accent { get; set; } = "#3F5C24";
    public string Accent2 { get; set; } = "#8EAA4A";
    public byte Dim { get; set; } = 168;
    /// <summary>Region → surface id: scene:xyz, tex:moss, file:C:\..., or empty for solid accent wash.</summary>
    public Dictionary<string, string> Surfaces { get; set; } = new(NatureScenes.Defaults.ToDictionary(kv => kv.Key, kv => "scene:" + kv.Value));
}

/// <summary>Applies and edits the user-built Custom theme.</summary>
public static class CustomTheme
{
    public static readonly string[] ChromeKinds = ["classic", "glass", "stone", "metal", "nature"];
    public static readonly (string Key, string Label)[] Regions = NatureScenes.Regions;

    public static CustomThemeState State
    {
        get
        {
            var s = AppSettings.Current;
            s.CustomTheme ??= new CustomThemeState();
            s.CustomTheme.Surfaces ??= new Dictionary<string, string>(NatureScenes.Defaults.ToDictionary(kv => kv.Key, kv => "scene:" + kv.Value));
            if (string.IsNullOrWhiteSpace(s.CustomTheme.Accent)) s.CustomTheme.Accent = "#3F5C24";
            if (string.IsNullOrWhiteSpace(s.CustomTheme.Accent2)) s.CustomTheme.Accent2 = "#8EAA4A";
            return s.CustomTheme;
        }
    }

    public static void Save() => AppSettings.Save();

    public static string ChromeKind
    {
        get
        {
            string c = State.Chrome?.ToLowerInvariant() ?? "nature";
            return ChromeKinds.Contains(c) ? c : "nature";
        }
        set { State.Chrome = value; Save(); }
    }

    /// <summary>Pushes Custom theme colours + surfaces into resources (called from ThemeManager.Apply).</summary>
    public static void ApplyToResources(ResourceDictionary res)
    {
        var st = State;
        // Keep Nature's readability palette, then override accents + surfaces
        res["B.Accent"] = ThemeManager.MakeBrush(st.Accent);
        res["B.Accent2"] = ThemeManager.MakeBrush(st.Accent2);
        res["C.Accent"] = (Color)ColorConverter.ConvertFromString(st.Accent);
        res["C.Accent2"] = (Color)ColorConverter.ConvertFromString(st.Accent2);
        res["B.Heading"] = res["B.Accent2"];
        res["B.Timecode"] = res["B.Accent2"];
        foreach (var (key, _) in Regions)
        {
            string spec = st.Surfaces.GetValueOrDefault(key, "scene:misty_pines");
            res["B.Surf." + key] = SurfaceBrush(spec, st.Dim <= 0 ? (byte)168 : st.Dim, key);
        }
    }

    public static Brush SurfaceBrush(string spec, byte dim, string region)
    {
        if (string.IsNullOrWhiteSpace(spec)) return ThemeManager.MakeBrush("#1A2418");
        if (spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            string path = spec[5..];
            if (!File.Exists(path)) return ThemeManager.MakeBrush("#1A2418");
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.UriSource = new Uri(path); bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit();
                return NatureScenes.BrushFromSource(bi, dim, stretch: true);
            }
            catch { return ThemeManager.MakeBrush("#1A2418"); }
        }
        if (spec.StartsWith("scene:", StringComparison.OrdinalIgnoreCase))
            return NatureScenes.Brush(spec[6..], tiled: false, dim);
        if (spec.StartsWith("tex:", StringComparison.OrdinalIgnoreCase) || spec.StartsWith("img:", StringComparison.OrdinalIgnoreCase))
        {
            string name = spec[4..];
            if (NatureScenes.Of(name) != null) return NatureScenes.Brush(name, tiled: spec.StartsWith("tex:"), dim);
            return Materials.Brush(spec);
        }
        if (NatureScenes.Of(spec) != null) return NatureScenes.Brush(spec, tiled: false, dim);
        return ThemeManager.MakeBrush(spec);
    }

    public static string? PickImageFile(Window owner)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose a background image",
            Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All files|*.*",
        };
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    /// <summary>Copies an uploaded image into %LOCALAPPDATA%\CutPro\CustomTheme and returns a file: spec.</summary>
    public static string ImportImage(string sourcePath)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CutPro", "CustomTheme");
        Directory.CreateDirectory(dir);
        string dest = Path.Combine(dir, Guid.NewGuid().ToString("N")[..10] + Path.GetExtension(sourcePath));
        File.Copy(sourcePath, dest, true);
        return "file:" + dest;
    }
}
