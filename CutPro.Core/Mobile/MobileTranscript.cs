namespace CutPro;

/// <summary>Transcript-based clip editing: strike words to cut, snap to sentences, remove fillers.</summary>
public static class MobileTranscript
{
    public static IReadOnlyList<MobileWord> Visible(MobileProject p) => p.Words;

    public static bool Strike(MobileProject p, string wordId)
    {
        var w = p.Words.FirstOrDefault(x => x.Id == wordId);
        if (w == null) return false;
        w.Struck = !w.Struck;
        if (w.Struck) { if (!p.StruckWordIds.Contains(w.Id)) p.StruckWordIds.Add(w.Id); }
        else p.StruckWordIds.Remove(w.Id);
        return true;
    }

    public static int RemoveFillers(MobileProject p)
    {
        int n = 0;
        foreach (var w in p.Words)
        {
            if (w.Struck || !SpeechCleanup.IsFiller(w.Text) && !IsLooseFiller(w.Text)) continue;
            w.Struck = true;
            if (!p.StruckWordIds.Contains(w.Id)) p.StruckWordIds.Add(w.Id);
            n++;
        }
        return n;
    }

    static bool IsLooseFiller(string t)
    {
        var b = t.Trim().Trim(',', '.', '!', '?').ToLowerInvariant();
        return b is "um" or "uh" or "like" or "you know" or "so";
    }

    /// <summary>Apply struck words as ripple cuts on the single video track.</summary>
    public static int ApplyCuts(MobileProject p)
    {
        var cuts = p.Words.Where(w => w.Struck).Select(w => (w.Start, w.End)).OrderByDescending(c => c.Start).ToList();
        int n = 0;
        foreach (var (a, b) in Merge(cuts))
        {
            if (CutRange(p, a, b)) n++;
        }
        foreach (var w in p.Words) w.Struck = false;
        p.StruckWordIds.Clear();
        return n;
    }

    public static double SnapToSentence(MobileProject p, double time)
    {
        var words = p.Words.Select(w => new TimedWord(w.Text, w.Start, w.End)).ToList();
        if (words.Count == 0) return time;
        var sentences = ShortsScore.Sentences(words);
        double best = time, dist = double.MaxValue;
        foreach (var s in sentences)
        {
            foreach (var edge in new[] { s.a, s.b })
            {
                double d = Math.Abs(edge - time);
                if (d < dist) { dist = d; best = edge; }
            }
        }
        return dist <= 1.6 ? best : time;
    }

    public static bool CutRange(MobileProject p, double start, double end)
    {
        if (end - start < 0.04) return false;
        // split at end then start, remove the middle clip
        MobileTimeline.Split(p, end);
        var mid = MobileTimeline.Split(p, start);
        if (mid == null)
        {
            var hit = MobileTimeline.At(p, (start + end) / 2);
            if (hit == null) return false;
            return MobileTimeline.Remove(p, hit.Value.clip.Id);
        }
        return MobileTimeline.Remove(p, mid.Id);
    }

    static List<(double a, double b)> Merge(List<(double Start, double End)> cuts)
    {
        var ordered = cuts.OrderBy(c => c.Start).ToList();
        var r = new List<(double, double)>();
        foreach (var c in ordered)
        {
            if (r.Count == 0 || c.Start > r[^1].Item2 + 0.02) r.Add((c.Start, c.End));
            else r[^1] = (r[^1].Item1, Math.Max(r[^1].Item2, c.End));
        }
        r.Reverse();
        return r;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var p = new MobileProject();
        var media = new MobileMedia { Duration = 10, Kind = MobileMediaKind.Video, Width = 1920, Height = 1080 };
        MobileTimeline.AddClip(p, media);
        p.Words =
        [
            new MobileWord { Text = "So,", Start = 0.0, End = 0.3 },
            new MobileWord { Text = "um,", Start = 0.3, End = 0.5 },
            new MobileWord { Text = "peace.", Start = 0.6, End = 1.2 },
            new MobileWord { Text = "Jesus", Start = 2.0, End = 2.4 },
            new MobileWord { Text = "stood.", Start = 2.4, End = 3.0 },
        ];
        C("strike toggles", Strike(p, p.Words[1].Id) && p.Words[1].Struck);
        int fillers = RemoveFillers(p);
        C("fillers marked", fillers >= 1, $"n={fillers}");
        double snap = SnapToSentence(p, 1.1);
        C("snap lands on a sentence edge", Math.Abs(snap - 1.2) < 0.05 || Math.Abs(snap - 0.6) < 0.05 || Math.Abs(snap - 3.0) < 0.05, $"snap={snap:0.00}");
        double before = p.Duration;
        int cuts = ApplyCuts(p);
        C("apply cuts shortens the timeline", cuts >= 1 && p.Duration < before, $"cuts={cuts} d={p.Duration:0.00}");
        return fail;
    }
}
