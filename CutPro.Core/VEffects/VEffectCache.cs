namespace CutPro;

/// <summary>
/// Analysis cache for Phase 2 cutout mattes and tracks. MVP stores nothing and never invents a person matte.
/// </summary>
public sealed class VEffectCache
{
    readonly Dictionary<string, byte[]> mattes = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<(double t, double x, double y)>> tracks = new(StringComparer.Ordinal);

    public bool TryMatte(string clipId, double t, out byte[]? bgra)
    {
        bgra = null;
        return mattes.TryGetValue(Key(clipId, t), out bgra);
    }

    public void PutMatte(string clipId, double t, byte[] bgra) => mattes[Key(clipId, t)] = bgra;

    public bool TryTrack(string id, out List<(double t, double x, double y)>? path) => tracks.TryGetValue(id, out path);

    public void PutTrack(string id, List<(double t, double x, double y)> path) => tracks[id] = path;

    public void Clear()
    {
        mattes.Clear();
        tracks.Clear();
    }

    static string Key(string clipId, double t) => clipId + "@" + t.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
}
