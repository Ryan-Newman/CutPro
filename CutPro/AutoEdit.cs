using System.Windows;
using System.Windows.Controls;

namespace CutPro;

/// <summary>Automatic rough cut levels for talking-head and viral-style timelines.</summary>
public enum AutoEditLevel { Low, Medium, High }

public static class AutoEditEngine
{
    /// <summary>Applies the chosen level on the active sequence (one or more undo steps). Optional <paramref name="scope"/> limits edits to that clip's span.</summary>
    public static async Task ApplyAsync(MainWindow win, Editor ed, AutoEditLevel level, ContentInfo? info, IProgress<string>? status, CancellationToken ct, Clip? scope = null)
    {
        double rangeA = scope?.Start ?? 0;
        double rangeB = scope?.End ?? ed.End;
        if (rangeB - rangeA < 0.5) return;

        bool whisperMissing = !Whisper.Present;
        info ??= win.LastAnalysis;
        if (info == null || !info.HasSpeech)
        {
            if (Whisper.Present)
            {
                status?.Report("Listening for speech (Whisper)…");
                info = await Analyzer.AnalyzeAsync(ed, win.ProjectTitle, new Progress<(double p, string what)>(x => status?.Report(x.what)), ct, models: true);
                win.LastAnalysis = info;
            }
            else if (level >= AutoEditLevel.Medium)
                status?.Report("Speech model not installed — jump cuts use audio only; hook lines need Whisper for captions.");
        }

        bool hasSpeech = info?.HasSpeech == true;
        var words = hasSpeech ? Transcript.Of(ed) : new List<Transcript.TWord>();
        bool scoped = scope != null;
        double spanBefore = ContentSpanSeconds(ed, scope, rangeA, rangeB);

        // ---- cuts / removals (keep conversation; jump-cut pauses only) ----
        status?.Report("Tightening pacing…");
        var ranges = await CollectRemovalRangesAsync(ed, scope, rangeA, rangeB, level, hasSpeech, words, ct).ConfigureAwait(true);
        ranges = FilterRemovalRanges(ed, scope, rangeA, rangeB, ranges, level, hasSpeech);
        if (ranges.Count > 0)
            ed.RemoveRanges(ranges, scoped ? "Auto-edit clip: tighten" : level == AutoEditLevel.Low ? "Auto-edit: trim pauses" : "Auto-edit: tighten pauses");

        MergeTouchingClips(ed, scope, rangeA, rangeB);
        CloseLeadingGap(ed, rangeA);
        ClampClipTransitions(ed, rangeA, rangeB);

        double keptRatio = ContentSpanSeconds(ed, scope, rangeA, rangeB) / Math.Max(0.5, spanBefore);
        if (!hasSpeech && keptRatio < 0.55)
            status?.Report("Kept more of the clip — without Whisper, only long pauses and gaps were trimmed.");

        // ---- containers ----
        status?.Report("Laying out containers…");
        rangeB = scope?.End ?? ed.End;
        var sections = BuildSections(ed, rangeA, rangeB, level);
        ed.SplitClipsAtTimes(sections.SelectMany(s => new[] { s.Start, s.End }).Distinct(), scoped ? "Auto-edit clip: container cuts" : "Auto-edit: container cuts");
        ed.SetSections(sections, scoped ? "Auto-edit clip: sections" : "Auto-edit: sections");

        if (level >= AutoEditLevel.Medium)
        {
            status?.Report("Adding transitions…");
            ApplyJumpCutTransitions(ed, rangeA, rangeB, level);
            ApplySectionTransitions(ed, sections, level);
            ed.ApplySectionTransitions();
        }

        if (level >= AutoEditLevel.Medium)
            ApplyPatternHooks(ed, sections, info, level, rangeA, rangeB, hasSpeech);
        if (level >= AutoEditLevel.High)
        {
            ApplyShortStructureGraphics(ed, info, sections, rangeA, rangeB, hasSpeech, status);
            await ApplyIntroFromClipAsync(win, ed, info, scope, rangeA, status, ct, whisperMissing).ConfigureAwait(true);
        }
        else if (level >= AutoEditLevel.Medium)
            ApplyColdOpenHook(ed, sections, info, hasSpeech, level);

        if (whisperMissing && !hasSpeech)
            status?.Report("Done — install Whisper (speech model) for transcript hooks and pop captions.");
    }

    const double Eps = 1.0 / 1200;
    static double MinPiece => Math.Max(0.4, 12.0 / TimeUtil.Fps);

    static double ContentSpanSeconds(Editor ed, Clip? scope, double a, double b)
    {
        var clips = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && c.End > a && c.Start < b);
        if (scope != null)
            clips = clips.Where(c => c.Id == scope.Id || (scope.LinkId != null && c.LinkId == scope.LinkId));
        return clips.Sum(c => Math.Min(c.End, b) - Math.Max(c.Start, a));
    }

    static async Task<List<(double A, double B)>> CollectRemovalRangesAsync(Editor ed, Clip? scope, double rangeA, double rangeB, AutoEditLevel level,
        bool hasSpeech, IReadOnlyList<Transcript.TWord> words, CancellationToken ct)
    {
        var ranges = new List<(double A, double B)>();
        if (hasSpeech && words.Count > 0)
        {
            double longer = level == AutoEditLevel.Low ? 1.1 : level == AutoEditLevel.Medium ? 0.85 : 0.7;
            double keep = level == AutoEditLevel.Low ? 0.32 : level == AutoEditLevel.Medium ? 0.24 : 0.2;
            ranges.AddRange(Transcript.Pauses(words, longer, keep).Where(r => r.A >= rangeA - Eps && r.B <= rangeB + Eps));
        }
        double gapMin = level == AutoEditLevel.Low ? 0.85 : 0.45;
        ranges.AddRange(SilenceRangesFromClips(ed, rangeA, rangeB, gapMin));
        ranges.AddRange(await AudioSilenceRangesAsync(ed, scope, level, hasSpeech, ct).ConfigureAwait(false));
        if (level == AutoEditLevel.Low)
            ranges.AddRange(SceneThinRanges(ed, scope, rangeA, rangeB, ct));
        return MergeRanges(ranges.Where(r => r.B - r.A >= MinPiece / 2).ToList());
    }

    /// <summary>Keeps a watchable amount of source: no frame-long pieces and a cap on how much can be removed.</summary>
    static List<(double A, double B)> FilterRemovalRanges(Editor ed, Clip? scope, double rangeA, double rangeB,
        List<(double A, double B)> ranges, AutoEditLevel level, bool hasSpeech)
    {
        double span = Math.Max(1, rangeB - rangeA);
        double maxRemoveFrac = hasSpeech
            ? level switch { AutoEditLevel.Low => 0.18, AutoEditLevel.Medium => 0.28, _ => 0.35 }
            : level switch { AutoEditLevel.Low => 0.08, AutoEditLevel.Medium => 0.12, _ => 0.18 };
        double maxRemove = span * maxRemoveFrac;
        ranges = ranges.OrderBy(r => r.A).ToList();
        var kept = new List<(double A, double B)>();
        double removed = 0;
        foreach (var r in ranges)
        {
            double len = r.B - r.A;
            if (len < MinPiece * 0.9) continue;
            if (!SafeRemoval(ed, scope, rangeA, rangeB, r, MinPiece)) continue;
            if (removed + len > maxRemove) continue;
            kept.Add(r);
            removed += len;
        }
        return MergeRanges(kept);
    }

    static bool SafeRemoval(Editor ed, Clip? scope, double rangeA, double rangeB, (double A, double B) cut, double minPiece)
    {
        var v1 = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && c.End > rangeA && c.Start < rangeB);
        if (scope != null)
            v1 = v1.Where(c => c.Id == scope.Id || (scope.LinkId != null && c.LinkId == scope.LinkId));
        foreach (var c in v1)
        {
            if (cut.B <= c.Start + Eps || cut.A >= c.End - Eps) continue;
            double left = Math.Max(c.Start, cut.A) - c.Start;
            double right = c.End - Math.Min(c.End, cut.B);
            if (cut.A > c.Start + Eps && left < minPiece) return false;
            if (cut.B < c.End - Eps && right < minPiece) return false;
        }
        return true;
    }

    static List<(double A, double B)> MergeRanges(List<(double A, double B)> raw)
    {
        var list = raw.Select(r => (A: Math.Max(0, r.A), B: Math.Max(r.A, r.B))).OrderBy(r => r.A).ToList();
        if (list.Count == 0) return list;
        var merged = new List<(double, double)> { list[0] };
        foreach (var r in list.Skip(1))
        {
            var last = merged[^1];
            if (r.A <= last.Item2 + 0.05) merged[^1] = (last.Item1, Math.Max(last.Item2, r.B));
            else merged.Add(r);
        }
        return merged;
    }

    static void MergeTouchingClips(Editor ed, Clip? scope, double rangeA, double rangeB)
    {
        ed.Edit(() =>
        {
            var v1 = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video).OrderBy(c => c.Start).ToList();
            if (scope != null)
                v1 = v1.Where(c => c.Id == scope.Id || (scope.LinkId != null && c.LinkId == scope.LinkId)).OrderBy(c => c.Start).ToList();
            for (int i = 0; i < v1.Count - 1;)
            {
                var a = v1[i]; var b = v1[i + 1];
                if (a.MediaId == b.MediaId && Math.Abs(a.End - b.Start) < Eps
                    && Math.Abs((a.In + a.Dur) - b.In) < Eps + 0.02 && a.Speed == b.Speed && a.Reverse == b.Reverse && !a.Hold && !b.Hold)
                {
                    foreach (var x in ed.Linked(b)) x.Start = a.Start;
                    a.Dur += b.Dur;
                    foreach (var x in ed.Linked(b)) ed.Clips.Remove(x);
                    v1.RemoveAt(i + 1);
                    continue;
                }
                i++;
            }
        }, "Auto-edit: merge clips");
    }

    static void CloseLeadingGap(Editor ed, double anchor)
    {
        var first = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image).OrderBy(c => c.Start).FirstOrDefault();
        if (first == null || first.Start <= anchor + Eps) return;
        double gap = first.Start - anchor;
        ed.Edit(() =>
        {
            foreach (var c in ed.Clips.Where(ed.Editable))
                if (c.Start >= first.Start - Eps) c.Start = Math.Max(anchor, c.Start - gap);
        }, "Auto-edit: close leading gap");
    }

    static void ClampClipTransitions(Editor ed, double rangeA, double rangeB)
    {
        var cuts = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image
            && c.End > rangeA && c.Start < rangeB).OrderBy(c => c.Start).ToList();
        ed.Edit(() =>
        {
            Clip? prev = null;
            foreach (var c in cuts)
            {
                if (c.TransIn != null)
                {
                    double left = prev?.Dur ?? c.Dur;
                    double cap = Math.Max(1.0 / TimeUtil.Fps, Math.Min(left, c.Dur) * 0.42);
                    if (c.TransIn.Dur > cap) c.TransIn.Dur = cap;
                    if (c.Dur < MinPiece) c.TransIn = null;
                }
                prev = c;
            }
        }, "Auto-edit: clamp transitions");
    }

    static List<SeqSection> BuildSections(Editor ed, double a, double b, AutoEditLevel level)
    {
        double dur = Math.Max(6, b - a);
        double introEnd = a + Math.Min(4, Math.Max(2.5, dur * 0.08));
        double outroLen = Math.Min(6, Math.Max(4, dur * 0.12));
        double outroStart = b - outroLen;
        if (outroStart < introEnd + 3) outroStart = introEnd + Math.Max(3, dur * 0.22);
        var sections = new List<SeqSection>
        {
            new() { Kind = SeqSectionKind.Intro, Start = a, End = introEnd, Label = "Intro hook" },
            new() { Kind = SeqSectionKind.Footage, Start = introEnd, End = outroStart, Label = "Footage" },
            new() { Kind = SeqSectionKind.Ending, Start = outroStart, End = b, Label = "Ending + CTA" },
        };
        if (level >= AutoEditLevel.Medium)
        {
            double every = level == AutoEditLevel.High ? 10 : 14;
            for (double t = introEnd + every; t < outroStart - every * 0.6; t += every)
                sections.Add(new SeqSection { Kind = SeqSectionKind.Hook, Start = t - 0.4, End = Math.Min(outroStart, t + 2.0), Label = "Hook reminder" });
        }
        return SeqSections.Normalized(sections, ed.End);
    }

    static List<(double A, double B)> SilenceRangesFromClips(Editor ed, double rangeA, double rangeB, double minGap)
    {
        var v1 = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && !ed.TrackOff[c.Track])
            .OrderBy(c => c.Start).ToList();
        var ranges = new List<(double, double)>();
        for (int i = 0; i < v1.Count - 1; i++)
        {
            double gapA = Math.Max(v1[i].End, rangeA), gapB = Math.Min(v1[i + 1].Start, rangeB);
            if (gapB - gapA >= minGap) ranges.Add((gapA, gapB));
        }
        return ranges;
    }

    static async Task<List<(double A, double B)>> AudioSilenceRangesAsync(Editor ed, Clip? scope, AutoEditLevel level, bool hasSpeech, CancellationToken ct)
    {
        var res = new List<(double, double)>();
        var clips = scope != null
            ? ed.Clips.Where(c => c.Id == scope.Id || (scope.LinkId != null && c.LinkId == scope.LinkId)).ToList()
            : ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video).ToList();
        double thresh = hasSpeech
            ? level == AutoEditLevel.Low ? 0.018 : 0.016
            : level == AutoEditLevel.Low ? 0.024 : 0.022;
        double minLen = hasSpeech
            ? level == AutoEditLevel.Low ? 0.5 : level == AutoEditLevel.Medium ? 0.42 : 0.38
            : level == AutoEditLevel.Low ? 1.0 : level == AutoEditLevel.Medium ? 0.95 : 0.85;
        foreach (var c in clips.Where(c => c.Kind is ClipKind.Video or ClipKind.Audio))
        {
            if (ed.MediaOf(c) is not { } m || !m.HasAudio) continue;
            ct.ThrowIfCancellationRequested();
            var mono = await Task.Run(() => Pcm.Mono(m, c.In, c.Dur, 50), ct).ConfigureAwait(false);
            if (mono == null || mono.Length < 10) continue;
            int win = Math.Max(1, (int)(0.08 * 50));
            bool quiet = false; int qStart = 0;
            for (int i = 0; i < mono.Length; i++)
            {
                int j0 = Math.Max(0, i - win);
                double rms = 0; for (int j = j0; j <= i; j++) rms += mono[j] * mono[j];
                rms = Math.Sqrt(rms / (i - j0 + 1));
                if (rms < thresh)
                {
                    if (!quiet) { quiet = true; qStart = i; }
                }
                else if (quiet)
                {
                    double a = c.Start + (qStart / 50.0);
                    double b = c.Start + (i / 50.0);
                    if (b - a >= minLen) res.Add((a, b));
                    quiet = false;
                }
            }
        }
        return res;
    }

    static List<(double A, double B)> SceneThinRanges(Editor ed, Clip? scope, double rangeA, double rangeB, CancellationToken ct)
    {
        var res = new List<(double, double)>();
        var targets = scope != null
            ? new[] { scope }
            : ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video).ToArray();
        string? ff = Exporter.FindFfmpeg();
        if (ff == null) return res;
        foreach (var c in targets)
        {
            if (ed.MediaOf(c) is not { } m || m.Type != ClipKind.Video) continue;
            double lo = Math.Max(c.In, c.In + Math.Max(0, rangeA - c.Start));
            double hi = Math.Min(c.In + c.Dur, c.In + Math.Max(0, rangeB - c.Start));
            if (hi - lo < 2) continue;
            var scenes = SceneDetect.Find(ff, m, lo, hi, 45, 0.9, ct);
            if (scenes.Count < 4) continue;
            scenes.Insert(0, lo);
            scenes.Add(hi);
            for (int i = 1; i < scenes.Count - 1; i += 2)
            {
                double a = c.Start + (scenes[i] - c.In);
                double b = c.Start + (scenes[i + 1] - c.In);
                if (b - a >= 1.5 && a >= rangeA && b <= rangeB) res.Add((a, b));
            }
        }
        return res;
    }

    static void ApplyJumpCutTransitions(Editor ed, double rangeA, double rangeB, AutoEditLevel level)
    {
        var cuts = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image
            && c.End > rangeA && c.Start < rangeB).OrderBy(c => c.Start).ToList();
        ed.Edit(() =>
        {
            Clip? prev = null;
            foreach (var c in cuts)
            {
                if (prev != null && c.Start > prev.Start + Eps && c.TransIn == null && c.Start > 0.05)
                {
                    double cap = Math.Min(prev.Dur, c.Dur) * 0.4;
                    if (cap >= 0.15 && c.Dur >= MinPiece)
                        c.TransIn = new Transition { Kind = level == AutoEditLevel.High ? "Light Leak" : "Film Burn", Dur = Math.Min(0.35, cap) };
                }
                prev = c;
            }
        }, "Auto-edit: jump-cut transitions");
    }

    static void ApplySectionTransitions(Editor ed, List<SeqSection> sections, AutoEditLevel level)
    {
        foreach (var s in sections.OrderBy(z => z.Start))
        {
            if (s.TransitionAfter != null) continue;
            s.TransitionAfter = s.Kind switch
            {
                SeqSectionKind.Intro => level == AutoEditLevel.High ? null : new Transition { Kind = "Film Burn", Dur = 0.25 },
                SeqSectionKind.Footage when level == AutoEditLevel.High => new Transition { Kind = "Block Glitch", Dur = 0.28 },
                SeqSectionKind.Ending => level == AutoEditLevel.High ? new Transition { Kind = "Page Peel", Dur = 0.35 } : new Transition { Kind = "Cross Dissolve", Dur = 0.3 },
                _ => null,
            };
        }
        ed.SetSections(sections, "Auto-edit: section transitions");
    }

    static void ApplyPatternHooks(Editor ed, List<SeqSection> sections, ContentInfo? info, AutoEditLevel level, double rangeA, double rangeB, bool hasSpeech)
    {
        int track = Enumerable.Range(2, Math.Max(0, Tracks.Video - 1)).Select(Tracks.V).FirstOrDefault(tr => !ed.Locked(tr), Tracks.V(2));
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center";
        style.Size = level == AutoEditLevel.High ? 40 : 34;
        var hooks = hasSpeech && info != null ? Hooks.FromTranscript(info).Where(h => h.Start >= rangeA && h.End <= rangeB).Take(4).ToList() : new List<HookMoment>();
        int hi = 0;
        ed.Edit(() =>
        {
            foreach (var s in sections.Where(z => z.Kind == SeqSectionKind.Hook))
            {
                if (ed.Clips.Any(c => c.Kind == ClipKind.Text && c.Track == track && Math.Abs(c.Start - s.Start) < 0.6)) continue;
                string text = hooks.Count > hi ? TeaserLine(hooks[hi++].Text) : "";
                if (text.Length == 0) continue;
                ed.Clips.Add(new Clip
                {
                    Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = s.Start + 0.1,
                    Dur = Math.Min(2.0, s.End - s.Start),
                    Text = text, X = 0, Y = 58, Style = style.Clone(),
                    TextFx = new TextAnim { In = TextIn.PopWords, InDur = 0.35 },
                });
            }
        }, "Auto-edit: pattern hooks");
    }

    static string TeaserLine(string text)
    {
        var s = text.Trim();
        if (s.Length < 4) return "";
        if (s.Length <= 72) return s.ToUpperInvariant();
        var cut = s[..Math.Min(68, s.Length)];
        int sp = cut.LastIndexOf(' ');
        if (sp > 20) cut = cut[..sp];
        return (cut + "…").ToUpperInvariant();
    }

    static void ApplyColdOpenHook(Editor ed, List<SeqSection> sections, ContentInfo? info, bool hasSpeech, AutoEditLevel level)
    {
        var intro = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Intro);
        if (intro == null) return;
        if (!hasSpeech || info == null) return;
        var hook = Hooks.FromTranscript(info).FirstOrDefault();
        if (hook == null || hook.Text.Trim().Length < 4) return;
        int track = Tracks.V(2);
        if (ed.Locked(track)) return;
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center"; style.Size = level == AutoEditLevel.High ? 46 : 42;
        style.Fill = "#FF00D4FF";
        style.Stroke = true; style.StrokeWidth = 2;
        ed.Edit(() =>
        {
            ed.Clips.RemoveAll(c => c.Kind == ClipKind.Text && c.Track == track && c.Start >= intro.Start - Eps && c.Start < intro.End + Eps);
            ed.Clips.Add(new Clip
            {
                Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = intro.Start, Dur = Math.Min(3.5, intro.End - intro.Start),
                Text = TeaserLine(hook.Text), X = 0, Y = 58, Style = style,
                TextFx = new TextAnim { In = TextIn.PopWords, InDur = 0.45 },
            });
        }, "Auto-edit: cold-open hook");
    }

    static void ApplyShortStructureGraphics(Editor ed, ContentInfo? info, List<SeqSection> sections, double rangeA, double rangeB, bool hasSpeech, IProgress<string>? status)
    {
        var intro = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Intro);
        var footage = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Footage);
        var end = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Ending);
        if (intro == null || footage == null || end == null) return;

        ApplyColdOpenHook(ed, sections, info, hasSpeech, AutoEditLevel.High);
        double ministryAt = intro.End;
        var scriptureRefs = info != null ? Bible.Find(info.TranscriptText) : new List<string>();
        string? refText = scriptureRefs.FirstOrDefault();
        double scriptT = footage.Start + Math.Min((footage.End - footage.Start) * 0.38, 18);
        double authT = footage.Start + Math.Min((footage.End - footage.Start) * 0.55, 26);
        bool amen = hasSpeech && info!.TranscriptText.Contains("amen", StringComparison.OrdinalIgnoreCase);
        double amenT = Math.Max(footage.Start + 2, end.Start - 5.5);

        ed.Edit(() =>
        {
            PlaceTextGraphic(ed, "All Glory To God Ministries\nPRESENTS", ministryAt, 3.8, Tracks.V(2), TextRole.Title, 44, "#FFFFFFFF", center: true);
            if (refText != null && hasSpeech)
                PlaceScriptureCard(ed, refText, info!, scriptT);
            PlaceTextGraphic(ed, "WALKING IN THE AUTHORITY\nOF A BELIEVER", authT, 3.5, Tracks.V(2), TextRole.Title, 38, "#FFFFFFFF", center: true);
            if (amen)
                PlaceTextGraphic(ed, "EVERYONE SAY AMEN!", amenT, 2.8, Tracks.V(2), TextRole.Caption, 48, "#FFFFE14A", center: true, pop: true);
        }, "Auto-edit: ministry graphics");

        if (hasSpeech && refText == null)
            status?.Report("No Bible reference in the speech — scripture card skipped.");

        ApplyBrandedOutro(ed, end);
    }

    static void PlaceScriptureCard(Editor ed, string reference, ContentInfo info, double start)
    {
        var known = Gospel.Verses.FirstOrDefault(v => v.Ref.Equals(reference, StringComparison.OrdinalIgnoreCase));
        string body = !string.IsNullOrEmpty(known.Ref) ? known.Text : "";
        if (body.Length == 0)
        {
            var seg = info.Transcript.FirstOrDefault(s => s.Text.Contains(reference, StringComparison.OrdinalIgnoreCase));
            body = seg?.Text.Trim() ?? "";
        }
        if (body.Length < 8) return;
        int track = Tracks.V(2);
        if (ed.Locked(track)) return;
        var tmpl = GraphicLibrary.BuiltIn.FirstOrDefault(g => g.Name == "Scripture card");
        if (tmpl != null)
        {
            var clip = GraphicLibrary.Instance(tmpl);
            clip.Track = track; clip.Start = start; clip.Dur = 7;
            clip.Text = body;
            foreach (var sh in clip.Shapes ?? new())
                if (sh.Kind == ShapeKind.Text && sh.Text?.Contains(':') == true) sh.Text = reference;
            ed.Clips.Add(clip);
        }
        else PlaceTextGraphic(ed, body + "\n\n" + reference, start, 6, track, TextRole.Caption, 32, "#FF3A2410", center: true);
    }

    static void PlaceTextGraphic(Editor ed, string text, double start, double dur, int track, TextRole role, double size, string fill, bool center, bool pop = false)
    {
        if (ed.Locked(track) || text.Trim().Length == 0) return;
        var style = Themes.Get(ed.ThemeName).For(role).Clone();
        style.Align = center ? "Center" : style.Align; style.Size = size; style.Fill = fill;
        ed.Clips.Add(new Clip
        {
            Kind = ClipKind.Text, Role = role, Track = track, Start = start, Dur = dur,
            Text = text.Trim(), X = 0, Y = center ? 0 : 62, Style = style,
            TextFx = pop ? new TextAnim { In = TextIn.PopWords, InDur = 0.4 } : null,
        });
    }

    static void ApplyBrandedOutro(Editor ed, SeqSection end)
    {
        ed.Edit(() =>
        {
            void PlaceGraphic(string templateName, double start, int track, string? overrideText = null)
            {
                var tmpl = GraphicLibrary.BuiltIn.FirstOrDefault(g => g.Name == templateName);
                if (tmpl == null) return;
                if (ed.Clips.Any(c => c.Kind == ClipKind.Text && Math.Abs(c.Start - start) < 1 && c.Track == track)) return;
                var clip = GraphicLibrary.Instance(tmpl);
                clip.Track = track; clip.Start = start; clip.Dur = Math.Min(6, end.End - start);
                if (overrideText != null) clip.Text = overrideText;
                ed.Clips.Add(clip);
            }
            PlaceGraphic("Like · comment · share", end.Start, Tracks.V(2));
            PlaceGraphic("Subscribe button", end.Start + 0.35, Tracks.V(3));
            PlaceTextGraphic(ed, "All Glory To God!!!", end.Start + 1.2, Math.Min(4, end.End - end.Start - 0.2), Tracks.V(2), TextRole.Caption, 42, "#FFFFE14A", center: true, pop: true);
        }, "Auto-edit: outro graphics");
    }

    static async Task ApplyIntroFromClipAsync(MainWindow win, Editor ed, ContentInfo? info, Clip? scope, double rangeA, IProgress<string>? status, CancellationToken ct, bool whisperMissing)
    {
        ct.ThrowIfCancellationRequested();
        var introSecs = SeqSections.Normalized(ed.Sections, ed.End).FirstOrDefault(s => s.Kind == SeqSectionKind.Intro);
        if (info?.HasSpeech != true)
        {
            if (whisperMissing) return;
            return;
        }
        var hooks = Hooks.FromTranscript(info).Where(h => h.Start >= rangeA - 0.1).Take(3).ToList();
        if (hooks.Count == 0) return;
        if (scope != null)
        {
            ApplyIntroText(ed, introSecs, TeaserLine(hooks[0].Text));
            await Task.CompletedTask;
            return;
        }
        status?.Report("Building intro from the best hook…");
        await win.Dispatcher.InvokeAsync(() =>
            HookBuilder.Insert(ed, new HookBuilder.Plan("Quote hook", hooks, hooks[0].Text, "", false, "Film Burn", hooks[0].End - hooks[0].Start)));
    }

    static void ApplyIntroText(Editor ed, SeqSection? intro, string text)
    {
        if (intro == null || text.Trim().Length == 0) return;
        int track = Tracks.V(2);
        if (ed.Locked(track)) return;
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center"; style.Size = 50; style.Fill = "#FF00D4FF";
        ed.Edit(() =>
        {
            ed.Clips.RemoveAll(c => c.Kind == ClipKind.Text && c.Track == track && c.Start >= intro.Start - Eps && c.Start < intro.End + Eps);
            ed.Clips.Add(new Clip
            {
                Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = intro.Start, Dur = Math.Max(2, intro.End - intro.Start),
                Text = text.Trim(), X = 0, Y = 58, Style = style,
                TextFx = new TextAnim { In = TextIn.PopWords, InDur = 0.5 },
            });
        }, "Auto-edit: intro hook");
    }

    // Test helpers
    internal static List<(double A, double B)> FilterRemovalRangesForTest(Editor ed, Clip? scope, double rangeA, double rangeB,
        List<(double A, double B)> ranges, AutoEditLevel level, bool hasSpeech) =>
        FilterRemovalRanges(ed, scope, rangeA, rangeB, ranges, level, hasSpeech);
}

/// <summary>Shared Auto-edit submenu (Sequence menu, clip context menu).</summary>
static class AutoEditMenu
{
    public static MenuItem Create(MainWindow main, Editor ed, Clip? scope, Func<AutoEditLevel, Task>? runLevel = null)
    {
        var root = new MenuItem { Header = "Auto-edit" };
        void Row(AutoEditLevel lv, string name)
        {
            var mi = new MenuItem { Header = name };
            mi.Click += (_, _) => _ = (runLevel ?? (lv => main.RunAutoEditAsync(lv, scope)))(lv);
            root.Items.Add(mi);
        }
        Row(AutoEditLevel.Low, "Low");
        Row(AutoEditLevel.Medium, "Medium");
        Row(AutoEditLevel.High, "High");
        root.Items.Add(new Separator());
        var dialog = new MenuItem { Header = "Auto-edit…" };
        dialog.Click += (_, _) => new AutoEditWindow(main, ed, scope) { Owner = main }.Show();
        root.Items.Add(dialog);
        return root;
    }
}

/// <summary>Auto-edit UI (Sequence menu and Auto-create Shorts checkbox).</summary>
sealed class AutoEditWindow : Window
{
    readonly MainWindow main;
    readonly Editor ed;
    readonly Clip? scope;
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 10, 0, 0) };
    AutoEditLevel level = AutoEditLevel.Medium;
    CancellationTokenSource? cts;

    public AutoEditWindow(MainWindow main, Editor ed, Clip? scopeClip = null)
    {
        this.main = main; this.ed = ed; scope = scopeClip;
        Title = scope == null ? "Auto-edit" : "Auto-edit clip";
        Width = 480; MinWidth = 400; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = main; Background = System.Windows.Media.Brushes.Transparent;
        Closing += (_, _) => cts?.Cancel();
        WindowFit.Attach(this);
        var root = new Border { Padding = new Thickness(18), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = scope == null
                ? "Rough-cut helpers on the active sequence. Keeps the conversation, jump-cuts pauses, and (High) builds a ministry-Short layout. Without Whisper, hooks use audio only."
                : $"Auto-edit works on “{ed.MediaOf(scope)?.Name ?? scope.Text}” only — pacing, containers, and Short-style graphics on High.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });
        void Row(AutoEditLevel lv, string title, string body)
        {
            var rb = new RadioButton { Content = title, IsChecked = level == lv, Margin = new Thickness(0, 4, 0, 0), GroupName = "lvl" };
            rb.Checked += (_, _) => level = lv;
            stack.Children.Add(rb);
            stack.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 6), FontSize = 11.5, Opacity = 0.85 });
        }
        Row(AutoEditLevel.High, "High", "Cold-open hook from speech, ministry intro, scripture & authority cards, Amen beat, branded outro — no shredded silence.");
        Row(AutoEditLevel.Medium, "Medium", "Containers, jump-cut pauses, light leaks, hook text from speech when available.");
        Row(AutoEditLevel.Low, "Low", "Containers, gentle pause and gap removal — keeps most of the source.");
        var run = new Button { Content = "Run auto-edit", Margin = new Thickness(0, 12, 8, 0), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        run.SetResourceReference(StyleProperty, "Primary");
        run.Click += async (_, _) => await RunAsync();
        var cancel = new Button { Content = "Close", Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        cancel.Click += (_, _) => Close();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(run); actions.Children.Add(cancel);
        status.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        stack.Children.Add(actions);
        stack.Children.Add(status);
        root.Child = stack;
        Content = root;
    }

    async Task RunAsync()
    {
        cts?.Cancel();
        cts = new CancellationTokenSource();
        try
        {
            await AutoEditEngine.ApplyAsync(main, ed, level, null, new Progress<string>(s => status.Text = s), cts.Token, scope);
            status.Text = "Done — review the timeline (Ctrl+Z undoes each step).";
        }
        catch (OperationCanceledException) { status.Text = "Cancelled."; }
        catch (Exception ex) { status.Text = "Failed: " + ex.Message; }
    }
}