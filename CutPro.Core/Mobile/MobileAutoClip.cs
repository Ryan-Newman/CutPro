namespace CutPro;

public sealed class AutoClipRequest
{
    public string Prompt { get; set; } = "";
    public string Genre { get; set; } = "Sermon";
    public string Length { get; set; } = "Auto"; // Auto, 15-30, 30-60, 60-90, Short, Standard, Long
    public double RangeStart { get; set; }
    public double RangeEnd { get; set; }
    public bool FaceReframe { get; set; } = true;
    public bool KeepScripture { get; set; } = true;
    public string CaptionPreset { get; set; } = "karaoke-gold";
}

public sealed class AutoClipProgress
{
    public double Fraction { get; set; }
    public string Stage { get; set; } = "";
    public string Detail { get; set; } = "";
    public List<MobileShort> Found { get; set; } = new();
}

/// <summary>
/// Mobile Auto Clip: sentence-snapped spans from the transcript, scored with ShortsScore
/// (Hook / Flow / Value). Mirrors desktop ShortsPlanner without WPF Editor types.
/// </summary>
public static class MobileAutoClip
{
    public const double MinDur = ShortsScore.MinDur;
    public const double DefaultMaxDur = 60;

    public static (double min, double max) LengthWindow(string length) => length switch
    {
        "15-30" or "Short" => (15, 30),
        "30-60" or "Standard" => (30, 60),
        "60-90" or "Long" => (60, 90),
        _ => (15, 60),
    };

    public static List<MobileShort> Plan(IReadOnlyList<TimedWord> words, double duration, AutoClipRequest req)
    {
        var (min, max) = LengthWindow(req.Length);
        double t0 = Math.Clamp(req.RangeStart, 0, duration);
        double t1 = req.RangeEnd > t0 ? Math.Min(req.RangeEnd, duration) : duration;
        var inside = words.Where(w => w.End > t0 && w.Start < t1).ToList();
        if (inside.Count == 0)
            inside = EvenWords(duration, t0, t1);

        var proposed = ShortsScore.ProposeFromTranscript(inside, duration, max);
        var scored = new List<MobileShort>();
        foreach (var (a, b, score) in proposed)
        {
            double start = Math.Max(a, t0), end = Math.Min(b, t1);
            if (end - start < min - 0.05) continue;
            if (end - start > max) end = start + max;
            var h = ShortsScore.Heuristic(start, end, inside);
            if (!string.IsNullOrWhiteSpace(req.Prompt))
                h = BoostPrompt(h, req.Prompt, start, end, inside);
            if (req.Genre.Equals("Sermon", StringComparison.OrdinalIgnoreCase) && req.KeepScripture)
                h = KeepScripture(h, start, end, inside);
            scored.Add(ToShort(start, end, h));
        }

        // de-overlap, keep highest score
        scored = scored.OrderByDescending(s => s.Score).ToList();
        var kept = new List<MobileShort>();
        foreach (var s in scored)
        {
            if (kept.Any(k => !(s.End <= k.Start + 1 || s.Start >= k.End - 1))) continue;
            kept.Add(s);
            if (kept.Count >= 8) break;
        }
        if (kept.Count == 0 && duration >= MinDur)
        {
            double end = Math.Min(duration, Math.Max(MinDur, Math.Min(max, duration)));
            var h = ShortsScore.Heuristic(0, end, inside);
            kept.Add(ToShort(0, end, h));
        }
        return kept.OrderByDescending(s => s.Score).ToList();
    }

    public static List<TimedWord> WordsOf(MobileProject p)
    {
        if (p.Words.Count > 0)
            return p.Words.Where(w => !w.Struck).Select(w => new TimedWord(w.Text, w.Start, w.End)).ToList();
        return ShortsScore.WordsFromSegments(p.Captions.Select(c => (c.Start, c.End, c.Text)));
    }

    public static void ApplyWords(MobileProject p, IEnumerable<(double start, double end, string text)> segments)
    {
        var words = ShortsScore.WordsFromSegments(segments);
        p.Words = words.Select(w => new MobileWord { Text = w.Text, Start = w.Start, End = w.End }).ToList();
        p.Captions = MobileCaptions.FromSegments(segments);
    }

    static MobileShort ToShort(double a, double b, ViralScore h) => new()
    {
        Title = h.Label,
        Start = a,
        End = b,
        Score = h.Score,
        Hook = h.HookPts,
        Flow = h.FlowPts,
        Value = h.ValuePts,
        HookWhy = h.Hook,
        FlowWhy = h.Flow,
        ValueWhy = h.Value,
        Reason = ReasonLine(h),
    };

    public static string ReasonLine(ViralScore h)
    {
        if (h.Hook.Contains("question", StringComparison.OrdinalIgnoreCase))
            return "Opens with a question, resolves with the verse";
        if (h.Value.Contains("payoff", StringComparison.OrdinalIgnoreCase))
            return "Lands a payoff line";
        return h.Hook;
    }

    public static string PlainReason(MobileShort s)
    {
        if (s.Hook >= 90) return "Great hook";
        if (s.Value >= 85) return "Strong message";
        if (s.Flow >= 85) return "Clear Scripture";
        return "Strong moment";
    }

    static ViralScore BoostPrompt(ViralScore h, string prompt, double a, double b, IReadOnlyList<TimedWord> words)
    {
        var text = string.Join(" ", words.Where(w => w.End > a && w.Start < b).Select(w => w.Text)).ToLowerInvariant();
        int hits = prompt.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Count(tok => tok.Length > 3 && text.Contains(tok));
        if (hits == 0) return h;
        int score = Math.Min(99, h.Score + Math.Min(8, hits * 2));
        return h with { Score = score };
    }

    static ViralScore KeepScripture(ViralScore h, double a, double b, IReadOnlyList<TimedWord> words)
    {
        var text = string.Join(" ", words.Where(w => w.End > a && w.Start < b).Select(w => w.Text));
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\b([1-3]?\s?[A-Z][a-z]+)\s+\d+:\d+"))
            return h with { Score = Math.Min(99, h.Score + 4), Value = h.Value + ", keeps a Scripture reading" };
        return h;
    }

    static List<TimedWord> EvenWords(double duration, double t0, double t1)
    {
        var list = new List<TimedWord>();
        double t = t0;
        int i = 0;
        while (t < t1 - 0.2)
        {
            list.Add(new TimedWord("word" + (i == 0 ? "?" : "."), t, Math.Min(t1, t + 0.45)));
            t += 0.5;
            i++;
        }
        return list;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var words = new List<TimedWord>();
        string[] sermon =
        {
            "Why", "does", "the", "storm", "matter?",
            "Because", "Jesus", "stood", "up", "and", "said", "peace,", "be", "still.",
            "That's", "why", "we", "trust", "him", "here.",
        };
        double t = 0.2;
        foreach (var w in sermon) { words.Add(new TimedWord(w, t, t + 0.4)); t += 0.45; }
        for (int i = 0; i < 40; i++)
        {
            words.Add(new TimedWord(i == 39 ? "end." : "grace", t, t + 0.4));
            t += 0.5;
        }
        var req = new AutoClipRequest { Prompt = "peace storm", Genre = "Sermon", Length = "Auto", RangeEnd = t };
        var plan = Plan(words, t, req);
        C("auto clip finds at least one short", plan.Count >= 1, $"n={plan.Count}");
        C("scores are 0-99", plan.All(s => s.Score is >= 0 and <= 99));
        C("hook flow value present", plan.All(s => s.Hook > 0 && s.Flow > 0 && s.Value > 0));
        C("duration at least 15s", plan.All(s => s.Duration >= MinDur - 0.1), plan.Count == 0 ? "" : plan[0].Duration.ToString("0.0"));
        C("plain reason for high hook", PlainReason(new MobileShort { Hook = 95, Value = 80, Flow = 80 }) == "Great hook");
        C("length window short", LengthWindow("Short") == (15, 30));
        return fail;
    }
}
