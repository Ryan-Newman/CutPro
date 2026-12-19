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

        info ??= win.LastAnalysis;
        if (info == null || !info.HasSpeech)
        {
            if (Whisper.Present)
            {
                status?.Report("Listening for speech (Whisper)…");
                info = await Analyzer.AnalyzeAsync(ed, win.ProjectTitle, new Progress<(double p, string what)>(x => status?.Report(x.what)), ct, models: true);
                win.LastAnalysis = info;
            }
        }

        var words = Transcript.Of(ed);
        bool scoped = scope != null;

        // ---- cuts / removals (every level must change the timeline when possible) ----
        status?.Report("Tightening pacing…");
        var ranges = new List<(double A, double B)>();
        if (words.Count > 0)
            ranges.AddRange(Transcript.Pauses(words, level == AutoEditLevel.Low ? 1.0 : 0.75,
                level == AutoEditLevel.Low ? 0.28 : level == AutoEditLevel.Medium ? 0.22 : 0.18)
                .Where(r => r.A >= rangeA - Eps && r.B <= rangeB + Eps));
        ranges.AddRange(SilenceRangesFromClips(ed, rangeA, rangeB, level == AutoEditLevel.Low ? 0.85 : 0.55));
        ranges.AddRange(await AudioSilenceRangesAsync(ed, scope, level, ct).ConfigureAwait(true));
        if (level == AutoEditLevel.Low)
            ranges.AddRange(SceneThinRanges(ed, scope, rangeA, rangeB, ct));
        ranges = MergeRanges(ranges.Where(r => r.B - r.A >= 1.0 / TimeUtil.Fps).ToList());
        if (ranges.Count > 0)
            ed.RemoveRanges(ranges, scoped ? "Auto-edit clip: tighten" : level == AutoEditLevel.Low ? "Auto-edit: trim pauses" : "Auto-edit: tighten pauses");

        // ---- containers ----
        status?.Report("Laying out containers…");
        rangeB = scope?.End ?? ed.End;
        var sections = BuildSections(ed, rangeA, rangeB, level);
        ed.SplitClipsAtTimes(sections.SelectMany(s => new[] { s.Start, s.End }).Distinct(), scoped ? "Auto-edit clip: container cuts" : "Auto-edit: container cuts");
        ed.SetSections(sections, scoped ? "Auto-edit clip: sections" : "Auto-edit: sections");

        // ---- transitions ----
        if (level >= AutoEditLevel.Medium)
        {
            status?.Report("Adding transitions…");
            ApplyTransitions(ed, rangeA, rangeB);
            foreach (var s in sections)
                if (s.TransitionAfter == null)
                    s.TransitionAfter = new Transition { Kind = level == AutoEditLevel.High ? "Morph Cut" : "Cross Dissolve", Dur = 0.4 };
            ed.SetSections(sections, "Auto-edit: section transitions");
            ed.ApplySectionTransitions();
        }

        // ---- overlays & text ----
        if (level >= AutoEditLevel.Medium)
            ApplyHookOverlays(ed, sections, level);
        if (level >= AutoEditLevel.High)
        {
            if (info?.HasSpeech == true) ApplyPopCaptions(ed, info, rangeA, rangeB);
            ApplyOutroGraphics(ed, sections);
            await ApplyIntroFromClipAsync(win, ed, info, scope, rangeA, status, ct).ConfigureAwait(true);
        }
        else if (level == AutoEditLevel.Medium)
            ApplyIntroCaption(ed, sections);
    }

    const double Eps = 1.0 / 1200;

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

    static List<SeqSection> BuildSections(Editor ed, double a, double b, AutoEditLevel level)
    {
        double dur = Math.Max(1, b - a);
        double introEnd = a + Math.Min(8, dur * 0.12);
        double outroStart = b - Math.Min(12, dur * 0.15);
        if (outroStart < introEnd + 2) outroStart = introEnd + Math.Max(2, dur * 0.25);
        var sections = new List<SeqSection>
        {
            new() { Kind = SeqSectionKind.Intro, Start = a, End = introEnd, Label = "Intro hook" },
            new() { Kind = SeqSectionKind.Footage, Start = introEnd, End = outroStart, Label = "Footage" },
            new() { Kind = SeqSectionKind.Ending, Start = outroStart, End = b, Label = "Ending + CTA" },
        };
        if (level >= AutoEditLevel.Medium)
        {
            double every = level == AutoEditLevel.High ? 22 : 32;
            for (double t = introEnd + every; t < outroStart - every * 0.5; t += every)
                sections.Add(new SeqSection { Kind = SeqSectionKind.Hook, Start = t - 0.5, End = Math.Min(outroStart, t + 2.5), Label = "Hook reminder" });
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

    static async Task<List<(double A, double B)>> AudioSilenceRangesAsync(Editor ed, Clip? scope, AutoEditLevel level, CancellationToken ct)
    {
        var res = new List<(double, double)>();
        var clips = scope != null
            ? ed.Clips.Where(c => c.Id == scope.Id || (scope.LinkId != null && c.LinkId == scope.LinkId)).ToList()
            : ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video).ToList();
        double thresh = level == AutoEditLevel.Low ? 0.018 : 0.014;
        double minLen = level == AutoEditLevel.Low ? 0.45 : 0.32;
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
                if (b - a >= 1.2 && a >= rangeA && b <= rangeB) res.Add((a, b));
            }
        }
        return res;
    }

    static void ApplyTransitions(Editor ed, double rangeA, double rangeB)
    {
        var cuts = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image
            && c.End > rangeA && c.Start < rangeB).OrderBy(c => c.Start).ToList();
        ed.Edit(() =>
        {
            foreach (var c in cuts)
                if (c.TransIn == null && c.Start > 0.05)
                    c.TransIn = new Transition { Kind = "Cross Dissolve", Dur = 0.35 };
        }, "Auto-edit: transitions");
    }

    static void ApplyHookOverlays(Editor ed, List<SeqSection> sections, AutoEditLevel level)
    {
        int track = Enumerable.Range(2, Math.Max(0, Tracks.Video - 1)).Select(Tracks.V).FirstOrDefault(tr => !ed.Locked(tr), Tracks.V(2));
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center";
        style.Size = level == AutoEditLevel.High ? 44 : 36;
        ed.Edit(() =>
        {
            foreach (var s in sections.Where(z => z.Kind == SeqSectionKind.Hook))
            {
                if (ed.Clips.Any(c => c.Kind == ClipKind.Text && c.Track == track && Math.Abs(c.Start - s.Start) < 0.6)) continue;
                ed.Clips.Add(new Clip
                {
                    Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = s.Start + 0.15,
                    Dur = Math.Min(2.2, s.End - s.Start),
                    Text = "Wait for it…", X = 0, Y = 58, Style = style.Clone(),
                    TextFx = new TextAnim { In = TextIn.PopWords, InDur = 0.35 },
                });
            }
        }, "Auto-edit: hook overlays");
    }

    static void ApplyIntroCaption(Editor ed, List<SeqSection> sections)
    {
        var intro = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Intro);
        if (intro == null) return;
        int track = Tracks.V(2);
        if (ed.Locked(track)) return;
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center"; style.Size = 48;
        ed.Edit(() =>
        {
            if (ed.Clips.Any(c => c.Kind == ClipKind.Text && c.Start < intro.End && c.Track == track)) return;
            ed.Clips.Add(new Clip
            {
                Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = intro.Start, Dur = Math.Max(2, intro.End - intro.Start),
                Text = "Watch until the end — payoff ahead", X = 0, Y = 62, Style = style,
            });
        }, "Auto-edit: intro text");
    }

    static void ApplyOutroGraphics(Editor ed, List<SeqSection> sections)
    {
        var end = sections.FirstOrDefault(s => s.Kind == SeqSectionKind.Ending);
        if (end == null) return;
        ed.Edit(() =>
        {
            void PlaceGraphic(string templateName, double start, int track)
            {
                var tmpl = GraphicLibrary.BuiltIn.FirstOrDefault(g => g.Name == templateName);
                if (tmpl == null) return;
                if (ed.Clips.Any(c => c.Kind == ClipKind.Text && Math.Abs(c.Start - start) < 1 && c.Track == track)) return;
                var clip = GraphicLibrary.Instance(tmpl);
                clip.Track = track;
                clip.Start = start;
                clip.Dur = Math.Min(6, end.End - start);
                ed.Clips.Add(clip);
            }
            PlaceGraphic("Like · comment · share", Math.Max(end.Start, end.Start), Tracks.V(2));
            PlaceGraphic("Subscribe button", end.Start + 0.4, Tracks.V(3));
        }, "Auto-edit: outro graphics");
    }

    static async Task ApplyIntroFromClipAsync(MainWindow win, Editor ed, ContentInfo? info, Clip? scope, double rangeA, IProgress<string>? status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var introSecs = SeqSections.Normalized(ed.Sections, ed.End).FirstOrDefault(s => s.Kind == SeqSectionKind.Intro);
        if (info?.HasSpeech != true) { if (introSecs != null) ApplyIntroCaption(ed, new List<SeqSection> { introSecs }); return; }
        var hooks = Hooks.FromTranscript(info).Where(h => h.Start >= rangeA - 0.1).Take(3).ToList();
        if (hooks.Count == 0) { if (introSecs != null) ApplyIntroCaption(ed, new List<SeqSection> { introSecs }); return; }
        if (scope != null)
        {
            ApplyIntroText(ed, introSecs, hooks[0].Text);
            await Task.CompletedTask;
            return;
        }
        status?.Report("Building intro from the best hook…");
        await win.Dispatcher.InvokeAsync(() =>
            HookBuilder.Insert(ed, new HookBuilder.Plan("Quote hook", hooks, hooks[0].Text, "", false, "Cross Dissolve", hooks[0].End - hooks[0].Start)));
    }

    static void ApplyIntroText(Editor ed, SeqSection? intro, string text)
    {
        if (intro == null || text.Trim().Length == 0) return;
        int track = Tracks.V(2);
        if (ed.Locked(track)) return;
        var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
        style.Align = "Center"; style.Size = 50;
        ed.Edit(() =>
        {
            ed.Clips.RemoveAll(c => c.Kind == ClipKind.Text && c.Track == track && c.Start >= intro.Start - Eps && c.Start < intro.End + Eps);
            ed.Clips.Add(new Clip
            {
                Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = intro.Start, Dur = Math.Max(2, intro.End - intro.Start),
                Text = text.Trim(), X = 0, Y = 62, Style = style,
                TextFx = new TextAnim { In = TextIn.PopWords, InDur = 0.5 },
            });
        }, "Auto-edit: intro hook");
    }

    static void ApplyPopCaptions(Editor ed, ContentInfo info, double rangeA, double rangeB)
    {
        if (info.Transcript.Count == 0) return;
        var lay = Captioning.Layouts[0];
        var (style, y) = Captioning.Look(ed, lay);
        var cues = Captioning.Build(info.Transcript, lay, Captioning.Measure(style), Editor.W * 0.88, TimeUtil.Fps, null)
            .Where(q => q.End > rangeA && q.Start < rangeB).ToList();
        if (cues.Count == 0) return;
        int track = Enumerable.Range(2, Math.Max(0, Tracks.Video - 1)).Select(Tracks.V).FirstOrDefault(tr => !ed.Locked(tr), Tracks.V(2));
        ed.Edit(() =>
        {
            ed.Clips.RemoveAll(c => Captioning.IsCaption(c) && c.Track == track);
            foreach (var q in cues)
            {
                double dur = Math.Max(1 / TimeUtil.Fps, q.End - q.Start);
                ed.Clips.Add(new Clip
                {
                    Kind = ClipKind.Text, Role = TextRole.Caption, Track = track, Start = q.Start, Dur = dur,
                    Text = q.Text, Style = style.Clone(), X = 0, Y = y,
                    TextFx = new TextAnim { In = TextIn.PopWords, InDur = Math.Min(0.9, dur * 0.45) },
                });
            }
        }, "Auto-edit: pop captions");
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
        var root = new Border { Padding = new Thickness(18), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = scope == null
                ? "Rough-cut helpers on the active sequence. Each level adds containers, cuts, transitions, and overlays. Low still makes real cuts and removals."
                : $"Auto-edit works on “{ed.MediaOf(scope)?.Name ?? scope.Text}” only — containers, cuts, hooks, and (on High) an intro from the clip.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });
        void Row(AutoEditLevel lv, string title, string body)
        {
            var rb = new RadioButton { Content = title, IsChecked = level == lv, Margin = new Thickness(0, 4, 0, 0), GroupName = "lvl" };
            rb.Checked += (_, _) => level = lv;
            stack.Children.Add(rb);
            stack.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 6), FontSize = 11.5, Opacity = 0.85 });
        }
        Row(AutoEditLevel.High, "High", "Intro hook from the clip, containers, transitions, pop captions, hook overlays, ending graphics.");
        Row(AutoEditLevel.Medium, "Medium", "Containers, tighter pauses, dissolves, hook text, intro caption.");
        Row(AutoEditLevel.Low, "Low", "Containers, silence & scene trims, and timeline gap removal — visible cuts only.");
        var run = new Button { Content = "Run auto-edit", Margin = new Thickness(0, 12, 8, 0), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        run.SetResourceReference(StyleProperty, "Primary");
        run.Click += async (_, _) => await RunAsync();
        status.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        stack.Children.Add(run);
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