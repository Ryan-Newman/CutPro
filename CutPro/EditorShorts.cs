using System.Text.Json;

namespace CutPro;

/// <summary>Creates vertical Short sequences from a time range of the active sequence (clips trimmed, object masks copied).</summary>
public partial class Editor
{
    /// <summary>One new sequence per plan entry (1080×1920 Fill by default), clips copied from [t0, t1). One undo step.</summary>
    public List<Sequence> CreateShortSequences(IReadOnlyList<(double t0, double t1, string baseName)> plans, SeqFormat fmt)
    {
        if (plans.Count == 0) return new();
        var made = new List<Sequence>();
        ProjEdit(() =>
        {
            int n = 0;
            foreach (var (t0, t1, baseName) in plans)
            {
                double a = Frame(t0), b = Frame(t1);
                if (b - a < OneFrame) continue;
                var S = new Sequence { Name = FreeName(baseName), SeqW = fmt.OutW, SeqH = fmt.OutH, SeqFps = fmt.Fps, Reframe = fmt.Reframe };
                seq.CopyLayout(S);
                var links = new Dictionary<string, string>();
                foreach (var c in Clips.Where(c => !TrackOff[c.Track] && c.End > a + Eps && c.Start < b - Eps).OrderBy(c => c.Track).ThenBy(c => c.Start))
                {
                    if (MediaOf(c) is { } m && !CanAdd(m)) continue;
                    double clipA = Math.Max(c.Start, a), clipB = Math.Min(c.End, b);
                    var x = JsonSerializer.Deserialize<Clip>(JsonSerializer.Serialize(c))!;
                    x.Id = NewId();
                    x.Start = Frame(clipA - a);
                    x.In = TimeMap.Src(c, clipA);
                    x.Dur = Math.Max(OneFrame, Frame(clipB - clipA));
                    if (clipA > c.Start + Eps) x.TransIn = null;
                    if (clipB < c.End - Eps) x.TransOut = null;
                    if (x.LinkId != null) x.LinkId = links.TryGetValue(x.LinkId, out var l) ? l : links[x.LinkId] = NewId();
                    foreach (var mask in x.Masks)
                    {
                        var nid = NewId();
                        if (MaskTracks.TryGetValue(mask.Id, out var tr)) { var copy = new MaskTrack(); copy.Load(tr.Save()); MaskTracks[nid] = copy; }
                        mask.Id = nid;
                    }
                    S.Clips.Add(x);
                }
                if (S.Clips.Count == 0) continue;
                Sequences.Insert(Sequences.IndexOf(seq) + 1 + n, S);
                n++;
                made.Add(S);
            }
        }, "Auto-create Shorts");
        return made;
    }
}