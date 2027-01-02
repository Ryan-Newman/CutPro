namespace CutPro;

public static class EffectsSelfCheck
{
    public static int Run(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        One("five gallery categories", EffectsCatalog.Categories.Length == 5);
        One("built-in catalog is not empty", EffectsCatalog.BuiltIn.Length >= 40, EffectsCatalog.BuiltIn.Length.ToString());
        One("every item is free-pack content", EffectsCatalog.BuiltIn.All(i => EffectsCatalog.StarterCatalog.Of(i.PackId) is { Tier: PackTier.Free }));
        One("no premium packs in the starter catalog", EffectsCatalog.StarterCatalog.Packs.All(p => p.Tier == PackTier.Free));
        One("sunday starter is built in", EffectsCatalog.StarterCatalog.Of("sunday-starter") is { Builtin: true });
        One("scripture pack is downloadable", EffectsCatalog.StarterCatalog.Of("scripture-essentials") is { Builtin: false, Url: not null });
        One("overlay pack exists", EffectsCatalog.StarterCatalog.Of("overlay-lights") is { Items: > 0 });
        One("sermon series pack exists", EffectsCatalog.StarterCatalog.Of("sermon-series-titles") is { Items: > 0 });
        One("search finds light leak", EffectsCatalog.Filter(EffectsCat.Trans, "All", "Light Leak").Any());
        One("search empty query for baptism water is empty", !EffectsCatalog.Filter(EffectsCat.Trans, "All", "baptism water").Any());
        One("legacy fx-1 still finds the old Cross Dissolve card", EffectsCatalog.Find("fx-1")?.Name == "Cross Dissolve");
        One("new library maps fx-1 to tr.dissolve", EffectLibrary.Find("fx-1")?.Id == "tr.dissolve");
        One("favorites filter", EffectsCatalog.Filter(EffectsCat.Fav, null, null, new[] { EffectsCatalog.BuiltIn[0].Id }).Count() == 1);
        One("accessible name includes free and type", EffectsCatalog.BuiltIn.First(i => i.Name == "Light Leak Gold").AccessibleName(true).Contains("free") && EffectsCatalog.BuiltIn.First(i => i.Name == "Light Leak Gold").AccessibleName(true).Contains("transition"));
        One("license allows monetized use and forbids resale", EffectsCatalog.StarterCatalog.Packs.All(p => p.License.MonetizedUse && !p.License.Resale && p.License.RedistributeInApp));
        One("catalog json round trip", PackCatalog.Parse(EffectsCatalog.StarterCatalog.ToJson()).Packs.Count == EffectsCatalog.StarterCatalog.Packs.Count);
        One("pack host uses the releases blob", PackHost.CatalogUrl.Contains("veditweb.blob.core.windows.net/releases/packs"));
        One("effects shortcut is not Ctrl+5", EffectsTokens.Keys[0].Windows == "Ctrl+Shift+5");
        One("reduce motion fallbacks exist", EffectsTokens.Motion.All(m => m.ReduceMotion.Length > 0));
        One("card gallery radii match B", EffectsTokens.ControlRadius == 8 && EffectsTokens.CardRadius == 12 && EffectsTokens.PanelRadius == 14);
        One("dark ring contrast ≥ 3", EffectsTokens.RingContrast(false) >= 3, EffectsTokens.RingContrast(false).ToString("0.00"));
        One("light ring contrast ≥ 3", EffectsTokens.RingContrast(true) >= 3, EffectsTokens.RingContrast(true).ToString("0.00"));
        foreach (bool light in new[] { false, true })
        foreach (var c in EffectsTokens.ContrastChecks(light))
            One($"{(light ? "light" : "dark")} {c.Name} ≥ 4.5", c.PassAa, $"{c.Ratio:0.00}:1");
        One("KJV mark 4:39 is in the scripture pack", EffectsCatalog.BuiltIn.Any(i => i.VerseRef == "Mark 4:39" && i.PackId == "scripture-essentials"));
        One("synth sfx only", EffectsCatalog.BuiltIn.Where(i => i.Cat == EffectsCat.Sfx).All(i => i.Source == "Synth"));
        return fail;
    }
}
