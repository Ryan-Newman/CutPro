namespace CutPro;

/// <summary>Peak envelope for a timeline waveform. Values are 0..1.</summary>
public static class MobileWave
{
    public static float[] Peaks(ReadOnlySpan<float> samples, int buckets)
    {
        buckets = Math.Max(1, buckets);
        var peaks = new float[buckets];
        if (samples.Length == 0) return peaks;
        for (int i = 0; i < buckets; i++)
        {
            int a = i * samples.Length / buckets;
            int b = Math.Max(a + 1, (i + 1) * samples.Length / buckets);
            float m = 0;
            for (int s = a; s < b && s < samples.Length; s++)
                m = Math.Max(m, Math.Abs(samples[s]));
            peaks[i] = m;
        }
        float max = peaks.Max();
        if (max > 0)
            for (int i = 0; i < peaks.Length; i++) peaks[i] /= max;
        return peaks;
    }

    public static float[] Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0)
            .ToArray();
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var samples = new float[100];
        samples[10] = 0.5f;
        samples[80] = -1f;
        var peaks = Peaks(samples, 10);
        C("wave buckets", peaks.Length == 10);
        C("wave peak normalized", Math.Abs(peaks.Max() - 1) < 1e-5);
        C("wave quiet bucket", peaks[0] == 0);
        C("wave parse", Parse("0.2,1,0.5").Length == 3);
        return fail;
    }
}
