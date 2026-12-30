using System.Text.RegularExpressions;

namespace CutPro;

/// <summary>One planned speech-cleanup cut (timeline seconds) with a reason for the preview list.</summary>
public sealed record CleanupCut(double Start, double End, string Reason)
{
    public double Dur => Math.Max(0, End - Start);
}

/// <summary>A transcript word on the timeline.</summary>
public readonly record struct CleanWord(string Text, double Start, double End);

/// <summary>
/// One-click speech cleanup: filler words, long pauses, and optional repeated / restarted takes
/// found by transcript similarity. Preview the cuts before applying.
/// </summary>
public static class SpeechCleanup
{
    static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
        { "um", "umm", "uh", "uhh", "erm", "er", "ah", "hmm", "mm", "eh", "ähm", "äh", "euh" };

    public static bool IsFiller(string w) =>
        Fillers.Contains(w.Trim().Trim(',', '.', '!', '?', '…', '-', '"').ToLowerInvariant());

    /// <summary>Plan cuts. <paramref name="minPause"/> is the shortest pause that is trimmed;
    /// <paramref name="padding"/> is kept on each side of speech. <paramref name="flagRepeats"/> adds restarted takes.</summary>
    public static List<CleanupCut> Plan(IReadOnlyList<CleanWord> words, double minPause, double padding, bool flagRepeats)
    {
        minPause = Math.Clamp(minPause, 0.2, 4);
        padding = Math.Clamp(padding, 0, 0.6);
        var cuts = new List<CleanupCut>();
        if (words.Count == 0) return cuts;

        for (int i = 0; i < words.Count; i++)
        {
            if (!IsFiller(words[i].Text)) continue;
            double prev = i > 0 ? words[i - 1].End : words[i].Start;
            double next = i + 1 < words.Count ? words[i + 1].Start : words[i].End;
            double a = Math.Max(prev, words[i].Start - padding);
            double b = Math.Min(next, words[i].End + padding);
            if (b - a >= 0.04) cuts.Add(new CleanupCut(a, b, $"filler “{Bare(words[i].Text)}”"));
        }

        for (int i = 0; i + 1 < words.Count; i++)
        {
            double gap = words[i + 1].Start - words[i].End;
            if (gap <= minPause) continue;
            double a = words[i].End + padding;
            double b = words[i + 1].Start - padding;
            if (b - a >= 0.08) cuts.Add(new CleanupCut(a, b, $"pause {gap:0.00} s"));
        }

        if (flagRepeats) cuts.AddRange(Repeats(words, padding));
        return Merge(cuts);
    }

    /// <summary>Restarted takes: a later phrase that repeats an earlier one (normalised token overlap ≥ 0.72).</summary>
    public static List<CleanupCut> Repeats(IReadOnlyList<CleanWord> words, double padding)
    {
        var cuts = new List<CleanupCut>();
        var sentences = Sentences(words);
        for (int i = 0; i < sentences.Count; i++)
        {
            for (int j = i + 1; j < sentences.Count && sentences[j].start - sentences[i].end < 12; j++)
            {
                double sim = Similarity(sentences[i].text, sentences[j].text);
                if (sim < 0.72) continue;
                // drop the earlier take, keep the restart
                double a = Math.Max(0, sentences[i].start - padding * 0.25);
                double b = Math.Min(sentences[j].start, sentences[i].end + padding);
                if (b - a >= 0.2) cuts.Add(new CleanupCut(a, b, $"repeated take ({sim:0.00})"));
                break;
            }
        }
        return cuts;
    }

    public static double Similarity(string a, string b)
    {
        var ta = Tokens(a); var tb = Tokens(b);
        if (ta.Count == 0 || tb.Count == 0) return 0;
        int inter = ta.Intersect(tb).Count();
        int uni = ta.Union(tb).Count();
        double jaccard = uni == 0 ? 0 : inter / (double)uni;
        // also reward prefix restarts: "I think we should" vs "I think we should go"
        int pref = 0;
        int n = Math.Min(ta.Count, tb.Count);
        for (int i = 0; i < n; i++) { if (ta[i] != tb[i]) break; pref++; }
        double prefix = n == 0 ? 0 : pref / (double)Math.Max(ta.Count, tb.Count);
        return Math.Max(jaccard, prefix);
    }

    public static List<CleanupCut> Merge(IEnumerable<CleanupCut> cuts)
    {
        var ordered = cuts.OrderBy(c => c.Start).ToList();
        var res = new List<CleanupCut>();
        foreach (var c in ordered)
        {
            if (c.End <= c.Start) continue;
            if (res.Count > 0 && c.Start <= res[^1].End + 0.02)
            {
                var p = res[^1];
                res[^1] = new CleanupCut(p.Start, Math.Max(p.End, c.End), p.Reason == c.Reason ? p.Reason : p.Reason + " + " + c.Reason);
            }
            else res.Add(c);
        }
        return res;
    }

    static List<(double start, double end, string text)> Sentences(IReadOnlyList<CleanWord> words)
    {
        var res = new List<(double, double, string)>();
        int i = 0;
        while (i < words.Count)
        {
            int j = i;
            var parts = new List<string> { words[i].Text };
            while (j + 1 < words.Count && !Regex.IsMatch(words[j].Text, @"[.!?]$") && words[j + 1].Start - words[j].End < 0.8)
            {
                j++;
                parts.Add(words[j].Text);
            }
            res.Add((words[i].Start, words[j].End, string.Join(" ", parts)));
            i = j + 1;
        }
        return res;
    }

    static List<string> Tokens(string s) =>
        Regex.Split(s.ToLowerInvariant(), @"[^\p{L}\p{N}']+").Where(t => t.Length > 0 && !Fillers.Contains(t)).ToList();

    static string Bare(string w) => w.Trim().Trim(',', '.', '!', '?', '…', '-', '"');

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var words = new List<CleanWord>
        {
            new("Hello", 0.0, 0.4), new("um", 0.45, 0.7), new("friends.", 0.75, 1.3),
            new("Today", 2.6, 3.0), new("we", 3.0, 3.2), new("start.", 3.2, 3.6),
            new("Today", 4.0, 4.3), new("we", 4.3, 4.5), new("start", 4.5, 4.8), new("again.", 4.8, 5.2),
        };
        C("SpeechCleanup um is a filler", IsFiller("um,") && !IsFiller("hello"));
        var plan = Plan(words, minPause: 0.8, padding: 0.08, flagRepeats: false);
        C("SpeechCleanup plans the filler cut", plan.Any(c => c.Reason.Contains("filler")), string.Join(" | ", plan.Select(c => c.Reason)));
        C("SpeechCleanup plans the long pause", plan.Any(c => c.Reason.Contains("pause")));
        C("SpeechCleanup padding keeps a little air", plan.Where(c => c.Reason.Contains("pause")).All(c => c.Dur < 1.3));
        var withRep = Plan(words, 0.8, 0.08, flagRepeats: true);
        C("SpeechCleanup flags a restarted take", withRep.Any(c => c.Reason.Contains("repeated")), string.Join(" | ", withRep.Select(c => c.Reason)));
        C("SpeechCleanup similarity of identical lines is 1", Math.Abs(Similarity("Today we start", "Today we start") - 1) < 1e-9);
        C("SpeechCleanup similarity of unrelated lines is low", Similarity("Hello friends", "Totally different words") < 0.3);
        var merged = Merge(new[] { new CleanupCut(0, 1, "a"), new CleanupCut(0.99, 2, "b") });
        C("SpeechCleanup merges overlapping cuts", merged.Count == 1 && merged[0].End == 2);
        var tight = Plan(words, minPause: 2.0, padding: 0.08, flagRepeats: false);
        C("SpeechCleanup min-pause slider skips a 1.3 s gap", tight.All(c => !c.Reason.Contains("pause")));
        return fail;
    }
}
