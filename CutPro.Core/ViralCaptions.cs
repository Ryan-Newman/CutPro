using System.Text.RegularExpressions;

namespace CutPro;

/// <summary>One caption word with timeline seconds.</summary>
public sealed class CaptionWord
{
    public string W { get; set; } = "";
    public double A { get; set; }
    public double B { get; set; }
}

/// <summary>A viral caption look: karaoke highlight, word pop, keyword colour, auto emoji.</summary>
public sealed record CaptionPreset(
    string Id, string Name, string ActiveFill, string KeywordFill, string RestFill,
    bool Karaoke, bool Pop, bool KeywordColor, bool Emoji, double PopScale);

/// <summary>Viral caption presets and the keyword → emoji / colour map. Preview and export share this table.</summary>
public static class ViralCaptions
{
    public static readonly CaptionPreset[] Presets =
    {
        new("karaoke-gold", "Karaoke gold", "#FFF0D05A", "#FFF0D05A", "#FFFFFFFF", true, false, false, false, 1),
        new("karaoke-pop", "Karaoke pop", "#FFF0D05A", "#FFFFD84A", "#FFFFFFFF", true, true, false, false, 1.18),
        new("keyword-punch", "Keyword punch", "#FFFFFFFF", "#FFF0D05A", "#FFFFFFFF", false, false, true, true, 1),
        new("karaoke-box", "Karaoke box", "#FF1A1408", "#FFF0D05A", "#FFFFFFFF", true, false, true, false, 1),
        new("bounce", "Word bounce", "#FFFFD84A", "#FFF0D05A", "#FFFFFFFF", true, true, true, true, 1.22),
        new("outline-viral", "Outline viral", "#FFFFE08A", "#FFF0D05A", "#FFFFFFFF", true, true, true, true, 1.12),
    };

    public static readonly (string key, string emoji)[] EmojiMap =
    {
        ("love", "❤️"), ("heart", "❤️"), ("fire", "🔥"), ("hot", "🔥"), ("pray", "🙏"), ("prayer", "🙏"),
        ("god", "✨"), ("jesus", "✨"), ("amen", "🙌"), ("laugh", "😂"), ("lol", "😂"), ("money", "💰"),
        ("win", "🏆"), ("stop", "✋"), ("wow", "😮"), ("secret", "🤫"), ("wait", "⏳"), ("look", "👀"),
        ("listen", "👂"), ("time", "⏰"), ("dead", "💀"), ("cry", "😢"), ("happy", "😊"), ("yes", "✅"),
        ("no", "❌"), ("why", "❓"), ("how", "❓"),
    };

    static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "love", "heart", "fire", "pray", "prayer", "god", "jesus", "amen", "grace", "hope", "faith",
        "never", "always", "secret", "truth", "free", "now", "you", "why", "how", "stop", "listen",
        "remember", "win", "money", "wow",
    };

    public static CaptionPreset? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Presets.FirstOrDefault(p => p.Id == id);

    public static bool Active(string? preset, IReadOnlyList<CaptionWord>? words) =>
        Find(preset) != null && words is { Count: > 0 };

    public static string Bare(string w) => Regex.Replace(w ?? "", @"[^\p{L}\p{N}']+", "").ToLowerInvariant();

    public static bool IsKeyword(string w) => Keywords.Contains(Bare(w));

    public static string? EmojiFor(string w)
    {
        var b = Bare(w);
        foreach (var (key, emoji) in EmojiMap)
            if (b == key) return emoji;
        return null;
    }

    /// <summary>Emoji to append to a caption line from its keywords (at most two, unique).</summary>
    public static string EmojisForLine(string text)
    {
        var seen = new HashSet<string>();
        var list = new List<string>();
        foreach (var raw in Regex.Split(text ?? "", @"\s+"))
        {
            var e = EmojiFor(raw);
            if (e == null || !seen.Add(e)) continue;
            list.Add(e);
            if (list.Count == 2) break;
        }
        return list.Count == 0 ? "" : " " + string.Join("", list);
    }

    /// <summary>Index of the word spoken at timeline time t, or the last word that has started.</summary>
    public static int ActiveIndex(IReadOnlyList<CaptionWord> words, double t)
    {
        if (words.Count == 0) return -1;
        for (int i = 0; i < words.Count; i++)
            if (t >= words[i].A && t < words[i].B) return i;
        int last = -1;
        for (int i = 0; i < words.Count; i++)
            if (words[i].A <= t) last = i;
        return last;
    }

    public static double PopScale(CaptionPreset p, int wordIndex, int active, double t, CaptionWord w)
    {
        if (!p.Pop || wordIndex != active) return 1;
        double u = w.B > w.A ? Math.Clamp((t - w.A) / Math.Max(0.04, w.B - w.A), 0, 1) : 1;
        // pop up in the first 30 % of the word, settle after
        double k = u < 0.3 ? u / 0.3 : 1 - 0.35 * ((u - 0.3) / 0.7);
        return 1 + (p.PopScale - 1) * Math.Clamp(k, 0, 1);
    }

    public static string FillOf(CaptionPreset p, string word, bool active)
    {
        if (p.Karaoke && active) return p.ActiveFill;
        if (p.KeywordColor && IsKeyword(word)) return p.KeywordFill;
        return p.RestFill;
    }

    /// <summary>Even word times across a cue when Whisper timings are missing.</summary>
    public static List<CaptionWord> EvenWords(string text, double start, double end)
    {
        var parts = Regex.Split((text ?? "").Replace('\n', ' ').Trim(), @"\s+").Where(w => w.Length > 0).ToArray();
        var list = new List<CaptionWord>();
        if (parts.Length == 0) return list;
        double span = Math.Max(0.05, end - start);
        for (int i = 0; i < parts.Length; i++)
            list.Add(new CaptionWord { W = parts[i], A = start + span * i / parts.Length, B = start + span * (i + 1) / parts.Length });
        return list;
    }

    public static List<CaptionWord> WordsInCue(IEnumerable<(string w, double a, double b)> all, double start, double end) =>
        all.Where(x => x.b > start && x.a < end)
           .Select(x => new CaptionWord { W = x.w, A = Math.Max(start, x.a), B = Math.Min(end, x.b) })
           .ToList();

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        C("ViralCaptions ships 6 presets", Presets.Length == 6, $"n={Presets.Length}");
        C("ViralCaptions preset ids are unique", Presets.Select(p => p.Id).Distinct().Count() == 6);
        C("ViralCaptions finds karaoke-pop", Find("karaoke-pop") is { Pop: true, Karaoke: true });
        C("ViralCaptions keyword love is emphasised", IsKeyword("Love,") && EmojiFor("love") == "❤️");
        C("ViralCaptions line emoji for pray + amen", EmojisForLine("Let us pray amen").Contains("🙏") && EmojisForLine("Let us pray amen").Contains("🙌"));
        var words = EvenWords("Why does this matter", 1, 3);
        C("ViralCaptions even split makes 4 words", words.Count == 4);
        C("ViralCaptions active word at 1.1 is the first", ActiveIndex(words, 1.1) == 0);
        C("ViralCaptions active word at 2.6 is the last", ActiveIndex(words, 2.6) == 3);
        var pop = Find("karaoke-pop")!;
        double sc = PopScale(pop, 0, 0, words[0].A + 0.05, words[0]);
        C("ViralCaptions pop scale grows the active word", sc > 1.05, $"sc={sc:0.00}");
        C("ViralCaptions inactive word stays scale 1", Math.Abs(PopScale(pop, 1, 0, 1.1, words[1]) - 1) < 1e-9);
        C("ViralCaptions karaoke fill is gold on the active word", FillOf(Find("karaoke-gold")!, "this", true) == "#FFF0D05A");
        C("ViralCaptions keyword-punch colours keywords", FillOf(Find("keyword-punch")!, "grace", false) == "#FFF0D05A");
        C("ViralCaptions inactive plain word stays white", FillOf(Find("karaoke-gold")!, "this", false) == "#FFFFFFFF");
        return fail;
    }
}
