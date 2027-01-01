using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CutPro;

/// <summary>A caption cue with timeline times in seconds. Shared by WPF Captioning and the Avalonia shell.</summary>
public sealed record CaptionCue(double Start, double End, string Text);

/// <summary>SRT / WebVTT read and write. Layout, Whisper and title placement stay in the editor; this is the portable file layer.</summary>
public static class CaptionIo
{
    public static string ToSrt(IEnumerable<CaptionCue> cues)
    {
        var sb = new StringBuilder();
        int i = 1;
        foreach (var c in cues)
        {
            sb.Append(i++).Append('\n');
            sb.Append(Stamp(c.Start, ',')).Append(" --> ").Append(Stamp(c.End, ',')).Append('\n');
            sb.Append(c.Text.Replace("\r", "")).Append("\n\n");
        }
        return sb.ToString();
    }

    public static string ToVtt(IEnumerable<CaptionCue> cues)
    {
        var sb = new StringBuilder("WEBVTT\n\n");
        foreach (var c in cues)
        {
            sb.Append(Stamp(c.Start, '.')).Append(" --> ").Append(Stamp(c.End, '.')).Append('\n');
            sb.Append(c.Text.Replace("\r", "")).Append("\n\n");
        }
        return sb.ToString();
    }

    public static List<CaptionCue> Parse(string text)
    {
        var cues = new List<CaptionCue>();
        if (string.IsNullOrWhiteSpace(text)) return cues;
        var rx = new Regex(@"(\d{1,2}:)?(\d{1,2}):(\d{1,2})[.,](\d{1,3})\s*-->\s*(\d{1,2}:)?(\d{1,2}):(\d{1,2})[.,](\d{1,3})", RegexOptions.Compiled);
        var blocks = Regex.Split(text.Replace("\r\n", "\n"), @"\n\s*\n");
        foreach (var block in blocks)
        {
            var lines = block.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0 && !l.Equals("WEBVTT", StringComparison.OrdinalIgnoreCase)).ToList();
            int at = lines.FindIndex(l => rx.IsMatch(l));
            if (at < 0) continue;
            var m = rx.Match(lines[at]);
            double a = T(m, 1), b = T(m, 5);
            string body = string.Join("\n", lines.Skip(at + 1));
            if (body.Length == 0 || b <= a) continue;
            cues.Add(new CaptionCue(a, b, body));
        }
        return cues;

        static double T(Match m, int g) =>
            (m.Groups[g].Success && m.Groups[g].Value.Length > 0 ? int.Parse(m.Groups[g].Value.TrimEnd(':'), CultureInfo.InvariantCulture) * 3600 : 0)
            + int.Parse(m.Groups[g + 1].Value, CultureInfo.InvariantCulture) * 60
            + int.Parse(m.Groups[g + 2].Value, CultureInfo.InvariantCulture)
            + int.Parse(m.Groups[g + 3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture) / 1000.0;
    }

    static string Stamp(double t, char ms)
    {
        if (t < 0) t = 0;
        int h = (int)(t / 3600), m = (int)(t / 60) % 60, s = (int)t % 60, milli = (int)Math.Round((t - Math.Floor(t)) * 1000);
        if (milli == 1000) { milli = 0; s++; }
        return $"{h:00}:{m:00}:{s:00}{ms}{milli:000}";
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var src = new[] { new CaptionCue(1.5, 3.25, "Peace, be still"), new CaptionCue(12.0, 14.0, "Quiet!") };
        var srt = ToSrt(src);
        var back = Parse(srt);
        One("SRT round trip count", back.Count == 2, $"n={back.Count}");
        One("SRT round trip text", back.Count == 2 && back[0].Text == "Peace, be still" && back[1].Text == "Quiet!");
        One("SRT round trip times", back.Count == 2 && Math.Abs(back[0].Start - 1.5) < 0.002 && Math.Abs(back[0].End - 3.25) < 0.002);
        var vtt = Parse(ToVtt(src));
        One("VTT round trip", vtt.Count == 2 && vtt[1].Text == "Quiet!");
        return fail;
    }
}
