using System.Text.Json;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Favorites and recents for the Card Gallery. Old fx-N ids resolve through the library map.</summary>
static class EffectsFavorites
{
    static string FilePath => Path.Combine(AppPaths.Roaming, "effects-gallery.json");

    public static HashSet<string> LoadFavs()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in Read().Favorites)
        {
            var resolved = EffectLibrary.ResolveId(id);
            if (EffectLibrary.Find(resolved) != null) set.Add(resolved);
        }
        return set;
    }

    public static List<string> LoadRecents() =>
        Read().Recents.Select(EffectLibrary.ResolveId).Where(id => EffectLibrary.Find(id) != null).Distinct().Take(12).ToList();

    public static void Save(IEnumerable<string> favs, IEnumerable<string> recents)
    {
        try
        {
            AppPaths.EnsureCreated();
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Store
            {
                Favorites = favs.OrderBy(x => x).ToList(),
                Recents = recents.Take(12).ToList(),
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    static Store Read()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Store>(File.ReadAllText(FilePath)) ?? new Store();
        }
        catch { }
        return new Store();
    }

    sealed class Store
    {
        public List<string> Favorites { get; set; } = new();
        public List<string> Recents { get; set; } = new();
    }
}
