using System.Text.Json;

namespace CutPro.Desktop;

sealed class DesktopRecent
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public double Duration { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string? ThumbnailPath { get; set; }
    public DateTime OpenedUtc { get; set; }
}

/// <summary>Recently imported videos. Sample projects are never stored here.</summary>
static class DesktopRecents
{
    static string FilePath => System.IO.Path.Combine(CutPro.AppPaths.Local, "desktop-recents.json");

    public static List<DesktopRecent> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            var items = JsonSerializer.Deserialize<List<DesktopRecent>>(File.ReadAllText(FilePath)) ?? [];
            return items.Where(i => !string.IsNullOrWhiteSpace(i.Path) && File.Exists(i.Path)).Take(12).ToList();
        }
        catch { return []; }
    }

    public static void Remember(DesktopMediaInfo media)
    {
        try
        {
            CutPro.AppPaths.EnsureCreated();
            var items = Load();
            items.RemoveAll(i => string.Equals(i.Path, media.Path, StringComparison.Ordinal));
            items.Insert(0, new DesktopRecent
            {
                Path = media.Path,
                Name = media.Name,
                Duration = media.Duration,
                Width = media.Width,
                Height = media.Height,
                ThumbnailPath = media.ThumbnailPath,
                OpenedUtc = DateTime.UtcNow,
            });
            if (items.Count > 12) items.RemoveRange(12, items.Count - 12);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static string Meta(DesktopRecent item)
    {
        int total = Math.Max(0, (int)Math.Round(item.Duration));
        string dur = $"{total / 60}:{total % 60:00}";
        string size = item.Width > 0 && item.Height > 0 ? $"{item.Width}×{item.Height}" : "";
        string when = item.OpenedUtc == default ? "" : item.OpenedUtc.ToLocalTime().ToString("MMM d");
        return string.Join(" · ", new[] { dur, size, when }.Where(s => s.Length > 0));
    }
}
