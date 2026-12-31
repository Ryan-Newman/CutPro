namespace CutPro;

/// <summary>One planned Short: a source window, a hook line, and a 0–100 score.</summary>
public sealed record AutoClipCandidate(double Start, double End, string Title, string Caption, int Score);

/// <summary>
/// Auto Clip planning with no UI: pick non-overlapping windows around high-scoring lines.
/// The WPF Highlight Reel still owns Whisper, reframe and export; this is the shared planner.
/// </summary>
public static class AutoClipPlan
{
    public static IReadOnlyList<AutoClipCandidate> Plan(
        IReadOnlyList<(double t, string text, int score)> lines,
        double mediaDuration,
        double minLen = 30,
        double maxLen = 60,
        int take = 12)
    {
        if (lines.Count == 0 || mediaDuration <= 0) return [];
        var ranked = lines.OrderByDescending(l => l.score).ThenBy(l => l.t).ToList();
        var picked = new List<AutoClipCandidate>();
        foreach (var line in ranked)
        {
            if (picked.Count >= take) break;
            double start = Math.Clamp(line.t - 2, 0, Math.Max(0, mediaDuration - minLen));
            double end = Math.Min(mediaDuration, start + Math.Clamp(maxLen, minLen, maxLen));
            if (end - start < Math.Min(minLen, mediaDuration) - 0.05 && mediaDuration >= minLen) continue;
            if (picked.Any(p => start < p.End && end > p.Start)) continue;
            string title = TrimTitle(line.text);
            picked.Add(new AutoClipCandidate(start, end, title, title.ToUpperInvariant(), Math.Clamp(line.score, 0, 100)));
        }
        return picked.OrderByDescending(c => c.Score).ToList();
    }

    static string TrimTitle(string text)
    {
        var t = (text ?? "").Trim();
        if (t.Length <= 48) return t;
        int cut = t.LastIndexOf(' ', 48);
        return (cut > 20 ? t[..cut] : t[..48]).TrimEnd(',', '.', ';') + "…";
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var lines = new (double t, string text, int score)[]
        {
            (12.5, "When the storm doesn't stop", 92),
            (13.0, "too close to the first line", 80),
            (52.0, "Peace isn't the absence of wind", 87),
            (90.0, "Your boat is not too small", 78),
        };
        var plan = Plan(lines, 180, 30, 60, 8);
        One("planner returns clips", plan.Count >= 2, $"n={plan.Count}");
        One("highest score leads", plan.Count > 0 && plan[0].Score == 92);
        One("windows stay inside the sermon", plan.All(c => c.Start >= 0 && c.End <= 180 && c.End > c.Start));
        One("overlapping windows are dropped", plan.Count(c => c.Start < 40) == 1);
        One("empty input is empty", Plan([], 10).Count == 0);
        return fail;
    }
}
