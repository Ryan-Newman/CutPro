namespace CutPro;

/// <summary>Card Gallery rows for the 196-item free library, plus the built-in sounds.</summary>
static class EffectsGalleryItems
{
    static EffectsItem[]? all;

    public static EffectsItem[] All => all ??= Build();

    public static EffectsItem? Find(string id) =>
        All.FirstOrDefault(i => i.Id == id) ?? EffectsCatalog.Find(id);

    public static IEnumerable<EffectsItem> InPack(string packId) => All.Where(i => i.PackId == packId);

    public static string[] Subs(EffectsCat cat) =>
        All.Where(i => i.Cat == cat).Select(i => i.Sub).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();

    static EffectsItem[] Build()
    {
        var list = new List<EffectsItem>();
        foreach (var it in EffectLibrary.All)
            list.Add(Map(it));
        foreach (var sfx in EffectsCatalog.BuiltIn.Where(i => i.Cat == EffectsCat.Sfx))
            list.Add(sfx);
        return list.ToArray();
    }

    static EffectsItem Map(EffectDef it)
    {
        var cat = it.Category switch
        {
            "transition" => EffectsCat.Trans,
            "title" or "text-animation" or "caption-style" => EffectsCat.Titles,
            "sfx" => EffectsCat.Sfx,
            "effect" or "color-look" => EffectsCat.Looks,
            "overlay" or "sticker" => EffectsCat.Over,
            _ => EffectsCat.Looks,
        };
        var engine = it.Category switch
        {
            "transition" => EffectsEngine.Transition,
            "title" or "text-animation" or "caption-style" => EffectsEngine.Graphic,
            "sfx" => EffectsEngine.Sound,
            "color-look" => EffectsEngine.ColorLook,
            "overlay" or "sticker" => EffectsEngine.Overlay,
            _ => EffectsEngine.Look,
        };
        return new EffectsItem
        {
            Id = it.Id,
            Name = it.Name,
            Sub = string.IsNullOrWhiteSpace(it.Sub) ? it.Category : it.Sub,
            Cat = cat,
            Dur = it.DurationDefault ?? 0,
            PackId = it.PackId,
            Engine = engine,
            EngineId = string.IsNullOrWhiteSpace(it.Existing) ? it.Name : it.Existing,
            VerseRef = it.Category is "title" or "caption-style" ? "Mark 4:39" : null,
            HasSound = it.Tags.Any(t => t.Contains("sound", StringComparison.OrdinalIgnoreCase)),
        };
    }
}
