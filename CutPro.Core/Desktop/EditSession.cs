using System.Text.Json;

namespace CutPro;

/// <summary>One clip on the Avalonia desktop timeline. Times are seconds.</summary>
public sealed class EditClip
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    /// <summary>0 is the picture track. 1 is the sound track.</summary>
    public int Track { get; set; }
    public double Start { get; set; }
    public double In { get; set; }
    public double Dur { get; set; }
    public double MediaDuration { get; set; }
    /// <summary>Library item applied to this clip, if any.</summary>
    public string? EffectId { get; set; }
    public double End => Start + Dur;

    public EditClip Clone() => (EditClip)MemberwiseClone();
}

/// <summary>
/// Portable editing session for the Avalonia shell: undo, trim, ripple delete, split, and snap.
/// The WPF editor keeps its own <c>Editor</c>; this session does not replace it.
/// </summary>
public sealed class EditSession
{
    public const double MinDur = 1.0 / 30.0;
    public double Fps { get; set; } = 30;
    public double Time { get; set; }
    public string? SelectedId { get; set; }
    public bool SnapEnabled { get; set; } = true;
    public List<EditClip> Clips { get; } = new();

    readonly Stack<string> undo = new();
    readonly Stack<string> redo = new();

    public EditClip? Selected => Clips.FirstOrDefault(c => c.Id == SelectedId);
    public double End => Clips.Count == 0 ? 0 : Clips.Max(c => c.End);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public event Action? Changed;
    public event Action? PlayheadMoved;

    public static EditSession Sample()
    {
        var s = new EditSession { Time = 12.4 };
        s.Clips.Add(new EditClip { Name = "Grace in the Storm", Track = 0, Start = 0, In = 0, Dur = 10.6, MediaDuration = 48 * 60 + 12 });
        s.Clips.Add(new EditClip { Name = "B-roll sanctuary", Track = 0, Start = 10.7, In = 0, Dur = 7.2, MediaDuration = 42 });
        s.Clips.Add(new EditClip { Name = "Grace in the Storm", Track = 0, Start = 18.1, In = 18.1, Dur = 14.4, MediaDuration = 48 * 60 + 12 });
        s.Clips.Add(new EditClip { Name = "Closing prayer", Track = 0, Start = 32.7, In = 40 * 60, Dur = 9.6, MediaDuration = 48 * 60 + 12 });
        s.Clips.Add(new EditClip { Name = "Sermon audio", Track = 1, Start = 0, In = 0, Dur = 42.3, MediaDuration = 48 * 60 + 12 });
        s.SelectedId = s.Clips[1].Id;
        return s;
    }

    public EditClip? At(int track, double t) =>
        Clips.Where(c => c.Track == track && t >= c.Start - 1e-6 && t < c.End - 1e-6).OrderBy(c => c.Start).LastOrDefault();

    public EditClip? PictureAt(double t) => At(0, t);

    public void Seek(double t)
    {
        Time = Math.Clamp(Frame(t), 0, Math.Max(End, 0));
        PlayheadMoved?.Invoke();
    }

    public void Select(string? id)
    {
        SelectedId = id;
        Changed?.Invoke();
    }

    /// <summary>Apply a library item to a clip, or to the picture clip under <paramref name="time"/>.</summary>
    public bool ApplyEffect(string effectId, string? clipId = null, double? time = null)
    {
        var clip = clipId != null ? Find(clipId) : PictureAt(time ?? Time) ?? Selected;
        if (clip == null || clip.Track != 0) return false;
        if (EffectLibrary.Find(effectId) == null) return false;
        Push();
        clip.EffectId = EffectLibrary.ResolveId(effectId);
        SelectedId = clip.Id;
        if (time is { } t) Time = Frame(t);
        Changed?.Invoke();
        return true;
    }

    public double Frame(double t) => Math.Round(t * Fps) / Fps;

    /// <summary>Snap to the playhead and to clip edges on every track, within <paramref name="window"/> seconds.</summary>
    public double Snap(double t, double window = 0.12)
    {
        t = Frame(t);
        if (!SnapEnabled || window <= 0) return t;
        double best = t, dist = window;
        void Consider(double edge)
        {
            double d = Math.Abs(edge - t);
            if (d <= dist) { dist = d; best = edge; }
        }
        Consider(Time);
        Consider(0);
        foreach (var c in Clips)
        {
            Consider(c.Start);
            Consider(c.End);
        }
        return Frame(best);
    }

    public void Undo()
    {
        if (undo.Count == 0) return;
        redo.Push(SnapState());
        Restore(undo.Pop());
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (redo.Count == 0) return;
        undo.Push(SnapState());
        Restore(redo.Pop());
        Changed?.Invoke();
    }

    /// <summary>Replace the timeline with one imported picture clip and its sound.</summary>
    public void ImportMedia(string path, double duration)
    {
        Push();
        Clips.Clear();
        double dur = Math.Max(MinDur, duration);
        string name = Path.GetFileName(path);
        var picture = new EditClip { Name = name, Path = path, Track = 0, Start = 0, In = 0, Dur = dur, MediaDuration = dur };
        Clips.Add(picture);
        Clips.Add(new EditClip { Name = name, Path = path, Track = 1, Start = 0, In = 0, Dur = dur, MediaDuration = dur });
        SelectedId = picture.Id;
        Time = 0;
        Changed?.Invoke();
        PlayheadMoved?.Invoke();
    }

    public void BeginGesture() => Push();

    public bool TrimOut(string id, double newEnd, bool ripple) => TrimOut(id, newEnd, ripple, record: true);

    public bool TrimOut(string id, double newEnd, bool ripple, bool record)
    {
        var c = Find(id);
        if (c == null) return false;
        newEnd = Snap(newEnd);
        double dur = Math.Max(MinDur, newEnd - c.Start);
        if (c.MediaDuration > 0) dur = Math.Min(dur, Math.Max(MinDur, c.MediaDuration - c.In));
        if (!ripple)
        {
            var next = Next(c);
            if (next != null) dur = Math.Min(dur, Math.Max(MinDur, next.Start - c.Start));
        }
        if (Math.Abs(dur - c.Dur) < 1e-6) return false;
        if (record) Push();
        double delta = dur - c.Dur;
        double oldEnd = c.End;
        c.Dur = dur;
        if (ripple && Math.Abs(delta) > 1e-6)
            foreach (var x in Clips.Where(x => x.Id != c.Id && x.Track == c.Track && x.Start >= oldEnd - 1e-6))
                x.Start = Math.Max(0, x.Start + delta);
        Changed?.Invoke();
        return true;
    }

    public bool TrimIn(string id, double newStart, bool ripple) => TrimIn(id, newStart, ripple, record: true);

    public bool TrimIn(string id, double newStart, bool ripple, bool record)
    {
        var c = Find(id);
        if (c == null) return false;
        newStart = Snap(newStart);
        double maxStart = c.End - MinDur;
        newStart = Math.Clamp(newStart, Math.Max(0, c.Start - c.In), maxStart);
        if (!ripple)
        {
            var prev = Prev(c);
            if (prev != null) newStart = Math.Max(newStart, prev.End);
        }
        double delta = newStart - c.Start;
        if (Math.Abs(delta) < 1e-6) return false;
        if (record) Push();
        c.In = Math.Max(0, c.In + delta);
        c.Dur -= delta;
        c.Start = newStart;
        if (ripple)
            foreach (var x in Clips.Where(x => x.Id != c.Id && x.Track == c.Track && x.Start >= c.End - delta - 1e-6))
                x.Start = Math.Max(0, x.Start - delta);
        Changed?.Invoke();
        return true;
    }

    public bool Move(string id, double newStart) => Move(id, newStart, record: true);

    public bool Move(string id, double newStart, bool record)
    {
        var c = Find(id);
        if (c == null) return false;
        newStart = Math.Max(0, Snap(newStart));
        if (Math.Abs(newStart - c.Start) < 1e-6) return false;
        if (record) Push();
        c.Start = newStart;
        Changed?.Invoke();
        return true;
    }

    public bool RippleDelete(string id)
    {
        var c = Find(id);
        if (c == null) return false;
        Push();
        double start = c.Start, dur = c.Dur;
        int track = c.Track;
        Clips.Remove(c);
        foreach (var x in Clips.Where(x => x.Track == track && x.Start >= start + dur - 1e-6))
            x.Start = Math.Max(0, x.Start - dur);
        if (SelectedId == id) SelectedId = Clips.FirstOrDefault()?.Id;
        if (Time > End) Time = End;
        Changed?.Invoke();
        return true;
    }

    public EditClip? Split(double t)
    {
        t = Frame(t);
        var c = Selected is { } sel && t > sel.Start + MinDur && t < sel.End - MinDur ? sel : PictureAt(t);
        if (c == null || t <= c.Start + MinDur || t >= c.End - MinDur) return null;
        Push();
        var right = SplitClip(c, t);
        SelectedId = right.Id;
        Changed?.Invoke();
        return right;
    }

    /// <summary>Ripple-remove timeline ranges on every track. One undo step.</summary>
    public bool RippleRemoveRanges(IEnumerable<(double Start, double End)> ranges)
    {
        var cuts = ranges
            .Select(r => (Start: Frame(Math.Min(r.Start, r.End)), End: Frame(Math.Max(r.Start, r.End))))
            .Where(r => r.End - r.Start >= MinDur)
            .OrderByDescending(r => r.Start)
            .ToList();
        if (cuts.Count == 0) return false;
        Push();
        foreach (var cut in cuts) RemoveRange(cut.Start, cut.End);
        if (Time > End) Time = Math.Max(0, End);
        if (SelectedId != null && Find(SelectedId) == null) SelectedId = Clips.FirstOrDefault()?.Id;
        Changed?.Invoke();
        return true;
    }

    void RemoveRange(double start, double end)
    {
        double dur = end - start;
        foreach (var c in Clips.ToList())
            if (c.Start < start - 1e-6 && c.End > start + MinDur)
                SplitClip(c, start);
        foreach (var c in Clips.ToList())
            if (c.Start < end - MinDur && c.End > end + 1e-6)
                SplitClip(c, end);
        Clips.RemoveAll(c => c.Start >= start - 1e-6 && c.End <= end + 1e-6);
        foreach (var c in Clips.Where(c => c.Start >= end - 1e-6))
            c.Start = Math.Max(0, c.Start - dur);
    }

    EditClip SplitClip(EditClip c, double t)
    {
        var right = c.Clone();
        right.Id = Guid.NewGuid().ToString("N");
        right.In = c.In + (t - c.Start);
        right.Dur = c.End - t;
        right.Start = t;
        c.Dur = t - c.Start;
        Clips.Add(right);
        return right;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var s = Sample();
        One("sample timeline has picture and sound", s.Clips.Count(c => c.Track == 0) == 4 && s.Clips.Any(c => c.Track == 1));
        var imported = Sample();
        imported.ImportMedia("/tmp/sermon.mp4", 12.5);
        One("import replaces the timeline with the opened file",
            imported.Clips.Count == 2
            && imported.Clips.All(c => c.Path == "/tmp/sermon.mp4")
            && Math.Abs(imported.Clips[0].Dur - 12.5) < 0.01
            && imported.Clips.Any(c => c.Track == 0)
            && imported.Clips.Any(c => c.Track == 1));
        var broll = s.Clips[1];
        double before = broll.Dur;
        One("trim out shortens the selected clip", s.TrimOut(broll.Id, broll.Start + 4, ripple: false) && Math.Abs(broll.Dur - 4) < 0.05, $"dur={broll.Dur:0.00}");
        One("undo restores the trim", s.CanUndo);
        s.Undo();
        One("undo puts the duration back", Math.Abs(s.Clips.First(c => c.Id == broll.Id).Dur - before) < 0.05);
        s.Redo();
        One("redo reapplies the trim", Math.Abs(s.Clips.First(c => c.Name == "B-roll sanctuary").Dur - 4) < 0.05);

        var rip = Sample();
        var first = rip.Clips[0];
        var second = rip.Clips[1];
        double secondStart = second.Start;
        rip.RippleDelete(first.Id);
        var moved = rip.Clips.First(c => c.Id == second.Id);
        One("ripple delete closes the gap", Math.Abs(moved.Start - (secondStart - first.Dur)) < 0.05, $"start={moved.Start:0.00}");
        rip.Undo();
        One("undo restores the deleted clip", rip.Clips.Any(c => c.Id == first.Id));

        var snap = Sample();
        snap.Time = 10.7;
        double snapped = snap.Snap(10.74, 0.12);
        One("snap catches the clip edge", Math.Abs(snapped - 10.7) < 0.02, $"snapped={snapped:0.00}");
        double free = snap.Snap(5.0, 0.12);
        One("snap leaves a time that is not near an edge", Math.Abs(free - 5.0) < 0.02, $"free={free:0.00}");

        var cut = Sample();
        cut.Select(cut.Clips[0].Id);
        var right = cut.Split(4);
        One("split makes a second piece", right != null && cut.Clips.Count(c => c.Track == 0) == 5);
        One("split keeps the picture length", Math.Abs(cut.Clips.Where(c => c.Track == 0).Sum(c => c.Dur) - Sample().Clips.Where(c => c.Track == 0).Sum(c => c.Dur)) < 0.05);

        var clean = Sample();
        double endBefore = clean.End;
        One("speech cleanup ripple removes a range", clean.RippleRemoveRanges([(1.8, 2.2)]) && clean.End < endBefore - 0.2, $"end={clean.End:0.00}");
        clean.Undo();
        One("undo restores the cleaned range", Math.Abs(clean.End - endBefore) < 0.05);
        return fail;
    }

    void Push()
    {
        undo.Push(SnapState());
        redo.Clear();
    }

    string SnapState() => JsonSerializer.Serialize(new State(Time, SelectedId, Clips.Select(c => c.Clone()).ToList()));

    void Restore(string json)
    {
        var state = JsonSerializer.Deserialize<State>(json);
        if (state == null) return;
        Time = state.Time;
        SelectedId = state.SelectedId;
        Clips.Clear();
        Clips.AddRange(state.Clips);
    }

    EditClip? Find(string id) => Clips.FirstOrDefault(c => c.Id == id);

    EditClip? Next(EditClip c) =>
        Clips.Where(x => x.Track == c.Track && x.Id != c.Id && x.Start >= c.End - 1e-6).OrderBy(x => x.Start).FirstOrDefault();

    EditClip? Prev(EditClip c) =>
        Clips.Where(x => x.Track == c.Track && x.Id != c.Id && x.End <= c.Start + 1e-6).OrderByDescending(x => x.End).FirstOrDefault();

    sealed record State(double Time, string? SelectedId, List<EditClip> Clips);
}
