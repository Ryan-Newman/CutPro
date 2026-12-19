using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace CutPro;

/// <summary>Coloured timeline regions (Intro, Hook, Ending, …) — separate from markers but often applied with the Viral Video template.</summary>
public enum SeqSectionKind
{
    Intro, Hook, Footage, AudienceEngagement, Ending, Other,
}

public sealed class SeqSection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public SeqSectionKind Kind { get; set; } = SeqSectionKind.Other;
    public double Start { get; set; }
    public double End { get; set; }
    public string Label { get; set; } = "";
    /// <summary>When true the container folds to a thin band (clips stay on the timeline).</summary>
    public bool Collapsed { get; set; }
    /// <summary>Transition after this container ends (applied at the next cut on V1).</summary>
    public Transition? TransitionAfter { get; set; }
    public SeqSection Clone() => (SeqSection)MemberwiseClone();

    public string DisplayLabel => Label.Trim().Length > 0 ? Label.Trim() : SeqSections.DefaultLabel(Kind);
}

public static class SeqSections
{
    public static string DefaultLabel(SeqSectionKind k) => k switch
    {
        SeqSectionKind.Intro => "Intro",
        SeqSectionKind.Hook => "Hook",
        SeqSectionKind.Footage => "Footage",
        SeqSectionKind.AudienceEngagement => "Audience engagement",
        SeqSectionKind.Ending => "Ending",
        _ => "Section",
    };

    public static Color Rgb(SeqSectionKind k) => k switch
    {
        SeqSectionKind.Intro => Color.FromRgb(0x5C, 0x8E, 0xE8),
        SeqSectionKind.Hook => Color.FromRgb(0xE8, 0xB4, 0x3A),
        SeqSectionKind.Footage => Color.FromRgb(0x4A, 0xA8, 0x6E),
        SeqSectionKind.AudienceEngagement => Color.FromRgb(0xB0, 0x6B, 0xE0),
        SeqSectionKind.Ending => Color.FromRgb(0xE0, 0x6B, 0x6B),
        _ => Color.FromRgb(0x7A, 0x7E, 0x88),
    };

    static readonly Dictionary<SeqSectionKind, Brush> fills = new();
    public static Brush Fill(SeqSectionKind k, byte alpha = 0x38)
    {
        if (fills.TryGetValue(k, out var b)) return b;
        var c = Rgb(k);
        var nb = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)); nb.Freeze();
        return fills[k] = nb;
    }

    /// <summary>Guess a section kind from marker / chapter text (case-insensitive).</summary>
    public static SeqSectionKind GuessKind(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return SeqSectionKind.Other;
        var n = name.Trim();
        if (Regex.IsMatch(n, @"\bintro\b", RegexOptions.IgnoreCase)) return SeqSectionKind.Intro;
        if (Regex.IsMatch(n, @"\bhook\b", RegexOptions.IgnoreCase)) return SeqSectionKind.Hook;
        if (Regex.IsMatch(n, @"\bending\b|\boutro\b|\bend\s*card\b", RegexOptions.IgnoreCase)) return SeqSectionKind.Ending;
        if (Regex.IsMatch(n, @"audience|engagement|cta|call\s*to\s*action|subscribe|like\b|comment", RegexOptions.IgnoreCase)) return SeqSectionKind.AudienceEngagement;
        if (Regex.IsMatch(n, @"\bfootage\b|\bmain\b|\bbody\b|\bstory\b", RegexOptions.IgnoreCase)) return SeqSectionKind.Footage;
        return SeqSectionKind.Other;
    }

    public static List<SeqSection> Of(Sequence seq) => seq.Sections ??= new();

    /// <summary>Minimum span for timeline containers (Intro / Hook are at least 3 s).</summary>
    public static double MinDuration(SeqSectionKind kind) => kind is SeqSectionKind.Intro or SeqSectionKind.Hook ? 3.0 : 1.0 / TimeUtil.Fps;

    public static List<SeqSection> Normalized(IEnumerable<SeqSection> raw, double duration)
    {
        var list = raw.Select(s => s.Clone()).OrderBy(s => s.Start).ToList();
        foreach (var s in list)
        {
            s.Start = Math.Max(0, s.Start);
            double min = MinDuration(s.Kind);
            s.End = Math.Min(duration, Math.Max(s.Start + min, s.End));
        }
        return list;
    }

    /// <summary>Moves a section boundary; keeps neighbours contiguous. Returns false when the move is illegal.</summary>
    public static bool TryResizeBoundary(IList<SeqSection> sections, string sectionId, bool leftEdge, double newTime, double seqEnd)
    {
        var list = sections.OrderBy(s => s.Start).ToList();
        int i = list.FindIndex(s => s.Id == sectionId);
        if (i < 0) return false;
        newTime = Editor.Frame(newTime);
        var s = list[i];
        double min = MinDuration(s.Kind);
        if (leftEdge)
        {
            if (i > 0)
            {
                var prev = list[i - 1];
                double floor = prev.Start + MinDuration(prev.Kind);
                newTime = Math.Clamp(newTime, floor, s.End - min);
                prev.End = newTime;
            }
            else newTime = Math.Clamp(newTime, 0, s.End - min);
            s.Start = newTime;
        }
        else
        {
            if (i + 1 < list.Count)
            {
                var next = list[i + 1];
                double ceil = next.End - MinDuration(next.Kind);
                newTime = Math.Clamp(newTime, s.Start + min, ceil);
                next.Start = newTime;
            }
            else newTime = Math.Clamp(newTime, s.Start + min, seqEnd);
            s.End = newTime;
        }
        return true;
    }

    /// <summary>Slides a container along the timeline without changing its length.</summary>
    public static bool TryMoveSection(IList<SeqSection> sections, string sectionId, double dt, double seqEnd)
    {
        var list = sections.OrderBy(s => s.Start).ToList();
        int i = list.FindIndex(s => s.Id == sectionId);
        if (i < 0) return false;
        var s = list[i];
        double len = s.End - s.Start;
        double min = MinDuration(s.Kind);
        if (len < min - 1e-6) return false;
        if (i > 0)
        {
            var prev = list[i - 1];
            double lo = prev.Start + MinDuration(prev.Kind) - s.Start;
            dt = Math.Max(dt, lo);
        }
        else dt = Math.Max(dt, -s.Start);
        if (i + 1 < list.Count)
        {
            var next = list[i + 1];
            double hi = (next.End - MinDuration(next.Kind)) - s.End;
            dt = Math.Min(dt, hi);
        }
        else dt = Math.Min(dt, seqEnd - s.End);
        if (Math.Abs(dt) < 1e-9) return true;
        s.Start += dt; s.End += dt;
        if (i > 0) list[i - 1].End = s.Start;
        if (i + 1 < list.Count) list[i + 1].Start = s.End;
        return true;
    }

    /// <summary>Build section spans from chapter markers on the active sequence.</summary>
    public static List<SeqSection> FromMarkers(IReadOnlyList<Marker> markers, double duration)
    {
        var ch = markers.Where(m => m.Chapter).OrderBy(m => m.T).ToList();
        if (ch.Count == 0) return new();
        var res = new List<SeqSection>();
        for (int i = 0; i < ch.Count; i++)
        {
            double a = ch[i].T;
            double b = ch[i].Dur > 0 ? Math.Min(duration, a + ch[i].Dur) : i + 1 < ch.Count ? ch[i + 1].T : duration;
            if (b - a < 1.0 / TimeUtil.Fps) continue;
            res.Add(new SeqSection { Kind = GuessKind(ch[i].Name), Start = a, End = b, Label = ch[i].Name.Trim() });
        }
        return res;
    }
}

/// <summary>Section list edits (undoable) on the active sequence.</summary>
public partial class Editor
{
    public List<SeqSection> Sections => SeqSections.Of(seq);
    public event Action? SectionsChanged;
    public void RaiseSections() => Raise(SectionsChanged);
    string SnapSections() => JsonSerializer.Serialize(seq.Sections ?? new List<SeqSection>());

    void LoadSections(string json)
    {
        seq.Sections = JsonSerializer.Deserialize<List<SeqSection>>(json) ?? new();
        Raise(SectionsChanged); Raise(Changed);
    }

    string? pendingSections;

    public void SectionEdit(Action a, string label)
    {
        Commit(); MixEnd(); MarkEnd(); SectionEnd();
        var before = SnapSections();
        a();
        var after = SnapSections();
        if (before != after) Push(new Hist(null, Sections: before, SeqId: seq.Id), label);
        RaiseSections();
    }

    /// <summary>Dragging a section edge or body: one undo step until <see cref="SectionEnd"/>.</summary>
    public void SectionBegin() { Commit(); MixEnd(); MarkEnd(); pendingSections ??= SnapSections(); }

    public void SectionEnd(string label = "Adjust container")
    {
        if (pendingSections != null && pendingSections != SnapSections())
            Push(new Hist(null, Sections: pendingSections, SeqId: seq.Id), label);
        pendingSections = null;
        RaiseSections();
    }

    internal void SectionEndPendingOnly() => pendingSections = null;

    public void RemoveSection(string sectionId, string label = "Remove container")
    {
        SectionEdit(() => seq.Sections?.RemoveAll(s => s.Id == sectionId), label);
    }

    public void SetSections(IReadOnlyList<SeqSection> list, string label = "Timeline sections")
        => SectionEdit(() => seq.Sections = list.Select(s => s.Clone()).ToList(), label);

    public void SyncSectionsFromMarkers(string label = "Sections from markers")
    {
        var built = SeqSections.FromMarkers(Markers, End);
        if (built.Count > 0) SetSections(built, label);
    }

    /// <summary>Razor every unlocked clip that crosses a time (latest times first).</summary>
    public void SplitClipsAtTimes(IEnumerable<double> times, string label = "Split at sections")
    {
        var cuts = times.Select(Frame).Where(t => t > OneFrame && t < End - OneFrame).Distinct().OrderByDescending(t => t).ToList();
        if (cuts.Count == 0) return;
        Edit(() =>
        {
            foreach (var t in cuts)
            {
                var at = Clips.Where(c => Editable(c) && c.Kind is ClipKind.Video or ClipKind.Audio or ClipKind.Image)
                    .Where(c => t > c.Start + Eps && t < c.End - Eps).ToList();
                if (at.Count > 0) CutClips(at, t);
            }
        }, label);
    }

    /// <summary>Writes each section's <see cref="SeqSection.TransitionAfter"/> onto the incoming clip at that boundary.</summary>
    public void ApplySectionTransitions(string label = "Section transitions")
    {
        var list = SeqSections.Normalized(Sections, End).Where(s => s.TransitionAfter != null).OrderBy(s => s.End).ToList();
        if (list.Count == 0) return;
        Edit(() =>
        {
            foreach (var s in list)
            {
                var tr = s.TransitionAfter!.Clone();
                var inc = Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image)
                    .OrderBy(c => c.Start).FirstOrDefault(c => Math.Abs(c.Start - s.End) < 0.5 / TimeUtil.Fps + Eps);
                if (inc != null) inc.TransIn = tr;
            }
        }, label);
    }
}