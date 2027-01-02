namespace CutPro;

/// <summary>My V-Effects presets saved from Studio. Card Gallery reads this folder.</summary>
public static class VEffectPresets
{
    public static string Folder => Path.Combine(AppPaths.Roaming, "MyVEffects");

    public static string Save(VEffectDoc doc, string? name = null)
    {
        Directory.CreateDirectory(Folder);
        if (!string.IsNullOrWhiteSpace(name)) doc.Name = name;
        if (string.IsNullOrWhiteSpace(doc.Id) || doc.Id == "untitled")
            doc.Id = Slug(doc.Name);
        string path = Path.Combine(Folder, doc.Id + ".veffect");
        VEffectIo.Save(doc, path);
        return path;
    }

    public static IReadOnlyList<(string Path, VEffectDoc Doc)> List()
    {
        if (!Directory.Exists(Folder)) return [];
        var list = new List<(string, VEffectDoc)>();
        foreach (var path in Directory.GetFiles(Folder, "*.veffect").OrderBy(p => p))
        {
            try { list.Add((path, VEffectIo.Load(path))); }
            catch { }
        }
        return list;
    }

    public static EffectsItem ToGalleryItem(VEffectDoc doc) => new()
    {
        Id = "veffect-" + doc.Id,
        Name = doc.Name,
        Sub = "My V-Effects · " + doc.Canvas.Duration.ToString("0.0") + " s",
        Cat = EffectsCat.Titles,
        Art = "title",
        Dur = doc.Canvas.Duration,
        PackId = "my-veffects",
        Engine = EffectsEngine.Graphic,
        EngineId = doc.Id,
        Source = "V-Effects",
    };

    static string Slug(string name)
    {
        var chars = name.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        string s = new string(chars).Trim('-');
        while (s.Contains("--", StringComparison.Ordinal)) s = s.Replace("--", "-", StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(s) ? "preset" : s;
    }
}
