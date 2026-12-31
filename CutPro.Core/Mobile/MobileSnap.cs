namespace CutPro;

/// <summary>Magnetic snap for the mobile timeline: clip edges, playhead, sentence edges.</summary>
public static class MobileSnap
{
    public const double DefaultWindow = 0.12;

    public static List<double> Points(MobileProject p, bool sentences = true)
    {
        var pts = new List<double> { 0, p.Duration };
        double t = 0;
        foreach (var c in p.Clips)
        {
            pts.Add(t);
            t += c.Duration;
            pts.Add(t);
        }
        foreach (var cap in p.Captions) { pts.Add(cap.Start); pts.Add(cap.End); }
        if (sentences)
            foreach (var w in p.Words)
                if (ShortsScore.EndsSentence(w.Text)) pts.Add(w.End);
        return pts.Distinct().OrderBy(x => x).ToList();
    }

    public static (double time, bool snapped) Snap(double time, IReadOnlyList<double> points, double window = DefaultWindow)
    {
        double best = time, dist = window;
        bool hit = false;
        foreach (var p in points)
        {
            double d = Math.Abs(p - time);
            if (d <= dist) { dist = d; best = p; hit = true; }
        }
        return (best, hit);
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var p = new MobileProject();
        MobileTimeline.AddClip(p, new MobileMedia { Duration = 4, Kind = MobileMediaKind.Video });
        MobileTimeline.AddClip(p, new MobileMedia { Duration = 3, Kind = MobileMediaKind.Video });
        var pts = Points(p, false);
        C("snap points include clip join", pts.Any(x => Math.Abs(x - 4) < 1e-6));
        var (t, snapped) = Snap(4.08, pts, 0.12);
        C("near join snaps", snapped && Math.Abs(t - 4) < 1e-6, $"t={t}");
        var (u, no) = Snap(2.0, pts, 0.12);
        C("far from join stays", !no && Math.Abs(u - 2) < 1e-6);
        return fail;
    }
}
