using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>Name / tag / pack / category search with the spec synonyms.</summary>
public static class EffectSearch
{
    static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["whip"] = ["swipe", "swoosh"],
        ["swipe"] = ["whip", "swoosh"],
        ["swoosh"] = ["whip", "swipe"],
        ["leak"] = ["light"],
        ["light"] = ["leak"],
        ["verse"] = ["scripture", "bible"],
        ["scripture"] = ["verse", "bible"],
        ["bible"] = ["verse", "scripture"],
        ["title"] = ["text"],
        ["text"] = ["title"],
        ["glitch"] = ["rgb"],
        ["rgb"] = ["glitch"],
        ["zoom"] = ["punch"],
        ["punch"] = ["zoom"],
        ["countdown"] = ["timer"],
        ["timer"] = ["countdown"],
        ["name"] = ["lower third"],
        ["lower third"] = ["name"],
    };

    public static string Fold(string s)
    {
        var form = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(form.Length);
        foreach (var ch in form)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static IEnumerable<string> Expand(string query)
    {
        var q = Fold(query.Trim());
        yield return q;
        if (Synonyms.TryGetValue(q, out var syn))
            foreach (var s in syn) yield return Fold(s);
        foreach (var part in q.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            yield return part;
            if (Synonyms.TryGetValue(part, out var more))
                foreach (var s in more) yield return Fold(s);
        }
    }

    public static int Rank(EffectDef it, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return 1;
        var terms = Expand(query).Distinct().ToArray();
        string name = Fold(it.Name);
        string pack = Fold(EffectLibrary.AllPacks.FirstOrDefault(p => p.Id == it.PackId)?.Name ?? it.PackId);
        string cat = Fold(it.Category + " " + it.Sub);
        var tags = it.Tags.Select(Fold).ToArray();
        int best = 0;
        foreach (var t in terms)
        {
            if (t.Length == 0) continue;
            if (name.StartsWith(t, StringComparison.Ordinal)) best = Math.Max(best, 400);
            else if (tags.Any(tag => tag == t || tag.StartsWith(t, StringComparison.Ordinal))) best = Math.Max(best, 300);
            else if (name.Contains(t, StringComparison.Ordinal)) best = Math.Max(best, 200);
            else if (pack.Contains(t, StringComparison.Ordinal) || cat.Contains(t, StringComparison.Ordinal)) best = Math.Max(best, 100);
            else if (tags.Any(tag => tag.Contains(t, StringComparison.Ordinal))) best = Math.Max(best, 150);
        }
        return best;
    }

    public static IEnumerable<EffectDef> Filter(IEnumerable<EffectDef> items, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return items;
        return items.Select(i => (i, r: Rank(i, query))).Where(x => x.r > 0).OrderByDescending(x => x.r).ThenBy(x => x.i.Name).Select(x => x.i);
    }
}
