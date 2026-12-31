using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>A proposed vertical clip from a long-form sequence (timeline seconds on the source sequence).</summary>
public sealed record ShortProposal(double Start, double End, string Label, double Score, string Why,
    int Viral = 0, string Hook = "", string Flow = "", string Value = "",
    int HookPts = 0, int FlowPts = 0, int ValuePts = 0);

/// <summary>Finds Short-sized spans using speech scoring, loud moments, scene changes, markers, and V1 edits — no new AI models.</summary>
public static class ShortsPlanner
{
    public const double MinDur = 15, DefaultMaxDur = 60, HardMaxDur = 180;

    public static SeqFormat ShortFormat(Editor ed) =>
        SeqFormat.Of(1080, 1920, TimeUtil.Fps, Editor.W > Editor.H ? ReframeMode.Fill : ed.Seq.Reframe);

    static double Fr(double t) => Math.Round(t * TimeUtil.Fps) / TimeUtil.Fps;

    /// <summary>Clamps and frames [start, end] to sensible Short length on [0, duration].</summary>
    public static (double a, double b) NormalizeSpan(double start, double end, double duration, double maxDur = DefaultMaxDur)
    {
        maxDur = Math.Clamp(maxDur, MinDur, HardMaxDur);
        double a = Fr(start), b = Fr(end);
        if (b <= a) b = Fr(a + MinDur);
        if (b - a < MinDur)
        {
            double need = MinDur - (b - a);
            a = Math.Max(0, Fr(a - need * 0.35));
            b = Fr(Math.Min(duration, b + need * 0.65));
            if (b - a < MinDur) a = Math.Max(0, Fr(b - MinDur));
        }
        if (b - a > maxDur)
        {
            double mid = (a + b) / 2;
            a = Fr(mid - maxDur / 2);
            b = Fr(a + maxDur);
            if (b > duration) { b = Fr(duration); a = Fr(Math.Max(0, b - maxDur)); }
        }
        if (b > duration + 1e-6) { double shift = b - duration; a = Math.Max(0, a - shift); b = duration; }
        return (a, b);
    }

    static string LabelOf(string? text, string fallback) =>
        text is { Length: > 2 } t ? Analyzer.Shorten(t.Replace('\n', ' ').Trim(), 42) : fallback;

    static void Add(List<ShortProposal> list, double start, double end, string label, double score, string why, double duration, double maxDur)
    {
        if (duration < MinDur - 1e-6) return;
        var (a, b) = NormalizeSpan(start, end, duration, maxDur);
        if (b - a < MinDur - 1e-6) return;
        list.Add(new ShortProposal(a, b, label, score, why));
    }

    /// <summary>Sequence markers (point or span) and chapter markers.</summary>
    public static void FromMarkers(Editor ed, List<ShortProposal> list, double duration, double maxDur)
    {
        var marks = ed.Markers.OrderBy(m => m.T).ToList();
        for (int i = 0; i < marks.Count; i++)
        {
            var m = marks[i];
            double len = m.Dur > 0 ? m.Dur : Math.Min(maxDur, 45);
            double end = m.T + len;
            if (i + 1 < marks.Count && end > marks[i + 1].T - 5) end = marks[i + 1].T;
            string name = m.Name.Trim().Length > 0 ? m.Name.Trim() : m.Chapter ? "Chapter" : "Marker";
            double sc = 2.0 + (m.Chapter ? 0.6 : 0) + Math.Min(0.4, name.Length / 40.0);
            Add(list, m.T, end, name, sc, m.Chapter ? "sequence chapter marker" : "sequence marker", duration, maxDur);
        }
    }

    /// <summary>Transcript lines and on-screen titles (when present).</summary>
    public static void FromSpeech(Editor ed, ContentInfo? info, List<ShortProposal> list, double duration, double maxDur)
    {
        if (info != null && info.HasSpeech)
        {
            foreach (var h in Hooks.FromTranscript(info))
            {
                double pad = Math.Max(4, (MinDur - (h.End - h.Start)) / 2);
                Add(list, h.Start - pad, h.End + pad, LabelOf(h.Text, "Highlight"), 2.5 + h.Score, h.Why, duration, maxDur);
            }
        }
        foreach (var c in ed.Clips.Where(c => c.Kind == ClipKind.Text && !ed.TrackOff[c.Track]).OrderBy(c => c.Start))
        {
            if (Themes.IsPlaceholder(c.Text)) continue;
            var t = c.Text.Replace('\n', ' ').Trim();
            if (t.Length < 4) continue;
            double sc = 1.5 + Hooks.ScoreLine(t, c.Start) * 0.35;
            Add(list, c.Start, c.End + 8, LabelOf(t, "On-screen text"), sc, "title or caption on the timeline", duration, maxDur);
        }
    }

    /// <summary>Loudest stretches of the timeline mix. Pass <paramref name="loud"/> when the mix was already measured off the UI thread.</summary>
    public static void FromEnergy(Editor ed, List<ShortProposal> list, double duration, double maxDur, IReadOnlyList<HookMoment>? loud = null)
    {
        loud ??= Hooks.FromLoudness(Mixer.Sources(ed, Transitions.Compute(ed), new()).ToArray(), Mixer.MasterOf(ed), duration);
        foreach (var h in loud)
            Add(list, h.Start - 6, h.End + 18, "Loud moment", 1.6 + h.Score * 0.08, h.Why, duration, maxDur);
    }

    /// <summary>Shot boundaries on V1 (ffmpeg scene score), mapped to timeline time.</summary>
    public static void FromSceneCuts(Editor ed, string ff, IReadOnlyList<(Clip clip, List<double> srcTimes)> sceneHits, List<ShortProposal> list, double duration, double maxDur)
    {
        var cuts = new SortedSet<double> { 0 };
        foreach (var (c, times) in sceneHits)
            foreach (var s in times)
            {
                double t = Fr(TimeMap.Out(c, s));
                if (t > 0.2 && t < duration - 0.2) cuts.Add(t);
            }
        foreach (var c in ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && !ed.TrackOff[c.Track]))
        {
            if (c.Start > 0.2) cuts.Add(Fr(c.Start));
            if (c.End < duration - 0.2) cuts.Add(Fr(c.End));
        }
        var points = cuts.ToList();
        for (int i = 0; i < points.Count; i++)
        {
            double a = points[i], b = i + 1 < points.Count ? points[i + 1] : duration;
            if (b - a < MinDur) continue;
            while (b - a > maxDur && i + 1 < points.Count)
            {
                i++;
                b = points[i];
            }
            if (b - a < MinDur) continue;
            Add(list, a, b, $"Shot {list.Count + 1}", 1.2, "scene change on V1", duration, maxDur);
        }
    }

    /// <summary>Merge overlaps, pick the best-scoring non-overlapping set (up to <paramref name="maxCount"/>).</summary>
    public static List<ShortProposal> PickBest(IEnumerable<ShortProposal> raw, int maxCount = 8)
    {
        var ranked = raw.OrderByDescending(p => p.Score).ThenBy(p => p.Start).ToList();
        var picked = new List<ShortProposal>();
        foreach (var p in ranked)
        {
            if (picked.Any(q => p.Start < q.End - 3 && p.End > q.Start + 3)) continue;
            picked.Add(p);
            if (picked.Count >= maxCount) break;
        }
        return picked.OrderBy(p => p.Start).ToList();
    }

    public static List<ShortProposal> Plan(Editor ed, ContentInfo? info, IReadOnlyList<(Clip clip, List<double> srcTimes)>? scenes, double maxDur = DefaultMaxDur,
                                          IReadOnlyList<HookMoment>? loud = null, string? prompt = null)
    {
        double duration = ed.End;
        if (duration < MinDur) return new();
        var list = new List<ShortProposal>();
        FromMarkers(ed, list, duration, maxDur);
        FromSpeech(ed, info, list, duration, maxDur);
        FromEnergy(ed, list, duration, maxDur, loud);
        if (scenes != null && scenes.Count > 0)
        {
            var ff = Exporter.FindFfmpeg();
            if (ff != null) FromSceneCuts(ed, ff, scenes, list, duration, maxDur);
        }
        BoostPrompt(list, prompt, info);
        return AttachScores(PickBest(list), info, ed.End);
    }

    /// <summary>OpusClip-style prompt: lift spans whose label or nearby speech matches the request.</summary>
    public static void BoostPrompt(List<ShortProposal> list, string? prompt, ContentInfo? info)
    {
        if (string.IsNullOrWhiteSpace(prompt) || list.Count == 0) return;
        var keys = prompt.Split([' ', ',', '.', ';', ':', '!', '?'], StringSplitOptions.RemoveEmptyEntries)
                         .Select(w => w.Trim().ToLowerInvariant()).Where(w => w.Length > 2).Distinct().ToArray();
        if (keys.Length == 0) return;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            string text = (p.Label + " " + p.Why).ToLowerInvariant();
            if (info != null)
                text += " " + string.Join(" ", info.Transcript.Where(s => s.End > p.Start && s.Start < p.End).Select(s => s.Text)).ToLowerInvariant();
            int hits = keys.Count(k => text.Contains(k, StringComparison.Ordinal));
            if (hits > 0) list[i] = p with { Score = p.Score + 0.45 * hits, Why = p.Why + " · matches your prompt" };
        }
    }

    /// <summary>Words from the Whisper transcript (even split inside each segment when word times are missing).</summary>
    public static List<TimedWord> WordsOf(ContentInfo? info)
    {
        if (info == null || !info.HasSpeech) return new();
        return ShortsScore.WordsFromSegments(info.Transcript.Select(s => (s.Start, s.End, s.Text)));
    }

    /// <summary>Attach a 0–99 virality-style score and Hook / Flow / Value reasons. Does not change which spans were picked.</summary>
    public static List<ShortProposal> AttachScores(List<ShortProposal> picked, ContentInfo? info, double duration)
    {
        var words = WordsOf(info);
        return picked.Select(p =>
        {
            var h = ShortsScore.Heuristic(p.Start, p.End, words, p.Score);
            var b = ShortsScore.Blend(h, null, p.Score);
            return p with { Viral = b.Score, Hook = b.Hook, Flow = b.Flow, Value = b.Value, HookPts = b.HookPts, FlowPts = b.FlowPts, ValuePts = b.ValuePts };
        }).ToList();
    }

    /// <summary>Optional LLM pass: parse hints, snap to sentence / pause edges, blend with the heuristic and planner scores.
    /// When <paramref name="llm"/> is empty the heuristic proposals stay as they are.</summary>
    public static List<ShortProposal> BlendLlm(List<ShortProposal> heuristic, IReadOnlyList<LlmClipHint> llm, ContentInfo? info, double duration, double maxDur)
    {
        if (llm.Count == 0) return heuristic;
        var words = WordsOf(info);
        var extra = new List<ShortProposal>();
        foreach (var hint in llm)
        {
            var (a, b) = ShortsScore.SnapToSpeech(hint.Start, hint.End, words, duration);
            (a, b) = NormalizeSpan(a, b, duration, maxDur);
            if (b - a < MinDur - 1e-6) continue;
            var h = ShortsScore.Heuristic(a, b, words, 2.4);
            var blended = ShortsScore.Blend(h, hint, 2.4);
            extra.Add(new ShortProposal(a, b, blended.Label, 2.4 + blended.Score / 40.0, "language model + speech", blended.Score, blended.Hook, blended.Flow, blended.Value, blended.HookPts, blended.FlowPts, blended.ValuePts));
        }
        var merged = heuristic.Concat(extra).ToList();
        return AttachScoresKeepViral(PickBest(merged), words);
    }

    /// <summary>Keep proposals whose length sits in any selected band (under 30, 30–60, 60–90, 90 s–3 min).</summary>
    public static List<ShortProposal> FilterLengths(IEnumerable<ShortProposal> src, IReadOnlyList<(double lo, double hi)> bands)
    {
        if (bands.Count == 0) return src.ToList();
        return src.Where(p =>
        {
            double d = p.End - p.Start;
            return bands.Any(b => d + 0.05 >= b.lo && d - 0.05 <= b.hi);
        }).ToList();
    }

    /// <summary>Drop proposals that sit entirely outside the processing timeframe.</summary>
    public static List<ShortProposal> FilterRange(IEnumerable<ShortProposal> src, double t0, double t1)
    {
        if (t1 <= t0) return src.ToList();
        return src.Where(p => p.End > t0 + 0.05 && p.Start < t1 - 0.05)
                  .Select(p => p with { Start = Math.Max(p.Start, t0), End = Math.Min(p.End, t1) })
                  .Where(p => p.End - p.Start >= MinDur - 0.05)
                  .ToList();
    }

    /// <summary>Genre chips nudge planner scores. Auto-detect leaves the scores alone.</summary>
    public static void BoostGenre(List<ShortProposal> list, string? genre, ContentInfo? info)
    {
        if (string.IsNullOrWhiteSpace(genre) || genre.Equals("Auto-detect", StringComparison.OrdinalIgnoreCase) || list.Count == 0) return;
        string g = genre.Trim().ToLowerInvariant();
        string[] keys = g switch
        {
            "sermon" => ["god", "jesus", "grace", "faith", "pray", "lord", "amen", "scripture"],
            "bible study" => ["verse", "chapter", "scripture", "bible", "psalm", "gospel"],
            "worship" => ["worship", "sing", "praise", "holy", "glory"],
            "podcast" => ["episode", "guest", "today", "talk"],
            "talking head" => ["you", "your"],
            _ => [],
        };
        if (keys.Length == 0) return;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            string text = (p.Label + " " + p.Why).ToLowerInvariant();
            if (info != null)
                text += " " + string.Join(" ", info.Transcript.Where(s => s.End > p.Start && s.Start < p.End).Select(s => s.Text)).ToLowerInvariant();
            int hits = keys.Count(k => text.Contains(k, StringComparison.Ordinal));
            if (hits > 0) list[i] = p with { Score = p.Score + 0.25 * hits, Why = p.Why + " · " + genre };
        }
    }

    static List<ShortProposal> AttachScoresKeepViral(List<ShortProposal> picked, List<TimedWord> words) =>
        picked.Select(p =>
        {
            if (p.Viral > 0 && p.Hook.Length > 0) return p;
            var h = ShortsScore.Blend(ShortsScore.Heuristic(p.Start, p.End, words, p.Score), null, p.Score);
            return p with { Viral = h.Score, Hook = h.Hook, Flow = h.Flow, Value = h.Value, HookPts = h.HookPts, FlowPts = h.FlowPts, ValuePts = h.ValuePts };
        }).ToList();
}
