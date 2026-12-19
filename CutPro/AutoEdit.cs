using System.Windows;
using System.Windows.Controls;

namespace CutPro;

/// <summary>Automatic rough cut levels for talking-head and viral-style timelines.</summary>
public enum AutoEditLevel { Low, Medium, High }

public static class AutoEditEngine
{
    /// <summary>Applies the chosen level on the active sequence (one or more undo steps).</summary>
    public static async Task ApplyAsync(MainWindow win, Editor ed, AutoEditLevel level, ContentInfo? info, IProgress<string>? status, CancellationToken ct)
    {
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
        if (level >= AutoEditLevel.Low)
        {
            var ranges = words.Count > 0
                ? Transcript.Pauses(words, level == AutoEditLevel.Low ? 1.2 : 0.85, level == AutoEditLevel.Low ? 0.35 : 0.25)
                : SilenceRangesFromClips(ed, level == AutoEditLevel.Low ? 1.0 : 0.7);
            if (ranges.Count > 0)
                ed.RemoveRanges(ranges, level == AutoEditLevel.Low ? "Auto-edit: trim pauses" : "Auto-edit: tighten pauses");
        }
        if (level >= AutoEditLevel.Medium) ApplyTransitions(ed);
        if (level >= AutoEditLevel.High && info?.HasSpeech == true) ApplyPopCaptions(ed, info);
    }

    static List<(double A, double B)> SilenceRangesFromClips(Editor ed, double minGap)
    {
        var v1 = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && !ed.TrackOff[c.Track]).OrderBy(c => c.Start).ToList();
        var ranges = new List<(double, double)>();
        for (int i = 0; i < v1.Count - 1; i++)
        {
            double gap = v1[i + 1].Start - v1[i].End;
            if (gap >= minGap) ranges.Add((v1[i].End, v1[i + 1].Start));
        }
        return ranges;
    }

    static void ApplyTransitions(Editor ed)
    {
        var cuts = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image).OrderBy(c => c.Start).ToList();
        ed.Edit(() =>
        {
            foreach (var c in cuts)
                if (c.TransIn == null && c.Start > 0.05)
                    c.TransIn = new Transition { Kind = "Cross Dissolve", Dur = 0.35 };
        }, "Auto-edit: transitions");
    }

    static void ApplyPopCaptions(Editor ed, ContentInfo info)
    {
        if (info.Transcript.Count == 0) return;
        var lay = Captioning.Layouts[0];
        var (style, y) = Captioning.Look(ed, lay);
        var cues = Captioning.Build(info.Transcript, lay, Captioning.Measure(style), Editor.W * 0.88, TimeUtil.Fps, null);
        if (cues.Count == 0) return;
        int track = Enumerable.Range(Tracks.V2, Math.Max(0, Tracks.Video - 1)).Select(Tracks.V).FirstOrDefault(tr => !ed.Locked(tr), Tracks.V2);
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
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 10, 0, 0) };
    AutoEditLevel level = AutoEditLevel.Medium;
    CancellationTokenSource? cts;

    public AutoEditWindow(MainWindow main, Editor ed)
    {
        this.main = main; this.ed = ed;
        Title = "Auto-edit"; Width = 480; MinWidth = 400; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = main; Background = System.Windows.Media.Brushes.Transparent;
        Closing += (_, _) => cts?.Cancel();
        var root = new Border { Padding = new Thickness(18), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "Rough-cut helpers that work on the active sequence. Low trims long pauses; Medium adds cross dissolves at cuts; "
                 + "High also adds speech captions with pop-in text (Whisper). Use with Auto-create Shorts from that window too.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });
        void Row(AutoEditLevel lv, string title, string body)
        {
            var rb = new RadioButton { Content = title, IsChecked = level == lv, Margin = new Thickness(0, 4, 0, 0), GroupName = "lvl" };
            rb.Checked += (_, _) => level = lv;
            stack.Children.Add(rb);
            stack.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 6), FontSize = 11.5, Opacity = 0.85 });
        }
        Row(AutoEditLevel.High, "High", "Pauses tightened, dissolves at cuts, popping speech captions.");
        Row(AutoEditLevel.Medium, "Medium", "Pauses tightened and light cross dissolves.");
        Row(AutoEditLevel.Low, "Low", "Only ripple-removes long gaps (speech pauses or empty timeline gaps on V1).");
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
            await AutoEditEngine.ApplyAsync(main, ed, level, null, new Progress<string>(s => status.Text = s), cts.Token);
            status.Text = "Done — review the timeline (Ctrl+Z undoes each step).";
            main.SetTask($"Auto-edit ({level}) finished", 3500);
        }
        catch (OperationCanceledException) { status.Text = "Cancelled."; }
        catch (Exception ex) { status.Text = "Failed: " + ex.Message; }
    }
}