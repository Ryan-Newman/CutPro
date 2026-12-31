namespace CutPro;

/// <summary>Trim, split, reorder and ripple operations for the mobile one-track timeline.</summary>
public static class MobileTimeline
{
    public const double MinClip = 0.1;

    public static MobileClip AddClip(MobileProject p, MobileMedia media, double? sourceIn = null, double? sourceOut = null)
    {
        if (!p.Media.Contains(media)) p.Media.Add(media);
        double inn = Math.Clamp(sourceIn ?? 0, 0, Math.Max(0, media.Duration));
        double outt = Math.Clamp(sourceOut ?? media.Duration, inn + MinClip, Math.Max(inn + MinClip, media.Duration > 0 ? media.Duration : inn + 3));
        if (media.Kind == MobileMediaKind.Image && media.Duration <= 0) { inn = 0; outt = 3; media.Duration = 3; }
        var clip = new MobileClip { MediaId = media.Id, SourceIn = inn, SourceOut = outt };
        p.Clips.Add(clip);
        return clip;
    }

    public static bool Trim(MobileProject p, string clipId, double sourceIn, double sourceOut)
    {
        var c = p.Clips.FirstOrDefault(x => x.Id == clipId);
        if (c == null) return false;
        var m = p.MediaOf(c);
        double max = m?.Duration > 0 ? m.Duration : Math.Max(sourceOut, c.SourceOut);
        double inn = Math.Clamp(sourceIn, 0, max);
        double outt = Math.Clamp(sourceOut, 0, max);
        if (outt - inn < MinClip) return false;
        c.SourceIn = inn;
        c.SourceOut = outt;
        return true;
    }

    /// <summary>Split the clip under <paramref name="timelineTime"/> at that playhead. Returns the new right-hand clip, or null.</summary>
    public static MobileClip? Split(MobileProject p, double timelineTime)
    {
        var hit = At(p, timelineTime);
        if (hit == null) return null;
        var (clip, local, index) = hit.Value;
        if (local < MinClip || clip.Duration - local < MinClip) return null;
        double cut = clip.SourceIn + local;
        var right = clip.Clone();
        right.Id = Guid.NewGuid().ToString("N");
        right.SourceIn = cut;
        clip.SourceOut = cut;
        p.Clips.Insert(index + 1, right);
        return right;
    }

    public static bool Reorder(MobileProject p, string clipId, int newIndex)
    {
        int i = p.Clips.FindIndex(c => c.Id == clipId);
        if (i < 0) return false;
        newIndex = Math.Clamp(newIndex, 0, p.Clips.Count - 1);
        if (i == newIndex) return true;
        var c = p.Clips[i];
        p.Clips.RemoveAt(i);
        p.Clips.Insert(newIndex, c);
        return true;
    }

    public static bool Move(MobileProject p, string clipId, int delta) 
    {
        int i = p.Clips.FindIndex(c => c.Id == clipId);
        return i >= 0 && Reorder(p, clipId, i + delta);
    }

    public static bool Remove(MobileProject p, string clipId) => p.Clips.RemoveAll(c => c.Id == clipId) > 0;

    /// <summary>Clip at a timeline time: the clip, seconds into that clip, and its index.</summary>
    public static (MobileClip clip, double local, int index)? At(MobileProject p, double timelineTime)
    {
        double t = 0;
        for (int i = 0; i < p.Clips.Count; i++)
        {
            var c = p.Clips[i];
            if (timelineTime < t + c.Duration - 1e-6 || i == p.Clips.Count - 1 && timelineTime <= t + c.Duration + 1e-6)
                return (c, Math.Clamp(timelineTime - t, 0, c.Duration), i);
            t += c.Duration;
        }
        return p.Clips.Count == 0 ? null : (p.Clips[^1], p.Clips[^1].Duration, p.Clips.Count - 1);
    }

    public static double StartOf(MobileProject p, string clipId)
    {
        double t = 0;
        foreach (var c in p.Clips)
        {
            if (c.Id == clipId) return t;
            t += c.Duration;
        }
        return t;
    }

    public static MobileTitle AddTitle(MobileProject p, string text, double start, double duration = 3, string role = "title")
    {
        var title = new MobileTitle { Text = text, Start = Math.Max(0, start), Duration = Math.Max(0.4, duration), Role = role };
        p.Titles.Add(title);
        return title;
    }
}
