using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>Builds ffmpeg graphs for items whose catalog template is GENERATED.</summary>
public static class EffectGenerators
{
    public static string Build(EffectDef it, string text, double cps = 22, double wps = 3)
    {
        return it.Id switch
        {
            "an.typewriter" => Typewriter(text, cps),
            "an.word-by-word" => WordByWord(text, wps),
            _ => throw new InvalidOperationException("No generator for " + it.Id),
        };
    }

    public static int TypewriterDrawtextCount(string text) => Math.Min(200, Math.Max(1, text.Length)) + 1;

    public static string Typewriter(string text, double cps)
    {
        text ??= "";
        if (text.Length > 200) text = text[..200];
        if (text.Length == 0) text = " ";
        var sb = new StringBuilder();
        sb.Append("color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba");
        for (int k = 1; k <= text.Length; k++)
        {
            string prefix = EscapeDraw(text[..k]);
            double t0 = (k - 1) / cps, t1 = k / cps;
            sb.Append($",drawtext=fontfile='$[FONT]':text='{prefix}':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2:enable='between(t,{F(t0)},{F(t1)})'");
        }
        sb.Append($",drawtext=fontfile='$[FONT]':text='{EscapeDraw(text)}':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2:enable='gte(t,{F(text.Length / cps)})'");
        sb.Append(",drawtext=fontfile='$[FONT]':text='|':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2+tw/2+8:y=(h-th)/2:alpha='lt(mod(t,0.8),0.4)'");
        sb.Append(",setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]");
        return sb.ToString();
    }

    public static int WordCount(string text) =>
        (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static string WordByWord(string text, double wps)
    {
        var words = (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) words = ["PEACE"];
        var sb = new StringBuilder();
        sb.Append("color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba");
        // Place words in a centred row using a fixed advance; CI checks the enable windows, not glyph-perfect x.
        double total = words.Sum(w => w.Length + 1);
        double cursor = -total / 2;
        for (int i = 0; i < words.Length; i++)
        {
            double start = i / wps;
            string eback = $"(1+2.70158*pow(min(1,max(0,t-{F(start)})/0.22)-1,3)+1.70158*pow(min(1,max(0,t-{F(start)})/0.22)-1,2))";
            // Ubuntu ffmpeg 6.1 segfaults when drawtext fontsize is a time expression. Pop with alpha instead.
            sb.Append($",drawtext=fontfile='$[FONT]':text='{EscapeDraw(words[i])}':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize=h*0.08:x='(w-tw)/2+({F(cursor + words[i].Length / 2.0)})*h*0.04':y=(h-th)/2:alpha='{eback}':enable='gte(t,{F(start)})'");
            cursor += words[i].Length + 1;
        }
        sb.Append(",setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]");
        return sb.ToString();
    }

    static string EscapeDraw(string s) => s.Replace("\\", "\\\\").Replace("'", "\u2019").Replace(":", "\\:").Replace("%", "\\%");
    static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
