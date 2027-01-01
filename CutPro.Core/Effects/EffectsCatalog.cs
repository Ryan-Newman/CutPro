namespace CutPro;

public enum EffectsCat { Trans, Titles, Sfx, Looks, Over, Packs, Fav }

public enum EffectsEngine { Transition, Graphic, Sound, Look, ColorLook, Overlay }

public enum OverlayKind { LightLeak, Bokeh, Particles, Dust, Frame, Heart, Cross, Haze, Flare }

/// <summary>One Card Gallery item. Engine ids point at existing Library / transition / graphic / look / SFX engines.</summary>
public sealed class EffectsItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Sub { get; set; } = "";
    public EffectsCat Cat { get; set; }
    public string Art { get; set; } = "dissolve";
    public int Scene { get; set; }
    public double Dur { get; set; }
    public bool HasSound { get; set; }
    public bool Favorite { get; set; }
    public string Source { get; set; } = "Synth";
    public string PackId { get; set; } = "sunday-starter";
    public EffectsEngine Engine { get; set; }
    public string EngineId { get; set; } = "";
    public string? EngineIdB { get; set; }
    public OverlayKind Overlay { get; set; }
    public string? VerseRef { get; set; }
    public PackLicense License { get; set; } = new();

    public bool Matches(string q)
    {
        if (string.IsNullOrWhiteSpace(q)) return true;
        q = q.Trim();
        return Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || Sub.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || EngineId.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || (VerseRef?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false);
    }

    public string AccessibleName(bool installed)
    {
        string type = Cat switch
        {
            EffectsCat.Trans => "transition",
            EffectsCat.Titles => "title",
            EffectsCat.Sfx => "sound",
            EffectsCat.Looks => "look",
            EffectsCat.Over => "overlay",
            _ => "item",
        };
        var bits = new List<string> { Name, type };
        if (Dur > 0) bits.Add(Dur.ToString("0.0") + " seconds");
        if (HasSound) bits.Add("with sound");
        bits.Add("free");
        bits.Add(installed ? "installed" : "needs download");
        return string.Join(", ", bits);
    }
}

public sealed class EffectsCategory
{
    public EffectsCat Id { get; init; }
    public string Label { get; init; } = "";
    public string Short { get; init; } = "";
    public string Icon { get; init; } = "";
    public string[] Subs { get; init; } = [];
}

/// <summary>Built-in Card Gallery catalog: five categories, free starter packs, search.</summary>
public static class EffectsCatalog
{
    public static readonly EffectsCategory[] Categories =
    [
        new() { Id = EffectsCat.Trans, Label = "Transitions", Short = "Transitions", Icon = "bolt", Subs = ["Classic", "Light & film", "Gospel", "Zoom & spin", "Push & slide"] },
        new() { Id = EffectsCat.Titles, Label = "Titles and lower thirds", Short = "Titles", Icon = "text", Subs = ["Scripture", "Lower thirds", "Sermon series", "Titles", "Calls to action"] },
        new() { Id = EffectsCat.Sfx, Label = "Sound effects", Short = "Sounds", Icon = "speaker", Subs = ["Whooshes", "Hits", "Foley", "Tones", "Worship"] },
        new() { Id = EffectsCat.Looks, Label = "Effects and looks", Short = "Looks", Icon = "sliders", Subs = ["Color looks", "Look effects", "LUTs"] },
        new() { Id = EffectsCat.Over, Label = "Overlays", Short = "Overlays", Icon = "layers", Subs = ["Light", "Film", "Frames", "Stickers", "Particles"] },
    ];

    public static EffectsCategory Of(EffectsCat cat) => Categories.First(c => c.Id == cat);

    public static readonly PackCatalog StarterCatalog = BuildCatalog();
    public static readonly EffectsItem[] BuiltIn = BuildItems();

    public static IEnumerable<EffectsItem> InPack(string packId) => BuiltIn.Where(i => i.PackId == packId);

    public static IEnumerable<EffectsItem> Filter(EffectsCat cat, string? sub, string? query, IReadOnlyCollection<string>? favs = null, IReadOnlyCollection<string>? recents = null)
    {
        IEnumerable<EffectsItem> q = BuiltIn;
        if (cat == EffectsCat.Fav) q = q.Where(i => favs != null && favs.Contains(i.Id));
        else if (cat != EffectsCat.Packs) q = q.Where(i => i.Cat == cat);
        if (!string.IsNullOrWhiteSpace(sub) && sub != "All") q = q.Where(i => i.Sub == sub);
        if (!string.IsNullOrWhiteSpace(query)) q = q.Where(i => i.Matches(query));
        if (recents is { Count: > 0 } && string.IsNullOrWhiteSpace(query) && cat != EffectsCat.Fav)
        {
            var recent = recents.Select(id => BuiltIn.FirstOrDefault(i => i.Id == id)).Where(i => i != null).Cast<EffectsItem>();
            q = recent.Concat(q).DistinctBy(i => i.Id);
        }
        return q;
    }

    public static EffectsItem? Find(string id) => BuiltIn.FirstOrDefault(i => i.Id == id);

    static PackCatalog BuildCatalog()
    {
        var license = new PackLicense();
        PackManifest Pack(string id, string name, string blurb, string hero, bool builtin, params string[] cats) => new()
        {
            Id = id, Name = name, Tier = PackTier.Free, Creator = "V-Edit Studio",
            Blurb = blurb, HeroArt = hero, Builtin = builtin, License = license,
            Categories = cats.ToList(), Rating = "Free",
            Url = builtin ? null : PackHost.PackUrl(id, "1"),
        };
        return new PackCatalog
        {
            Packs =
            [
                Pack("sunday-starter", "Sunday Starter", "Every built-in transition, title and sound, plus scripture lower thirds", "series", true, "Ministry", "Transitions", "Sound"),
                Pack("scripture-essentials", "Scripture Essentials", "Verse lower thirds, full-screen verses and page turns in KJV", "verseFull", false, "Ministry"),
                Pack("sermon-series-titles", "Sermon Series Titles", "Series title, point titles, bumper and end card that match", "series", false, "Ministry"),
                Pack("overlay-lights", "Overlay Lights", "Procedural light leaks, bokeh, particles, frames and stickers", "leakOv", false, "Overlays"),
                Pack("sanctuary-synth", "Sanctuary Synth FX", "Synthesized whooshes, pads, choir-like tones and page turns", "wave", false, "Sound"),
            ],
        };
    }

    static EffectsItem[] BuildItems()
    {
        var list = new List<EffectsItem>();
        int n = 0;
        EffectsItem Add(EffectsCat cat, string name, string sub, string art, EffectsEngine engine, string engineId, string pack, double dur = 0, bool sound = false, OverlayKind over = OverlayKind.LightLeak, string? verse = null)
        {
            var it = new EffectsItem
            {
                Id = "fx-" + (++n), Name = name, Sub = sub, Cat = cat, Art = art, Scene = n % 6,
                Dur = dur, HasSound = sound, Engine = engine, EngineId = engineId, PackId = pack,
                Overlay = over, VerseRef = verse, Source = "Synth",
            };
            list.Add(it);
            return it;
        }

        // Transitions — named cards over existing engines
        Add(EffectsCat.Trans, "Cross Dissolve", "Classic", "dissolve", EffectsEngine.Transition, "Cross Dissolve", "sunday-starter", 1.0);
        Add(EffectsCat.Trans, "Light Leak Gold", "Light & film", "leak", EffectsEngine.Transition, "Light Leak", "sunday-starter", 1.2, true);
        Add(EffectsCat.Trans, "Bible Page Turn", "Gospel", "page", EffectsEngine.Transition, "Bible Page Turn", "sunday-starter", 1.5, true);
        Add(EffectsCat.Trans, "Zoom Punch", "Zoom & spin", "zoom", EffectsEngine.Transition, "Zoom Punch", "sunday-starter", 0.5, true);
        Add(EffectsCat.Trans, "Whip Pan Left", "Push & slide", "push", EffectsEngine.Transition, "Push Left", "sunday-starter", 0.4, true);
        Add(EffectsCat.Trans, "Film Burn Sparkle", "Light & film", "burn", EffectsEngine.Transition, "Film Burn", "sunday-starter", 1.0, true);
        Add(EffectsCat.Trans, "Dip to Black", "Classic", "dip", EffectsEngine.Transition, "Dip to Black", "sunday-starter", 1.0);
        Add(EffectsCat.Trans, "Dip to White", "Classic", "dip", EffectsEngine.Transition, "Dip to White", "sunday-starter", 0.6, true);
        Add(EffectsCat.Trans, "Push Right", "Push & slide", "push", EffectsEngine.Transition, "Push Right", "sunday-starter", 0.4, true);
        Add(EffectsCat.Trans, "Slide Left", "Push & slide", "push", EffectsEngine.Transition, "Slide Left", "sunday-starter", 0.4, true);
        Add(EffectsCat.Trans, "Clock Wipe", "Classic", "dissolve", EffectsEngine.Transition, "Clock Wipe", "sunday-starter", 1.0, true);
        Add(EffectsCat.Trans, "Page Peel", "Light & film", "page", EffectsEngine.Transition, "Page Peel", "sunday-starter", 0.9, true);
        Add(EffectsCat.Trans, "Film Dissolve", "Light & film", "dissolve", EffectsEngine.Transition, "Film Dissolve", "sunday-starter", 0.8, true);
        Add(EffectsCat.Trans, "Cross Zoom", "Zoom & spin", "zoom", EffectsEngine.Transition, "Cross Zoom", "sunday-starter", 0.7, true);
        Add(EffectsCat.Trans, "Spin In", "Zoom & spin", "zoom", EffectsEngine.Transition, "Spin In", "sunday-starter", 0.4, true);
        Add(EffectsCat.Trans, "Shake Cut", "Zoom & spin", "zoom", EffectsEngine.Transition, "Shake Cut", "sunday-starter", 0.35, true);
        Add(EffectsCat.Trans, "Heart Iris", "Gospel", "cross", EffectsEngine.Transition, "Heart Iris", "sunday-starter", 0.8, true);
        Add(EffectsCat.Trans, "Star Iris", "Classic", "cross", EffectsEngine.Transition, "Star Iris", "sunday-starter", 0.7, true);

        // Titles
        Add(EffectsCat.Titles, "Scripture lower third", "Scripture", "scripture", EffectsEngine.Graphic, "Verse lower third", "sunday-starter", verse: "Psalm 23:1");
        Add(EffectsCat.Titles, "Name and role, bar", "Lower thirds", "name", EffectsEngine.Graphic, "Lower third — bar", "sunday-starter");
        Add(EffectsCat.Titles, "Name, pill", "Lower thirds", "pill", EffectsEngine.Graphic, "Lower third — pill", "sunday-starter");
        Add(EffectsCat.Titles, "Quote card", "Titles", "quote", EffectsEngine.Graphic, "Type-on quote", "sunday-starter");
        Add(EffectsCat.Titles, "Location tag", "Lower thirds", "loc", EffectsEngine.Graphic, "Lower third — bar", "sunday-starter");
        Add(EffectsCat.Titles, "Scripture lower third — gold", "Scripture", "scripture", EffectsEngine.Graphic, "Verse lower third — gold", "sunday-starter", verse: "Philippians 4:13");
        Add(EffectsCat.Titles, "Scripture card", "Scripture", "verseFull", EffectsEngine.Graphic, "Scripture card", "sunday-starter", verse: "John 3:16");
        Add(EffectsCat.Titles, "Neon verse", "Scripture", "verseFull", EffectsEngine.Graphic, "Neon verse", "sunday-starter");
        Add(EffectsCat.Titles, "Series title", "Sermon series", "series", EffectsEngine.Graphic, "Series title", "sermon-series-titles");
        Add(EffectsCat.Titles, "Point title", "Sermon series", "point", EffectsEngine.Graphic, "Point title", "sermon-series-titles");
        Add(EffectsCat.Titles, "Series bumper", "Sermon series", "series", EffectsEngine.Graphic, "Series bumper", "sermon-series-titles");
        Add(EffectsCat.Titles, "Series end card", "Calls to action", "cta", EffectsEngine.Graphic, "Series end card", "sermon-series-titles");
        Add(EffectsCat.Titles, "Verse card, linen", "Scripture", "quote", EffectsEngine.Graphic, "Verse card, linen", "scripture-essentials", verse: "Psalm 46:10");
        Add(EffectsCat.Titles, "Verse card, storm", "Scripture", "quote", EffectsEngine.Graphic, "Verse card, storm", "scripture-essentials", verse: "Mark 4:39");
        Add(EffectsCat.Titles, "Scripture full screen", "Scripture", "verseFull", EffectsEngine.Graphic, "Scripture full screen", "scripture-essentials", verse: "Mark 4:39");
        Add(EffectsCat.Titles, "Reference bug", "Scripture", "pill", EffectsEngine.Graphic, "Reference bug", "scripture-essentials", verse: "Mark 4:39");
        Add(EffectsCat.Titles, "John 3:16 lower third", "Scripture", "scripture", EffectsEngine.Graphic, "Verse lower third", "scripture-essentials", verse: "John 3:16");
        Add(EffectsCat.Titles, "Isaiah 40:31 lower third", "Scripture", "scripture", EffectsEngine.Graphic, "Verse lower third", "scripture-essentials", verse: "Isaiah 40:31");

        // Sounds — synthesized only
        Add(EffectsCat.Sfx, "Air whoosh", "Whooshes", "wave", EffectsEngine.Sound, "WhooshAir", "sunday-starter", 0.5, true);
        Add(EffectsCat.Sfx, "Paper turn", "Foley", "wave", EffectsEngine.Sound, "Paper", "sunday-starter", 0.8, true);
        Add(EffectsCat.Sfx, "Chime", "Tones", "wave", EffectsEngine.Sound, "Chime", "sunday-starter", 1.0, true);
        Add(EffectsCat.Sfx, "Riser", "Risers", "wave", EffectsEngine.Sound, "Riser", "sunday-starter", 1.5, true);
        Add(EffectsCat.Sfx, "Sub drop", "Hits", "wave", EffectsEngine.Sound, "SubDrop", "sunday-starter", 1.0, true);
        Add(EffectsCat.Sfx, "Soft pad", "Tones", "wave", EffectsEngine.Sound, "SoftPad", "sunday-starter", 1.5, true);
        Add(EffectsCat.Sfx, "Whoosh", "Whooshes", "wave", EffectsEngine.Sound, "Whoosh", "sunday-starter", 0.5, true);
        Add(EffectsCat.Sfx, "Hit", "Hits", "wave", EffectsEngine.Sound, "Hit", "sunday-starter", 0.25, true);
        Add(EffectsCat.Sfx, "Punch", "Hits", "wave", EffectsEngine.Sound, "Punch", "sunday-starter", 0.25, true);
        Add(EffectsCat.Sfx, "Choir", "Worship", "wave", EffectsEngine.Sound, "Choir", "sunday-starter", 1.5, true);
        Add(EffectsCat.Sfx, "Sparkle", "Tones", "wave", EffectsEngine.Sound, "Sparkle", "sunday-starter", 0.8, true);
        Add(EffectsCat.Sfx, "Click", "Foley", "wave", EffectsEngine.Sound, "Click", "sunday-starter", 0.15, true);
        Add(EffectsCat.Sfx, "Sanctuary whoosh", "Whooshes", "wave", EffectsEngine.Sound, "WhooshAir", "sanctuary-synth", 1.0, true);
        Add(EffectsCat.Sfx, "Sanctuary pad", "Worship", "wave", EffectsEngine.Sound, "SoftPad", "sanctuary-synth", 2.0, true);
        Add(EffectsCat.Sfx, "Sanctuary choir", "Worship", "wave", EffectsEngine.Sound, "Choir", "sanctuary-synth", 2.5, true);
        Add(EffectsCat.Sfx, "Sanctuary page", "Foley", "wave", EffectsEngine.Sound, "Paper", "sanctuary-synth", 1.0, true);

        // Looks
        Add(EffectsCat.Looks, "Golden Hour", "Color looks", "look", EffectsEngine.ColorLook, "Golden Hour", "sunday-starter");
        Add(EffectsCat.Looks, "Warm Film", "Color looks", "look", EffectsEngine.ColorLook, "Warm Film", "sunday-starter");
        Add(EffectsCat.Looks, "Matte Cinema", "Color looks", "look", EffectsEngine.ColorLook, "Matte Cinema", "sunday-starter");
        Add(EffectsCat.Looks, "Teal and Orange", "Color looks", "look", EffectsEngine.ColorLook, "Teal & Orange", "sunday-starter");
        Add(EffectsCat.Looks, "Black and White", "Color looks", "bw", EffectsEngine.ColorLook, "Black & White", "sunday-starter");
        Add(EffectsCat.Looks, "Soft glow", "Look effects", "glow", EffectsEngine.Look, "Soft glow", "sunday-starter");
        Add(EffectsCat.Looks, "Film grain", "Look effects", "grain", EffectsEngine.Look, "Film grain", "sunday-starter");
        Add(EffectsCat.Looks, "Glow", "Look effects", "glow", EffectsEngine.Look, "Glow", "sunday-starter");
        Add(EffectsCat.Looks, "VHS", "Look effects", "grain", EffectsEngine.Look, "VHS", "sunday-starter");
        Add(EffectsCat.Looks, "Cool Night", "Color looks", "look", EffectsEngine.ColorLook, "Cool Night", "sunday-starter");

        // Overlays — procedural, owned
        Add(EffectsCat.Over, "Light leak, warm", "Light", "leakOv", EffectsEngine.Overlay, "LightLeakWarm", "overlay-lights", 3, over: OverlayKind.LightLeak);
        Add(EffectsCat.Over, "Dust and scratches", "Film", "dust", EffectsEngine.Overlay, "Dust", "overlay-lights", 3, over: OverlayKind.Dust);
        Add(EffectsCat.Over, "Bokeh, gold", "Light", "bokeh", EffectsEngine.Overlay, "BokehGold", "overlay-lights", 3, over: OverlayKind.Bokeh);
        Add(EffectsCat.Over, "Gold frame", "Frames", "frame", EffectsEngine.Overlay, "GoldFrame", "overlay-lights", 4, over: OverlayKind.Frame);
        Add(EffectsCat.Over, "Heart sticker", "Stickers", "heart", EffectsEngine.Overlay, "Heart", "overlay-lights", 3, over: OverlayKind.Heart);
        Add(EffectsCat.Over, "Cross sticker", "Stickers", "crossS", EffectsEngine.Overlay, "Cross", "overlay-lights", 3, over: OverlayKind.Cross);
        Add(EffectsCat.Over, "Soft particles", "Particles", "doves", EffectsEngine.Overlay, "Particles", "overlay-lights", 3, over: OverlayKind.Particles);
        Add(EffectsCat.Over, "Stage haze", "Light", "haze", EffectsEngine.Overlay, "Haze", "overlay-lights", 3, over: OverlayKind.Haze);
        Add(EffectsCat.Over, "Lens flare, soft", "Light", "flare", EffectsEngine.Overlay, "Flare", "overlay-lights", 3, over: OverlayKind.Flare);
        Add(EffectsCat.Over, "Light leak, gold", "Light", "leakOv", EffectsEngine.Overlay, "LightLeakGold", "sunday-starter", 3, over: OverlayKind.LightLeak);

        foreach (var pack in StarterCatalog.Packs)
        {
            if (!pack.Builtin && pack.SizeBytes <= 0) pack.SizeBytes = 1_200_000;
            pack.ItemIds = list.Where(i => i.PackId == pack.Id).Select(i => i.Id).ToList();
            pack.Items = pack.ItemIds.Count;
        }
        StarterCatalog.Packs[0].Items = list.Count(i => i.PackId == "sunday-starter");
        return list.ToArray();
    }
}
