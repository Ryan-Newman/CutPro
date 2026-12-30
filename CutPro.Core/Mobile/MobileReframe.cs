namespace CutPro;

/// <summary>9:16 Fill crop and a cheap on-device auto-reframe: pick the pan that keeps the busiest columns in frame.</summary>
public static class MobileReframe
{
    /// <summary>Pan (−100…100) that centres a subject at normalised x (0..1) when a picture of width <paramref name="srcW"/> fills a frame of width <paramref name="frameW"/>.</summary>
    public static double PanFor(double cx, double srcW, double frameW)
    {
        if (srcW <= frameW + 0.5) return 0;
        return Math.Clamp(200 * srcW * (cx - 0.5) / (srcW - frameW), -100, 100);
    }

    /// <summary>Crop rectangle (x, y, w, h) of a source frame scaled to cover the output, then panned.</summary>
    public static (int x, int y, int w, int h) CoverCrop(int srcW, int srcH, int outW, int outH, double pan)
    {
        if (srcW <= 0 || srcH <= 0) return (0, 0, outW, outH);
        double scale = Math.Max(outW / (double)srcW, outH / (double)srcH);
        double scaledW = srcW * scale, scaledH = srcH * scale;
        double maxX = Math.Max(0, scaledW - outW), maxY = Math.Max(0, scaledH - outH);
        double x = maxX * (0.5 + pan / 200.0);
        double y = maxY * 0.5;
        return ((int)Math.Round(x), (int)Math.Round(y), outW, outH);
    }

    /// <summary>Subject x (0..1) from a grayscale or RGB buffer: column energy of luma edges, biased toward the centre.</summary>
    public static double SubjectX(ReadOnlySpan<byte> pixels, int width, int height, int stride, int channels)
    {
        if (width < 4 || height < 4 || pixels.Length < stride * height) return 0.5;
        var col = new double[width];
        for (int y = 1; y < height - 1; y++)
        {
            int row = y * stride;
            for (int x = 1; x < width - 1; x++)
            {
                int i = row + x * channels;
                int l = Luma(pixels, i);
                int dx = Math.Abs(l - Luma(pixels, i + channels));
                int dy = Math.Abs(l - Luma(pixels, i + stride));
                col[x] += dx + dy;
            }
        }
        double best = 0, bestX = width / 2.0, sum = 0, wsum = 0;
        for (int x = 0; x < width; x++)
        {
            double w = col[x] * (1.0 - 0.25 * Math.Abs(x / (double)(width - 1) - 0.5) * 2);
            sum += w; wsum += w * x;
            if (w > best) { best = w; bestX = x; }
        }
        double cx = sum > 1 ? wsum / sum : bestX;
        return Math.Clamp(cx / Math.Max(1, width - 1), 0.05, 0.95);
    }

    static int Luma(ReadOnlySpan<byte> p, int i)
    {
        if (i + 2 < p.Length) return (p[i] * 3 + p[i + 1] * 6 + p[i + 2]) / 10;
        return i < p.Length ? p[i] : 0;
    }

    /// <summary>Apply auto-reframe pans using a per-clip subject x (0..1). Missing values stay centred.</summary>
    public static void Apply(MobileProject p, IReadOnlyDictionary<string, double>? subjectX = null)
    {
        if (!p.Vertical) return;
        foreach (var c in p.Clips)
        {
            var m = p.MediaOf(c);
            if (m == null || m.Width <= 0 || m.Height <= 0) { c.Pan = 0; continue; }
            double cx = 0.5;
            if (p.AutoReframe && subjectX != null && subjectX.TryGetValue(c.Id, out var s)) cx = s;
            // After covering 1080×1920, the scaled width is srcW * max(1080/srcW, 1920/srcH)
            double scale = Math.Max(p.OutWidth / (double)m.Width, p.OutHeight / (double)m.Height);
            c.Pan = PanFor(cx, m.Width * scale, p.OutWidth);
        }
    }
}
