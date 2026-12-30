namespace CutPro;

/// <summary>A face in normalised 0…1 media coordinates.</summary>
public readonly record struct FaceBox(double X, double Y, double W, double H, double Score)
{
    public double Cx => X + W / 2;
    public double Cy => Y + H / 2;
    public double Area => Math.Max(0, W) * Math.Max(0, H);
}

/// <summary>Picks the face Auto Reframe should follow, and decides when two faces want the top / bottom layout.</summary>
public static class FaceFollow
{
    /// <summary>Most prominent face: largest area, then score. Empty → null.</summary>
    public static FaceBox? Prominent(IReadOnlyList<FaceBox> faces)
    {
        if (faces.Count == 0) return null;
        return faces.OrderByDescending(f => f.Area).ThenByDescending(f => f.Score).First();
    }

    /// <summary>Follow the active face: nearest centre to the previous pick, else the prominent one.</summary>
    public static FaceBox? Active(IReadOnlyList<FaceBox> faces, FaceBox? previous)
    {
        if (faces.Count == 0) return previous;
        if (previous is not { } prev) return Prominent(faces);
        return faces.OrderBy(f => Dist(f, prev)).ThenByDescending(f => f.Area).First();
    }

    /// <summary>Two faces are "present" when at least two boxes appear on most sampled frames.</summary>
    public static bool TwoFaces(IReadOnlyList<IReadOnlyList<FaceBox>> samples, double minShare = 0.45)
    {
        if (samples.Count == 0) return false;
        int hit = samples.Count(s => s.Count >= 2);
        return hit >= Math.Max(1, (int)Math.Ceiling(samples.Count * minShare));
    }

    /// <summary>Left-to-right order so the top slot gets the left face and the bottom slot the right face (stable).</summary>
    public static (FaceBox a, FaceBox b)? Pair(IReadOnlyList<FaceBox> faces)
    {
        if (faces.Count < 2) return null;
        var ordered = faces.OrderBy(f => f.Cx).Take(2).ToArray();
        return (ordered[0], ordered[1]);
    }

    /// <summary>Normalised x path of the followed face, with saliency fallback samples where no face was found.</summary>
    public static double[] Path(IReadOnlyList<IReadOnlyList<FaceBox>> samples, IReadOnlyList<double>? fallbackX = null)
    {
        var xs = new double[samples.Count];
        FaceBox? prev = null;
        for (int i = 0; i < samples.Count; i++)
        {
            var pick = Active(samples[i], prev);
            if (pick is { } f) { xs[i] = Math.Clamp(f.Cx, 0, 1); prev = f; }
            else if (fallbackX != null && i < fallbackX.Count) xs[i] = fallbackX[i];
            else xs[i] = prev?.Cx ?? 0.5;
        }
        return xs;
    }

    static double Dist(FaceBox a, FaceBox b)
    {
        double dx = a.Cx - b.Cx, dy = a.Cy - b.Cy;
        return dx * dx + dy * dy;
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var small = new FaceBox(0.1, 0.2, 0.1, 0.1, 0.9);
        var big = new FaceBox(0.5, 0.2, 0.3, 0.3, 0.8);
        C("FaceFollow prominent is the largest face", Prominent(new[] { small, big }) is { } p && Math.Abs(p.Cx - big.Cx) < 1e-9);
        var moved = new FaceBox(0.55, 0.22, 0.28, 0.28, 0.85);
        var other = new FaceBox(0.1, 0.2, 0.12, 0.12, 0.99);
        var active = Active(new[] { other, moved }, big);
        C("FaceFollow active face stays with the previous centre", active is { } a && Math.Abs(a.Cx - moved.Cx) < 1e-9);
        var samples = new List<IReadOnlyList<FaceBox>>
        {
            new[] { small, big }, new[] { small, big }, new[] { big }, new[] { small, big },
        };
        C("FaceFollow two faces when most frames have a pair", TwoFaces(samples));
        C("FaceFollow one face is not a pair", !TwoFaces(new List<IReadOnlyList<FaceBox>> { new[] { big }, new[] { big } }));
        var pair = Pair(new[] { big, small });
        C("FaceFollow pair is left then right", pair is { } pr && pr.a.Cx < pr.b.Cx);
        var path = Path(samples, new[] { 0.5, 0.5, 0.5, 0.5 });
        C("FaceFollow path has one x per sample", path.Length == 4 && path[0] > 0.4);
        C("FaceFollow empty sample falls back", Math.Abs(Path(new List<IReadOnlyList<FaceBox>> { Array.Empty<FaceBox>() }, new[] { 0.33 })[0] - 0.33) < 1e-9);
        return fail;
    }
}
