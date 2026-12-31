using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CutPro;

/// <summary>A timed word on the timeline (seconds).</summary>
public readonly record struct TimedWord(string Text, double Start, double End);

/// <summary>Hook / Flow / Value reasons plus a 0–99 virality-style score for one Short span.</summary>
public sealed record ViralScore(int Score, string Hook, string Flow, string Value, string Label,
    int HookPts = 0, int FlowPts = 0, int ValuePts = 0)
{
    public string Reasons => $"Hook: {Hook}  ·  Flow: {Flow}  ·  Value: {Value}";
}

/// <summary>One LLM-proposed Short (timeline seconds) before snapping and blending.</summary>
public sealed record LlmClipHint(double Start, double End, int Score, string Hook, string Flow, string Value, string Label);

/// <summary>
/// Smarter Short picking: sentence / pause edges, a 0–99 heuristic score with Hook, Flow and Value reasons,
/// optional LLM hints blended with the existing keyword / loudness / shot signals. LLM is never required.
/// </summary>
public static class ShortsScore
{
    public const int MinViral = 0, MaxViral = 99;
    public const double MinDur = 15, MaxDur = 90;

    static readonly string[] HookWords =
    {
        "why", "how", "what if", "secret", "truth", "never", "always", "nobody", "everyone", "imagine",
        "stop", "listen", "remember", "wait", "look", "watch", "you won't", "here's",
    };
    static readonly string[] ValueWords =
    {
        "because", "so that", "that's why", "the point", "in short", "remember", "the key", "step",
        "first", "finally", "therefore", "lesson", "promise", "hope", "grace", "god", "jesus",
    };
    static readonly string[] PayoffWords =
    {
        "that's why", "so remember", "the point is", "in the end", "and that's", "now you", "so go",
        "amen", "that's the", "which means",
    };

    /// <summary>Split a transcript into sentences using punctuation, then fall back to Whisper segments.</summary>
    public static List<(double a, double b, string text)> Sentences(IReadOnlyList<TimedWord> words)
    {
        var res = new List<(double, double, string)>();
        if (words.Count == 0) return res;
        int i = 0;
        while (i < words.Count)
        {
            int j = i;
            var sb = new StringBuilder(words[i].Text);
            while (j + 1 < words.Count && !EndsSentence(words[j].Text))
            {
                j++;
                sb.Append(' ').Append(words[j].Text);
            }
            res.Add((words[i].Start, words[j].End, sb.ToString().Trim()));
            i = j + 1;
        }
        return res;
    }

    public static bool EndsSentence(string w) => Regex.IsMatch(w.Trim(), @"[.!?][""')\]]*$");

    /// <summary>Pauses of at least <paramref name="minGap"/> seconds between consecutive words.</summary>
    public static List<(double a, double b)> Pauses(IReadOnlyList<TimedWord> words, double minGap = 0.28)
    {
        var r = new List<(double, double)>();
        for (int i = 0; i + 1 < words.Count; i++)
        {
            double a = words[i].End, b = words[i + 1].Start;
            if (b - a >= minGap) r.Add((a, b));
        }
        return r;
    }

    /// <summary>Snap [start, end] to the nearest sentence start / pause end and sentence end / pause start.</summary>
    public static (double a, double b) SnapToSpeech(double start, double end, IReadOnlyList<TimedWord> words, double duration)
    {
        if (words.Count == 0) return (Clamp(start, 0, duration), Clamp(end, 0, duration));
        var sentences = Sentences(words);
        var pauses = Pauses(words);
        double a = NearestStart(start, sentences, pauses, words);
        double b = NearestEnd(end, sentences, pauses, words);
        if (b <= a) b = Math.Min(duration, a + MinDur);
        a = Clamp(a, 0, duration);
        b = Clamp(b, 0, duration);
        if (b - a < MinDur)
        {
            // grow to the next sentence / pause that reaches MinDur, else pad
            foreach (var s in sentences)
            {
                if (s.b - a >= MinDur && s.a <= a + 0.4) { b = Math.Min(duration, s.b); break; }
            }
            if (b - a < MinDur) b = Math.Min(duration, a + MinDur);
            if (b - a < MinDur) a = Math.Max(0, b - MinDur);
        }
        if (b - a > MaxDur) b = Math.Min(duration, a + MaxDur);
        return (a, b);
    }

    static double NearestStart(double t, List<(double a, double b, string text)> sentences, List<(double a, double b)> pauses, IReadOnlyList<TimedWord> words)
    {
        double best = words[0].Start, dist = Math.Abs(best - t);
        foreach (var s in sentences)
        {
            double d = Math.Abs(s.a - t);
            if (d < dist) { dist = d; best = s.a; }
        }
        foreach (var p in pauses)
        {
            double edge = p.b; // speech resumes
            double d = Math.Abs(edge - t);
            if (d < dist) { dist = d; best = edge; }
        }
        return dist <= 1.6 ? best : t;
    }

    static double NearestEnd(double t, List<(double a, double b, string text)> sentences, List<(double a, double b)> pauses, IReadOnlyList<TimedWord> words)
    {
        double best = words[^1].End, dist = Math.Abs(best - t);
        foreach (var s in sentences)
        {
            double d = Math.Abs(s.b - t);
            if (d < dist) { dist = d; best = s.b; }
        }
        foreach (var p in pauses)
        {
            double edge = p.a; // speech stops
            double d = Math.Abs(edge - t);
            if (d < dist) { dist = d; best = edge; }
        }
        return dist <= 1.6 ? best : t;
    }

    /// <summary>Heuristic 0–99 score from the words inside [start, end].</summary>
    public static ViralScore Heuristic(double start, double end, IReadOnlyList<TimedWord> words, double heuristicScore = 0)
    {
        var inside = words.Where(w => w.End > start && w.Start < end).ToList();
        string text = string.Join(" ", inside.Select(w => w.Text)).Trim();
        string low = text.ToLowerInvariant();
        double dur = Math.Max(0.1, end - start);

        // Hook: opening line
        string opener = string.Join(" ", inside.Take(12).Select(w => w.Text));
        string openerLow = opener.ToLowerInvariant();
        int hookPts = 28;
        string hookWhy = "opens on a spoken line";
        if (opener.Contains('?')) { hookPts += 18; hookWhy = "opens on a question"; }
        else if (HookWords.Any(h => openerLow.Contains(h))) { hookPts += 14; hookWhy = "opens with a hook phrase"; }
        if (Regex.IsMatch(openerLow, @"\b(you|your|you're)\b")) { hookPts += 8; hookWhy += ", talks to the viewer"; }
        if (inside.Count > 0 && inside[0].Start - start > 1.2) { hookPts -= 10; hookWhy = "starts after a gap — trim the lead-in"; }
        hookPts = ClampInt(hookPts, 8, 99);

        // Flow: duration, sentence bounds, pauses
        int flowPts = 30;
        string flowWhy = "keeps a watchable pace";
        if (dur is >= 18 and <= 55) { flowPts += 16; flowWhy = "length sits in the Shorts sweet spot"; }
        else if (dur is >= 15 and <= 90) { flowPts += 8; flowWhy = "length is inside 15–90 s"; }
        else { flowPts -= 8; flowWhy = "length is outside 15–90 s"; }
        var sentences = Sentences(inside);
        if (sentences.Count >= 2) { flowPts += 10; flowWhy += ", lands on sentence edges"; }
        if (inside.Count > 0 && EndsSentence(inside[^1].Text)) { flowPts += 8; flowWhy += ", ends on a sentence"; }
        var pauses = Pauses(inside, 0.7);
        if (pauses.Count > 4) { flowPts -= 8; flowWhy += ", several long pauses"; }
        flowPts = ClampInt(flowPts, 8, 99);

        // Value: payoff, specifics, keywords
        int valuePts = 26;
        string valueWhy = "carries a spoken idea";
        if (PayoffWords.Any(p => low.Contains(p))) { valuePts += 16; valueWhy = "lands a payoff line"; }
        else if (ValueWords.Any(v => Regex.IsMatch(low, $@"\b{Regex.Escape(v)}\b"))) { valuePts += 12; valueWhy = "explains a point or lesson"; }
        if (Regex.IsMatch(text, @"\d")) { valuePts += 6; valueWhy += ", uses a number"; }
        if (text.Contains('!')) { valuePts += 4; }
        if (inside.Count < 8) { valuePts -= 8; valueWhy = "too little speech to pay off"; }
        valuePts = ClampInt(valuePts, 8, 99);

        // Blend in the existing planner score (typically ~1–4) as a small lift
        double lift = Math.Clamp(heuristicScore, 0, 5) * 3.2;
        int score = ClampInt((int)Math.Round(hookPts * 0.38 + flowPts * 0.28 + valuePts * 0.34 + lift), MinViral, MaxViral);
        string label = text.Length > 2 ? Shorten(text, 42) : "Short";
        return new ViralScore(score, hookWhy, flowWhy, valueWhy, label, hookPts, flowPts, valuePts);
    }

    /// <summary>Propose self-contained 15–90 s spans from the transcript (used when the LLM is off as extra candidates,
    /// and as the fallback when the LLM returns nothing).</summary>
    public static List<(double a, double b, ViralScore score)> ProposeFromTranscript(IReadOnlyList<TimedWord> words, double duration, double maxDur = 60)
    {
        maxDur = Clamp(maxDur, MinDur, MaxDur);
        var sentences = Sentences(words);
        var list = new List<(double, double, ViralScore)>();
        if (sentences.Count == 0) return list;
        for (int i = 0; i < sentences.Count; i++)
        {
            double a = sentences[i].a;
            double b = sentences[i].b;
            int j = i;
            while (j + 1 < sentences.Count && sentences[j + 1].b - a <= maxDur) { j++; b = sentences[j].b; }
            if (b - a < MinDur)
            {
                // grow backward / forward a little
                if (i > 0 && sentences[i].b - sentences[i - 1].a <= maxDur) a = sentences[i - 1].a;
                if (b - a < MinDur) continue;
            }
            var (sa, sb) = SnapToSpeech(a, b, words, duration);
            if (sb - sa < MinDur - 0.05) continue;
            var sc = Heuristic(sa, sb, words);
            // prefer spans that open on a hook
            if (sc.Hook.Contains("question") || sc.Hook.Contains("hook")) sc = sc with { Score = ClampInt(sc.Score + 6, 0, 99) };
            list.Add((sa, sb, sc));
        }
        return list;
    }

    /// <summary>Blend an LLM score with the heuristic and the existing planner score.</summary>
    public static ViralScore Blend(ViralScore heuristic, LlmClipHint? llm, double plannerScore)
    {
        if (llm == null)
        {
            int s = ClampInt((int)Math.Round(heuristic.Score * 0.82 + Math.Clamp(plannerScore, 0, 5) * 3.4), 0, 99);
            return heuristic with { Score = s, HookPts = heuristic.HookPts, FlowPts = heuristic.FlowPts, ValuePts = heuristic.ValuePts };
        }
        int blended = ClampInt((int)Math.Round(llm.Score * 0.55 + heuristic.Score * 0.30 + Math.Clamp(plannerScore, 0, 5) * 3.0), 0, 99);
        return new ViralScore(
            blended,
            string.IsNullOrWhiteSpace(llm.Hook) ? heuristic.Hook : llm.Hook.Trim(),
            string.IsNullOrWhiteSpace(llm.Flow) ? heuristic.Flow : llm.Flow.Trim(),
            string.IsNullOrWhiteSpace(llm.Value) ? heuristic.Value : llm.Value.Trim(),
            string.IsNullOrWhiteSpace(llm.Label) ? heuristic.Label : Shorten(llm.Label.Trim(), 42),
            heuristic.HookPts, heuristic.FlowPts, heuristic.ValuePts);
    }

    /// <summary>Parse the LLM JSON payload. Accepts a raw array or an object with a clips / shorts field.
    /// Also pulls JSON out of a markdown fence.</summary>
    public static List<LlmClipHint> ParseLlmJson(string raw)
    {
        var list = new List<LlmClipHint>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        string json = ExtractJson(raw);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement arr = root;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("clips", out var c)) arr = c;
                else if (root.TryGetProperty("shorts", out var s)) arr = s;
                else if (root.TryGetProperty("segments", out var g)) arr = g;
            }
            if (arr.ValueKind != JsonValueKind.Array) return list;
            foreach (var el in arr.EnumerateArray())
            {
                double start = Num(el, "start", "Start", "t0");
                double end = Num(el, "end", "End", "t1");
                int score = (int)Math.Round(Num(el, "score", "Score", "viral"));
                if (end <= start) continue;
                list.Add(new LlmClipHint(
                    start, end, ClampInt(score, 0, 99),
                    Str(el, "hook", "Hook"), Str(el, "flow", "Flow"), Str(el, "value", "Value"),
                    Str(el, "label", "Label", "title", "Title")));
            }
        }
        catch (JsonException) { }
        return list;
    }

    public static string BuildPrompt(IReadOnlyList<TimedWord> words, double duration, double maxDur)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You pick self-contained vertical Shorts from a transcript.");
        sb.AppendLine("Return ONLY JSON: {\"clips\":[{\"start\":0.0,\"end\":30.0,\"score\":0,\"hook\":\"...\",\"flow\":\"...\",\"value\":\"...\",\"label\":\"...\"}]}");
        sb.AppendLine($"Each clip must last {MinDur:0}–{Math.Min(maxDur, MaxDur):0} seconds, open on a hook, and land a payoff.");
        sb.AppendLine("score is 0–99. Times are seconds from the start of this transcript.");
        sb.AppendLine($"Duration: {duration.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("Transcript:");
        foreach (var w in words)
            sb.Append(w.Start.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ').Append(w.Text).Append(' ');
        return sb.ToString();
    }

    /// <summary>Words from Whisper-style segments (even split inside each segment).</summary>
    public static List<TimedWord> WordsFromSegments(IEnumerable<(double start, double end, string text)> segments)
    {
        var words = new List<TimedWord>();
        foreach (var s in segments)
        {
            var parts = Regex.Split(s.text.Trim(), @"\s+").Where(w => w.Length > 0).ToArray();
            if (parts.Length == 0) continue;
            double span = Math.Max(0.05, s.end - s.start);
            for (int i = 0; i < parts.Length; i++)
            {
                double a = s.start + span * i / parts.Length;
                double b = s.start + span * (i + 1) / parts.Length;
                words.Add(new TimedWord(parts[i], a, b));
            }
        }
        return words;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int beforeFail = 0;
        void C(string name, bool ok, string detail = "") { check(name, ok, detail); if (!ok) beforeFail++; }

        var words = new List<TimedWord>
        {
            new("Why", 0.2, 0.5), new("does", 0.5, 0.7), new("this", 0.7, 0.9), new("matter?", 0.9, 1.4),
            new("Because", 2.0, 2.4), new("grace", 2.4, 2.8), new("changes", 2.8, 3.3), new("everything.", 3.3, 4.0),
            new("That's", 4.6, 4.9), new("why", 4.9, 5.1), new("we", 5.1, 5.3), new("start", 5.3, 5.6),
            new("here.", 5.6, 6.0),
        };
        // pad to > 15 s of speech so a span can form
        for (int i = 0; i < 20; i++)
            words.Add(new TimedWord(i == 19 ? "end." : "word", 6.4 + i * 0.55, 6.4 + i * 0.55 + 0.4));

        var sentences = Sentences(words);
        C("ShortsScore sentences split on punctuation", sentences.Count >= 3, $"n={sentences.Count}");
        C("ShortsScore first sentence is the question", sentences[0].text.Contains("matter?"));

        var pauses = Pauses(words);
        C("ShortsScore finds the pause after the question", pauses.Any(p => p.a >= 1.3 && p.b <= 2.1), string.Join(",", pauses.Select(p => $"{p.a:0.00}-{p.b:0.00}")));

        var snapped = SnapToSpeech(0.05, 16.2, words, 20);
        C("ShortsScore snap start lands on speech", snapped.a <= 0.25, $"a={snapped.a:0.00}");
        C("ShortsScore snap keeps 15 s minimum", snapped.b - snapped.a >= MinDur - 0.05, $"dur={snapped.b - snapped.a:0.00}");

        var h = Heuristic(0.2, 18, words, 3);
        C("ShortsScore heuristic is 0–99", h.Score is >= 0 and <= 99, $"score={h.Score}");
        C("ShortsScore heuristic names a hook", h.Hook.Length > 4, h.Hook);
        C("ShortsScore heuristic names flow and value", h.Flow.Length > 4 && h.Value.Length > 4);

        var parsed = ParseLlmJson("```json\n{\"clips\":[{\"start\":0.2,\"end\":18,\"score\":81,\"hook\":\"question\",\"flow\":\"two beats\",\"value\":\"grace\",\"label\":\"Why grace\"}]}\n```");
        C("ShortsScore parses fenced LLM JSON", parsed.Count == 1 && parsed[0].Score == 81 && parsed[0].Label == "Why grace");

        var blended = Blend(h, parsed[0], 3);
        C("ShortsScore blend stays 0–99", blended.Score is >= 0 and <= 99, $"score={blended.Score}");
        C("ShortsScore blend keeps the LLM hook reason", blended.Hook == "question");

        var off = Blend(h, null, 3);
        C("ShortsScore LLM-off blend uses the heuristic", off.Hook == h.Hook && off.Score is >= 0 and <= 99);

        var prompt = BuildPrompt(words, 20, 60);
        C("ShortsScore prompt asks for JSON clips", prompt.Contains("\"clips\"") && prompt.Contains("hook"));

        C("ShortsScore default max duration is 90 s hard cap", MaxDur == 90 && MinDur == 15);
        return beforeFail;
    }

    static string ExtractJson(string raw)
    {
        var fence = Regex.Match(raw, @"```(?:json)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
        if (fence.Success) raw = fence.Groups[1].Value;
        int a = raw.IndexOfAny(new[] { '{', '[' });
        int b = Math.Max(raw.LastIndexOf('}'), raw.LastIndexOf(']'));
        if (a >= 0 && b > a) return raw[a..(b + 1)];
        return raw.Trim();
    }

    static double Num(JsonElement el, params string[] names)
    {
        foreach (var n in names)
            if (el.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return d;
                if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            }
        return 0;
    }

    static string Str(JsonElement el, params string[] names)
    {
        foreach (var n in names)
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString() ?? "";
        return "";
    }

    static string Shorten(string t, int n) => t.Length <= n ? t : t[..(n - 1)].TrimEnd() + "…";
    static double Clamp(double v, double a, double b) => Math.Min(b, Math.Max(a, v));
    static int ClampInt(int v, int a, int b) => Math.Min(b, Math.Max(a, v));
}
