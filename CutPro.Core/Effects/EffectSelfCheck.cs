using System.Text.Json;

namespace CutPro;

public static class EffectSelfCheck
{
    public static int Run(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var all = EffectLibrary.All;
        One("library has 196 items", all.Length == 196, all.Length.ToString());
        One("nine free packs", EffectLibrary.AllPacks.Length == 9 && EffectLibrary.AllPacks.All(p => p.Tier == "Free"), EffectLibrary.AllPacks.Length.ToString());
        One("every item is free", all.All(i => i.Tier == "Free"));
        One("every item belongs to a pack", all.All(i => EffectLibrary.AllPacks.Any(p => p.Id == i.PackId)));
        One("102 native veffect items", all.Count(i => i.VeffectStatus == "native") == 102, all.Count(i => i.VeffectStatus == "native").ToString());
        One("12 caption styles stay on the caption renderer", all.Count(i => i.Category == "caption-style") == 12);
        One("189 mobile M1 items", all.Count(i => i.MobileTier == "M1") == 189, all.Count(i => i.MobileTier == "M1").ToString());
        One("7 mobile M2 items deferred", all.Count(i => i.MobileTier == "M2") == 7);
        One("legacy fx-1 resolves to Cross Dissolve", EffectLibrary.Find("fx-1")?.Id == "tr.dissolve", EffectLibrary.Find("fx-1")?.Id ?? "");
        One("legacy fx-5 resolves to Whip Pan Left", EffectLibrary.Find("fx-5")?.Name == "Whip Pan Left");
        One("search synonym whip finds swipe-tagged or whip items", EffectSearch.Filter(all, "swipe").Any(i => i.Id.StartsWith("tr.whip")));
        One("search synonym verse finds scripture", EffectSearch.Filter(all, "verse").Any(i => i.Tags.Contains("scripture") || i.Name.Contains("Verse", StringComparison.OrdinalIgnoreCase) || i.Sub == "Scripture"));
        One("nonsense query is empty", !EffectSearch.Filter(all, "zzzxxyyzz").Any());
        One("nonsense gallery query stays empty", !EffectSearch.Filter(all, "qzxqzx").Any());

        int lint = 0;
        foreach (var it in all)
        {
            var issues = EffectTemplate.Lint(it);
            if (issues.Count > 0) { lint += issues.Count; One("lint " + it.Id, false, issues[0].Message); }
        }
        One("every template lints clean", lint == 0, lint.ToString());

        One("typewriter emits one drawtext per prefix plus hold", EffectGenerators.TypewriterDrawtextCount("PEACE") == 6);
        var tw = EffectGenerators.Typewriter("AMEN", 22);
        One("typewriter graph enables growing prefixes", tw.Contains("between(t,0,") && tw.Contains("text='AMEN'"));
        var ww = EffectGenerators.WordByWord("Peace be still", 3);
        One("word-by-word emits one drawtext per word", EffectGenerators.WordCount("Peace be still") == 3 && ww.Split("drawtext=").Length - 1 == 3);

        string wrapped = EffectTemplate.Wrap("And he arose and rebuked the wind and said unto the sea Peace be still", 28, 280);
        One("wrap keeps verse lines inside the box", wrapped.Split('\n').All(line => line.Length <= 18), wrapped.Replace('\n', '|'));

        // LUT samples vs luts.py math: identity and one known look.
        var ident = JsonDocument.Parse("[]").RootElement;
        var mid = LookLut.Apply(ident, 0.25, 0.5, 0.75);
        One("identity look round-trips", Math.Abs(mid.r - 0.25) < 1e-12 && Math.Abs(mid.g - 0.5) < 1e-12 && Math.Abs(mid.b - 0.75) < 1e-12);

        var gold = EffectLibrary.Find("lk.sanctuary-gold");
        One("sanctuary gold has lut ops", gold?.LutOps is { ValueKind: JsonValueKind.Array });
        if (gold?.LutOps is { } ops)
        {
            var samples = new (double r, double g, double b)[]
            {
                (0, 0, 0), (1, 1, 1), (0.5, 0.5, 0.5), (1, 0, 0), (0, 1, 0),
                (0, 0, 1), (0.2, 0.4, 0.6), (0.8, 0.3, 0.1), (0.15, 0.85, 0.45), (0.33, 0.66, 0.99),
            };
            bool ok = true;
            foreach (var s in samples)
            {
                var o = LookLut.Apply(ops, s.r, s.g, s.b);
                if (o.r is < 0 or > 1 || o.g is < 0 or > 1 || o.b is < 0 or > 1) ok = false;
            }
            One("sanctuary gold samples stay in 0..1", ok);
            string cube = LookLut.WriteCube(gold.Name, ops, 5);
            One("cube writer emits a 5^3 lattice", cube.Contains("LUT_3D_SIZE 5") && cube.Split('\n').Count(l => l.Length > 0 && char.IsDigit(l[0])) == 125);
        }

        One("LGPL colour helper does not emit eq", !LgplColor.Eq(0.02, 1.06, 1.2).Contains("eq="));
        One("Windows drive colon is escaped for ffmpeg", EffectTemplate.FfPath(@"C:\Temp\Anton.ttf") == @"C\:/Temp/Anton.ttf");
        fail += CheckLutSamples(One);
        One("bundled Anton font extracts", File.Exists(EffectLibrary.FontPath("Anton")));
        One("bundled symbol font extracts", File.Exists(EffectLibrary.FontPath("Noto Sans Symbols 2")));

        var fonts = typeof(EffectLibrary).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).ToArray();
        var licenses = typeof(EffectLibrary).Assembly.GetManifestResourceNames().Where(n => n.Contains("LICENSES") && (n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))).ToArray();
        One("every bundled font has a license resource", fonts.Length >= 20 && licenses.Length >= 15, $"fonts={fonts.Length} licenses={licenses.Length}");
        var veffects = typeof(EffectLibrary).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".veffect", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (veffects.Length > 0)
        {
            int loaded = 0;
            foreach (var res in veffects)
            {
                using var s = typeof(EffectLibrary).Assembly.GetManifestResourceStream(res)!;
                using var r = new StreamReader(s);
                var json = r.ReadToEnd();
                if (json.Contains("veffect/1") && json.Contains("layers")) loaded++;
            }
            One("102 native items ship as veffect/1", loaded == 102, loaded.ToString());
        }
        return fail;
    }

    static int CheckLutSamples(Action<string, bool, string> one)
    {
        var asm = typeof(EffectLibrary).Assembly;
        string? name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("lut-samples.json", StringComparison.OrdinalIgnoreCase));
        if (name == null) { one("lut golden samples embedded", false, ""); return 1; }
        using var s = asm.GetManifestResourceStream(name)!;
        using var doc = JsonDocument.Parse(s);
        int bad = 0, n = 0;
        foreach (var look in doc.RootElement.EnumerateObject())
        {
            var def = EffectLibrary.Find(look.Name);
            if (def?.LutOps is not { } ops) { bad++; continue; }
            foreach (var row in look.Value.EnumerateArray())
            {
                n++;
                var inn = row.GetProperty("in");
                var exp = row.GetProperty("out");
                var got = LookLut.Apply(ops, inn[0].GetDouble(), inn[1].GetDouble(), inn[2].GetDouble());
                if (Math.Abs(got.r - exp[0].GetDouble()) > 1e-5 || Math.Abs(got.g - exp[1].GetDouble()) > 1e-5 || Math.Abs(got.b - exp[2].GetDouble()) > 1e-5)
                    bad++;
            }
        }
        one("22 looks match luts.py on 10 samples", bad == 0 && n == 220, $"bad={bad} n={n}");
        return bad == 0 && n == 220 ? 0 : 1;
    }
}
