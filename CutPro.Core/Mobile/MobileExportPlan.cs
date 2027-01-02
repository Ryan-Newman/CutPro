using System.Globalization;
using System.Text;

namespace CutPro;

/// <summary>
/// Builds an ffmpeg command that concatenates the mobile timeline, crops to 16:9 or 9:16, burns titles/captions and mixes music.
/// Used by Core tests and by any host that can spawn ffmpeg (desktop, CI). Phone apps prefer platform encoders; this plan is the
/// portable description of the same edit.
/// </summary>
public static class MobileExportPlan
{
    static string F(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

    public sealed record Plan(IReadOnlyList<string> Arguments, string FilterGraph, string OutputPath);

    public static Plan Build(MobileProject p, string outputPath, string? fontFile = null, bool burnText = true)
    {
        if (p.Clips.Count == 0) throw new InvalidOperationException("Timeline is empty.");
        int w = p.OutWidth, h = p.OutHeight;
        var args = new List<string> { "-y", "-hide_banner" };
        var filters = new StringBuilder();
        int input = 0;
        var vlabels = new List<string>();
        var alabels = new List<string>();

        foreach (var clip in p.Clips)
        {
            var m = p.MediaOf(clip) ?? throw new InvalidOperationException("Clip is missing its media.");
            if (m.Kind == MobileMediaKind.Image)
            {
                args.AddRange(new[] { "-loop", "1", "-t", F(clip.Duration), "-i", m.Path });
            }
            else
            {
                args.AddRange(new[] { "-ss", F(clip.SourceIn), "-t", F(clip.Duration), "-i", m.Path });
            }
            var crop = MobileReframe.CoverCrop(Math.Max(2, m.Width), Math.Max(2, m.Height), w, h, clip.Pan);
            // scale to cover, then crop with pan
            filters.Append(CultureInfo.InvariantCulture,
                $"[{input}:v]scale={w}:{h}:force_original_aspect_ratio=increase,crop={w}:{h}:(iw-{w})/2+({F(clip.Pan)}/200)*(iw-{w}):(ih-{h})/2,setsar=1,fps={F(p.Fps)},format=yuv420p[v{input}];");
            if (m.HasAudio && m.Kind != MobileMediaKind.Image)
                filters.Append(CultureInfo.InvariantCulture, $"[{input}:a]aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,atrim=0:{F(clip.Duration)},asetpts=PTS-STARTPTS[a{input}];");
            else
                filters.Append(CultureInfo.InvariantCulture, $"anullsrc=r=48000:cl=stereo,atrim=0:{F(clip.Duration)},asetpts=PTS-STARTPTS[a{input}];");
            vlabels.Add($"[v{input}]");
            alabels.Add($"[a{input}]");
            input++;
            _ = crop;
        }

        int n = p.Clips.Count;
        for (int i = 0; i < n; i++) filters.Append(vlabels[i]).Append(alabels[i]);
        filters.Append(CultureInfo.InvariantCulture, $"concat=n={n}:v=1:a=1[vcat][acat];");

        string vlast = "vcat";
        int overlay = 0;
        string? font = fontFile != null && File.Exists(fontFile) ? fontFile.Replace("\\", "/").Replace(":", "\\:") : null;
        foreach (var title in burnText ? p.Titles : Enumerable.Empty<MobileTitle>())
        {
            string text = EscapeDraw(title.Text);
            string y = title.Role == "caption" ? $"(h-text_h)*0.82" : $"(h-text_h)*0.18";
            string fontPart = font != null ? $":fontfile='{font}'" : "";
            filters.Append(CultureInfo.InvariantCulture,
                $"[{vlast}]drawtext=text='{text}'{fontPart}:fontsize={(p.Vertical ? 56 : 48)}:fontcolor=0xF0D05A:borderw=3:bordercolor=black:x=(w-text_w)/2:y={y}:enable='between(t,{F(title.Start)},{F(title.Start + title.Duration)})'[vt{overlay}];");
            vlast = $"vt{overlay}";
            overlay++;
        }
        foreach (var cap in burnText ? p.Captions : Enumerable.Empty<MobileCaption>())
        {
            string text = EscapeDraw(cap.Text);
            string fontPart = font != null ? $":fontfile='{font}'" : "";
            filters.Append(CultureInfo.InvariantCulture,
                $"[{vlast}]drawtext=text='{text}'{fontPart}:fontsize={(p.Vertical ? 44 : 36)}:fontcolor=white:borderw=3:bordercolor=black:x=(w-text_w)/2:y=(h-text_h)*0.86:enable='between(t,{F(cap.Start)},{F(cap.End)})'[vc{overlay}];");
            vlast = $"vc{overlay}";
            overlay++;
        }

        string alast = "acat";
        if (p.Music != null && p.MediaOf(p.Music.MediaId) is { } music)
        {
            args.AddRange(new[] { "-stream_loop", p.Music.Loop ? "-1" : "0", "-i", music.Path });
            int mi = input;
            filters.Append(CultureInfo.InvariantCulture,
                $"[{mi}:a]aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,volume={F(p.Music.Volume)},atrim=0:{F(p.Duration)},asetpts=PTS-STARTPTS[amus];");
            filters.Append("[acat][amus]amix=inputs=2:duration=first:dropout_transition=0[amix];");
            alast = "amix";
        }

        filters.Append($"[{vlast}]null[vout];[{alast}]anull[aout]");
        string graph = filters.ToString();
        args.AddRange(new[] { "-filter_complex", graph, "-map", "[vout]", "-map", "[aout]" });
        DesktopVideoEncoder.AddH264(args, "6M");
        if (!OperatingSystem.IsMacOS())
            args.AddRange(new[] { "-preset", "veryfast", "-crf", "20" });
        args.AddRange(new[] { "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", "-t", F(Math.Max(0.1, p.Duration)), outputPath });
        return new Plan(args, graph, outputPath);
    }

    static string EscapeDraw(string text) =>
        text.Replace("\\", "\\\\").Replace("'", "\\'").Replace(":", "\\:").Replace("%", "\\%");
}
