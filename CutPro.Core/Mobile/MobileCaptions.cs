using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>Caption helpers for the mobile editor: SRT import/export and placing Whisper segments on the timeline.</summary>
public static class MobileCaptions
{
    public static List<MobileCaption> FromSegments(IEnumerable<(double start, double end, string text)> segments)
    {
        var list = new List<MobileCaption>();
        foreach (var s in segments)
        {
            var text = (s.text ?? "").Trim();
            if (text.Length == 0) continue;
            double a = Math.Max(0, s.start), b = Math.Max(a + 0.4, s.end);
            list.Add(new MobileCaption { Start = a, End = b, Text = text });
        }
        return list;
    }

    public static string ToSrt(IEnumerable<MobileCaption> cues)
    {
        var sb = new StringBuilder();
        int n = 1;
        foreach (var c in cues.OrderBy(x => x.Start))
        {
            sb.Append(n++).Append('\n');
            sb.Append(Stamp(c.Start)).Append(" --> ").Append(Stamp(c.End)).Append('\n');
            sb.Append(c.Text.Trim()).Append("\n\n");
        }
        return sb.ToString();
    }

    public static List<MobileCaption> ParseSrt(string srt)
    {
        var list = new List<MobileCaption>();
        var blocks = srt.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (var block in blocks)
        {
            var lines = block.Split('\n');
            int i = 0;
            if (i < lines.Length && int.TryParse(lines[i].Trim(), out _)) i++;
            if (i >= lines.Length) continue;
            var arrow = lines[i].Split("-->");
            if (arrow.Length != 2) continue;
            if (!TryStamp(arrow[0], out var a) || !TryStamp(arrow[1], out var b)) continue;
            var text = string.Join(" ", lines.Skip(i + 1)).Trim();
            if (text.Length == 0) continue;
            list.Add(new MobileCaption { Start = a, End = Math.Max(a + 0.2, b), Text = text });
        }
        return list;
    }

    public static MobileCaption? At(IEnumerable<MobileCaption> cues, double t) =>
        cues.FirstOrDefault(c => t >= c.Start && t < c.End);

    static string Stamp(double t)
    {
        if (t < 0) t = 0;
        int ms = (int)Math.Round(t * 1000);
        int h = ms / 3_600_000; ms %= 3_600_000;
        int m = ms / 60_000; ms %= 60_000;
        int s = ms / 1000; ms %= 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{h:00}:{m:00}:{s:00},{ms:000}");
    }

    static bool TryStamp(string s, out double t)
    {
        t = 0;
        s = s.Trim().Replace(',', '.');
        var p = s.Split(':');
        if (p.Length != 3) return false;
        if (!double.TryParse(p[0], CultureInfo.InvariantCulture, out var h)) return false;
        if (!double.TryParse(p[1], CultureInfo.InvariantCulture, out var m)) return false;
        if (!double.TryParse(p[2], CultureInfo.InvariantCulture, out var sec)) return false;
        t = h * 3600 + m * 60 + sec;
        return true;
    }
}
