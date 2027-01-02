using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CutPro;

public sealed class EffectLintIssue
{
    public string Id { get; set; } = "";
    public string Message { get; set; } = "";
}

/// <summary>Token substitution, lint, generators and text wrap for ffmpeg templates.</summary>
public static class EffectTemplate
{
    public static readonly HashSet<string> Forbidden = new(StringComparer.Ordinal)
    {
        "eq","boxblur","perspective","frei0r","subtitles","ass","hqdn3d","smartblur","zscale","delogo","colormatrix",
        "super2xsai","stereo3d","pp","spp","uspp","fspp","pp7","mpdecimate","owdenoise","sab","cover_rect","find_rect",
        "vaguedenoiser","signature","tinterlace","pullup","phase","repeatfields","mptestsrc","lensfun","vidstabdetect",
        "vidstabtransform","ocr","frei0r_src","interlace","kerndeint","mcdeint","nnedi","w3fdif","qp","geq_gpl",
    };

    static readonly Regex Token = new(@"\$\[(\w+)\]", RegexOptions.Compiled);

    public static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "W","H","FPS","W2","H2","W3","H3","W4","H4","AT","LEN","HL","D","OFF","HD","D4","D6",
        "fin","fout","FOUTST","FONT","FONT2","SYMFONT","TF1","TF2","LUTDIR","LS","din",
    };

    public static Dictionary<string, string> Defaults(EffectDef it, int w, int h, double fps, double clipDur, string lutDir, string tf1, string tf2)
    {
        var vals = new Dictionary<string, string>(StringComparer.Ordinal);
        void N(string k, double v) => vals[k] = v.ToString("0.####", CultureInfo.InvariantCulture);
        N("W", w); N("H", h); N("FPS", fps);
        N("W2", w / 2); N("H2", h / 2); N("W3", w / 3); N("H3", h / 3); N("W4", w / 4); N("H4", h / 4);
        N("LS", Math.Round(h * 0.012));
        vals["LUTDIR"] = FfPath(lutDir);
        vals["TF1"] = FfPath(tf1);
        vals["TF2"] = FfPath(tf2);
        string font = it.Fonts != null && it.Fonts.TryGetValue("FONT", out var f) ? f : "Anton";
        string font2 = it.Fonts != null && it.Fonts.TryGetValue("FONT2", out var f2) ? f2 : "Montserrat-Bold";
        vals["FONT"] = FfPath(EffectLibrary.FontPath(font));
        vals["FONT2"] = FfPath(EffectLibrary.FontPath(font2));
        vals["SYMFONT"] = FfPath(EffectLibrary.FontPath("Noto Sans Symbols 2"));
        foreach (var p in it.Params)
        {
            if (p.Type == "color")
            {
                string hex = p.DefaultText("#F0D05A").TrimStart('#');
                vals[p.Key] = "0x" + hex;
            }
            else if (p.Type == "text") vals[p.Key] = p.DefaultText();
            else N(p.Key, p.DefaultNumber());
        }
        if (!vals.ContainsKey("AT")) N("AT", 0.5);
        if (!vals.ContainsKey("LEN")) N("LEN", it.DurationDefault ?? 1.0);
        double len = double.Parse(vals["LEN"], CultureInfo.InvariantCulture);
        N("HL", Math.Round(len / 2, 4));
        if (!vals.ContainsKey("din")) N("din", 0.45);
        if (!vals.ContainsKey("fin")) N("fin", 0.35);
        if (!vals.ContainsKey("fout")) N("fout", 0.35);
        double fout = double.Parse(vals["fout"], CultureInfo.InvariantCulture);
        N("FOUTST", Math.Round(len - fout, 4));
        if (vals.TryGetValue("D", out var ds))
        {
            double d = double.Parse(ds, CultureInfo.InvariantCulture);
            N("OFF", Math.Round(clipDur - d, 3));
            N("HD", Math.Round(d / 2, 4));
            N("D4", Math.Round(d * 0.4, 4));
            N("D6", Math.Round(d * 0.6, 4));
        }
        return vals;
    }

    public static string Substitute(string template, IReadOnlyDictionary<string, string> vals)
    {
        var missing = new List<string>();
        string g = Token.Replace(template, m =>
        {
            string k = m.Groups[1].Value;
            if (vals.TryGetValue(k, out var v)) return v;
            missing.Add(k);
            return m.Value;
        });
        if (missing.Count > 0)
            throw new InvalidOperationException("Unknown template tokens: " + string.Join(", ", missing.Distinct()));
        return g;
    }

    public static List<string> FiltersIn(string graph)
    {
        var stripped = Regex.Replace(graph, "'[^']*'", "''");
        var names = new List<string>();
        foreach (var part in Regex.Split(stripped, "[;,]"))
        {
            var p = Regex.Replace(part, @"^\s*(\[[^\]]*\]\s*)*", "");
            var m = Regex.Match(p, @"([a-z0-9_]+)");
            if (m.Success) names.Add(m.Groups[1].Value);
        }
        return names;
    }

    public static List<EffectLintIssue> Lint(EffectDef it)
    {
        var issues = new List<EffectLintIssue>();
        string g = it.IsGenerated ? EffectGenerators.Build(it, "PEACE, BE STILL") : it.Ffmpeg;
        foreach (var f in FiltersIn(g))
            if (Forbidden.Contains(f))
                issues.Add(new() { Id = it.Id, Message = "GPL/libass-only filter: " + f });
        if (Regex.IsMatch(g, @"\bst\(|\bld\(") && g.Contains("xfade"))
            issues.Add(new() { Id = it.Id, Message = "xfade expression uses st(/ld(" });
        foreach (var chain in g.Split(';'))
        {
            bool rgbaLayer = chain.Contains("format=rgba") || Regex.IsMatch(chain, @"c=black@0([:,\[]|$)");
            if (!rgbaLayer) continue;
            foreach (Match m in Regex.Matches(chain, @"drawbox=[^,]+|drawgrid=[^,]+"))
            {
                if (!m.Value.Contains("replace=1"))
                    issues.Add(new() { Id = it.Id, Message = "drawbox/drawgrid on an RGBA layer needs replace=1" });
            }
        }
        if (Regex.IsMatch(g, @"blend=all_mode=(screen|lighten)") && !g.Contains("format=gbrp"))
            issues.Add(new() { Id = it.Id, Message = "screen/lighten blend needs format=gbrp" });
        try
        {
            var dummy = Defaults(it, 540, 960, 30, 3, "luts", "t1.txt", "t2.txt");
            foreach (var p in it.Params) dummy.TryAdd(p.Key, "0");
            Substitute(g, dummy);
        }
        catch (Exception ex)
        {
            issues.Add(new() { Id = it.Id, Message = ex.Message });
        }
        return issues;
    }

    /// <summary>Wrap text so each line fits <paramref name="maxWidth"/> using a simple em estimate.
    /// When a font file is available the estimate uses average glyph width 0.55 em, which keeps verse cards inside the box.</summary>
    public static string Wrap(string text, double fontSize, double maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0) return text ?? "";
        double em = Math.Max(1, fontSize * 0.55);
        int maxChars = Math.Max(4, (int)Math.Floor(maxWidth / em));
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            if (raw.Length <= maxChars) { lines.Add(raw); continue; }
            var words = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cur = new StringBuilder();
            foreach (var w in words)
            {
                if (cur.Length == 0) { cur.Append(w); continue; }
                if (cur.Length + 1 + w.Length <= maxChars) { cur.Append(' ').Append(w); }
                else { lines.Add(cur.ToString()); cur.Clear(); cur.Append(w); }
            }
            if (cur.Length > 0) lines.Add(cur.ToString());
        }
        return string.Join('\n', lines);
    }

    /// <summary>ffmpeg filter paths use forward slashes, and a Windows drive colon must be escaped.</summary>
    public static string FfPath(string path) => path.Replace('\\', '/').Replace(":", "\\:");

    public static string WideTrack(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return string.Join('\u2009', text.ToCharArray());
    }
}
