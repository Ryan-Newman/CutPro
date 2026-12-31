using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>A proposed vertical clip from a long-form sequence (timeline seconds on the source sequence).</summary>
public sealed record ShortProposal(double Start, double End, string Label, double Score, string Why,
    int Viral = 0, string Hook = "", string Flow = "", string Value = "");

/// <summary>Finds Short-sized spans using speech scoring, loud moments, scene changes, markers, and V1 edits — no new AI models.</summary>
public static class ShortsPlanner
{
    public const double MinDur = 15, DefaultMaxDur = 60, HardMaxDur = 180;

    public static SeqFormat ShortFormat(Editor ed) =>
        SeqFormat.Of(1080, 1920, TimeUtil.Fps, Editor.W > Editor.H ? ReframeMode.Fill : ed.Seq.Reframe);

    static double Fr(double t) => Math.Round(t * TimeUtil.Fps) / TimeUtil.Fps;

    /// <summary>Clamps and frames [start, end] to sensible Short length on [0, duration].</summary>
    public static (double a, double b) NormalizeSpan(double start, double end, double duration, double maxDur = DefaultMaxDur)
    {
        maxDur = Math.Clamp(maxDur, MinDur, HardMaxDur);
        double a = Fr(start), b = Fr(end);
        if (b <= a) b = Fr(a + MinDur);
        if (b - a < MinDur)
        {
            double need = MinDur - (b - a);
            a = Math.Max(0, Fr(a - need * 0.35));
            b = Fr(Math.Min(duration, b + need * 0.65));
            if (b - a < MinDur) a = Math.Max(0, Fr(b - MinDur));
        }
        if (b - a > maxDur)
        {
            double mid = (a + b) / 2;
            a = Fr(mid - maxDur / 2);
            b = Fr(a + maxDur);
            if (b > duration) { b = Fr(duration); a = Fr(Math.Max(0, b - maxDur)); }
        }
        if (b > duration + 1e-6) { double shift = b - duration; a = Math.Max(0, a - shift); b = duration; }
        return (a, b);
    }

    static string LabelOf(string? text, string fallback) =>
        text is { Length: > 2 } t ? Analyzer.Shorten(t.Replace('\n', ' ').Trim(), 42) : fallback;

    static void Add(List<ShortProposal> list, double start, double end, string label, double score, string why, double duration, double maxDur)
    {
        if (duration < MinDur - 1e-6) return;
        var (a, b) = NormalizeSpan(start, end, duration, maxDur);
        if (b - a < MinDur - 1e-6) return;
        list.Add(new ShortProposal(a, b, label, score, why));
    }

    /// <summary>Sequence markers (point or span) and chapter markers.</summary>
    public static void FromMarkers(Editor ed, List<ShortProposal> list, double duration, double maxDur)
    {
        var marks = ed.Markers.OrderBy(m => m.T).ToList();
        for (int i = 0; i < marks.Count; i++)
        {
            var m = marks[i];
            double len = m.Dur > 0 ? m.Dur : Math.Min(maxDur, 45);
            double end = m.T + len;
            if (i + 1 < marks.Count && end > marks[i + 1].T - 5) end = marks[i + 1].T;
            string name = m.Name.Trim().Length > 0 ? m.Name.Trim() : m.Chapter ? "Chapter" : "Marker";
            double sc = 2.0 + (m.Chapter ? 0.6 : 0) + Math.Min(0.4, name.Length / 40.0);
            Add(list, m.T, end, name, sc, m.Chapter ? "sequence chapter marker" : "sequence marker", duration, maxDur);
        }
    }

    /// <summary>Transcript lines and on-screen titles (when present).</summary>
    public static void FromSpeech(Editor ed, ContentInfo? info, List<ShortProposal> list, double duration, double maxDur)
    {
        if (info != null && info.HasSpeech)
        {
            foreach (var h in Hooks.FromTranscript(info))
            {
                double pad = Math.Max(4, (MinDur - (h.End - h.Start)) / 2);
                Add(list, h.Start - pad, h.End + pad, LabelOf(h.Text, "Highlight"), 2.5 + h.Score, h.Why, duration, maxDur);
            }
        }
        foreach (var c in ed.Clips.Where(c => c.Kind == ClipKind.Text && !ed.TrackOff[c.Track]).OrderBy(c => c.Start))
        {
            if (Themes.IsPlaceholder(c.Text)) continue;
            var t = c.Text.Replace('\n', ' ').Trim();
            if (t.Length < 4) continue;
            double sc = 1.5 + Hooks.ScoreLine(t, c.Start) * 0.35;
            Add(list, c.Start, c.End + 8, LabelOf(t, "On-screen text"), sc, "title or caption on the timeline", duration, maxDur);
        }
    }

    /// <summary>Loudest stretches of the timeline mix. Pass <paramref name="loud"/> when the mix was already measured off the UI thread.</summary>
    public static void FromEnergy(Editor ed, List<ShortProposal> list, double duration, double maxDur, IReadOnlyList<HookMoment>? loud = null)
    {
        loud ??= Hooks.FromLoudness(Mixer.Sources(ed, Transitions.Compute(ed), new()).ToArray(), Mixer.MasterOf(ed), duration);
        foreach (var h in loud)
            Add(list, h.Start - 6, h.End + 18, "Loud moment", 1.6 + h.Score * 0.08, h.Why, duration, maxDur);
    }

    /// <summary>Shot boundaries on V1 (ffmpeg scene score), mapped to timeline time.</summary>
    public static void FromSceneCuts(Editor ed, string ff, IReadOnlyList<(Clip clip, List<double> srcTimes)> sceneHits, List<ShortProposal> list, double duration, double maxDur)
    {
        var cuts = new SortedSet<double> { 0 };
        foreach (var (c, times) in sceneHits)
            foreach (var s in times)
            {
                double t = Fr(TimeMap.Out(c, s));
                if (t > 0.2 && t < duration - 0.2) cuts.Add(t);
            }
        foreach (var c in ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind is ClipKind.Video or ClipKind.Image && !ed.TrackOff[c.Track]))
        {
            if (c.Start > 0.2) cuts.Add(Fr(c.Start));
            if (c.End < duration - 0.2) cuts.Add(Fr(c.End));
        }
        var points = cuts.ToList();
        for (int i = 0; i < points.Count; i++)
        {
            double a = points[i], b = i + 1 < points.Count ? points[i + 1] : duration;
            if (b - a < MinDur) continue;
            while (b - a > maxDur && i + 1 < points.Count)
            {
                i++;
                b = points[i];
            }
            if (b - a < MinDur) continue;
            Add(list, a, b, $"Shot {list.Count + 1}", 1.2, "scene change on V1", duration, maxDur);
        }
    }

    /// <summary>Merge overlaps, pick the best-scoring non-overlapping set (up to <paramref name="maxCount"/>).</summary>
    public static List<ShortProposal> PickBest(IEnumerable<ShortProposal> raw, int maxCount = 8)
    {
        var ranked = raw.OrderByDescending(p => p.Score).ThenBy(p => p.Start).ToList();
        var picked = new List<ShortProposal>();
        foreach (var p in ranked)
        {
            if (picked.Any(q => p.Start < q.End - 3 && p.End > q.Start + 3)) continue;
            picked.Add(p);
            if (picked.Count >= maxCount) break;
        }
        return picked.OrderBy(p => p.Start).ToList();
    }

    public static List<ShortProposal> Plan(Editor ed, ContentInfo? info, IReadOnlyList<(Clip clip, List<double> srcTimes)>? scenes, double maxDur = DefaultMaxDur,
                                          IReadOnlyList<HookMoment>? loud = null, string? prompt = null)
    {
        double duration = ed.End;
        if (duration < MinDur) return new();
        var list = new List<ShortProposal>();
        FromMarkers(ed, list, duration, maxDur);
        FromSpeech(ed, info, list, duration, maxDur);
        FromEnergy(ed, list, duration, maxDur, loud);
        if (scenes != null && scenes.Count > 0)
        {
            var ff = Exporter.FindFfmpeg();
            if (ff != null) FromSceneCuts(ed, ff, scenes, list, duration, maxDur);
        }
        BoostPrompt(list, prompt, info);
        return AttachScores(PickBest(list), info, ed.End);
    }

    /// <summary>OpusClip-style prompt: lift spans whose label or nearby speech matches the request.</summary>
    public static void BoostPrompt(List<ShortProposal> list, string? prompt, ContentInfo? info)
    {
        if (string.IsNullOrWhiteSpace(prompt) || list.Count == 0) return;
        var keys = prompt.Split([' ', ',', '.', ';', ':', '!', '?'], StringSplitOptions.RemoveEmptyEntries)
                         .Select(w => w.Trim().ToLowerInvariant()).Where(w => w.Length > 2).Distinct().ToArray();
        if (keys.Length == 0) return;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            string text = (p.Label + " " + p.Why).ToLowerInvariant();
            if (info != null)
                text += " " + string.Join(" ", info.Transcript.Where(s => s.End > p.Start && s.Start < p.End).Select(s => s.Text)).ToLowerInvariant();
            int hits = keys.Count(k => text.Contains(k, StringComparison.Ordinal));
            if (hits > 0) list[i] = p with { Score = p.Score + 0.45 * hits, Why = p.Why + " · matches your prompt" };
        }
    }

    /// <summary>Words from the Whisper transcript (even split inside each segment when word times are missing).</summary>
    public static List<TimedWord> WordsOf(ContentInfo? info)
    {
        if (info == null || !info.HasSpeech) return new();
        return ShortsScore.WordsFromSegments(info.Transcript.Select(s => (s.Start, s.End, s.Text)));
    }

    /// <summary>Attach a 0–99 virality-style score and Hook / Flow / Value reasons. Does not change which spans were picked.</summary>
    public static List<ShortProposal> AttachScores(List<ShortProposal> picked, ContentInfo? info, double duration)
    {
        var words = WordsOf(info);
        return picked.Select(p =>
        {
            var h = ShortsScore.Heuristic(p.Start, p.End, words, p.Score);
            var b = ShortsScore.Blend(h, null, p.Score);
            return p with { Viral = b.Score, Hook = b.Hook, Flow = b.Flow, Value = b.Value };
        }).ToList();
    }

    /// <summary>Optional LLM pass: parse hints, snap to sentence / pause edges, blend with the heuristic and planner scores.
    /// When <paramref name="llm"/> is empty the heuristic proposals stay as they are.</summary>
    public static List<ShortProposal> BlendLlm(List<ShortProposal> heuristic, IReadOnlyList<LlmClipHint> llm, ContentInfo? info, double duration, double maxDur)
    {
        if (llm.Count == 0) return heuristic;
        var words = WordsOf(info);
        var extra = new List<ShortProposal>();
        foreach (var hint in llm)
        {
            var (a, b) = ShortsScore.SnapToSpeech(hint.Start, hint.End, words, duration);
            (a, b) = NormalizeSpan(a, b, duration, maxDur);
            if (b - a < MinDur - 1e-6) continue;
            var h = ShortsScore.Heuristic(a, b, words, 2.4);
            var blended = ShortsScore.Blend(h, hint, 2.4);
            extra.Add(new ShortProposal(a, b, blended.Label, 2.4 + blended.Score / 40.0, "language model + speech", blended.Score, blended.Hook, blended.Flow, blended.Value));
        }
        var merged = heuristic.Concat(extra).ToList();
        return AttachScoresKeepViral(PickBest(merged), words);
    }

    static List<ShortProposal> AttachScoresKeepViral(List<ShortProposal> picked, List<TimedWord> words) =>
        picked.Select(p =>
        {
            if (p.Viral > 0 && p.Hook.Length > 0) return p;
            var h = ShortsScore.Blend(ShortsScore.Heuristic(p.Start, p.End, words, p.Score), null, p.Score);
            return p with { Viral = h.Score, Hook = h.Hook, Flow = h.Flow, Value = h.Value };
        }).ToList();
}

/// <summary>Auto-create Shorts: analyze the active sequence and add 9:16 sequences to the project.</summary>
sealed class ShortsWindow : Window
{
    readonly MainWindow main; readonly Editor ed;
    readonly StackPanel listPanel = new();
    readonly TextBlock status = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    readonly Slider maxLen = new() { Minimum = 30, Maximum = 180, Value = ShortsPlanner.DefaultMaxDur, TickFrequency = 15, IsSnapToTickEnabled = true };
    readonly TextBlock maxLenSecs = new() { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) };
    readonly TextBox promptBox = new() { Margin = new Thickness(0, 4, 0, 0) };
    readonly CheckBox autoEdit = new() { Content = "Auto-edit each new Short (Medium)", Margin = new Thickness(0, 8, 0, 0) };
    readonly CheckBox llmOn = new() { Content = "Use a language model (opt-in)", Margin = new Thickness(0, 8, 0, 0) };
    readonly ComboBox llmMode = new() { Margin = new Thickness(0, 4, 0, 0) };
    readonly TextBox llmEndpoint = new() { Margin = new Thickness(0, 4, 0, 0) };
    readonly TextBox llmModel = new() { Margin = new Thickness(0, 4, 0, 0) };
    readonly PasswordBox llmKey = new() { Margin = new Thickness(0, 4, 0, 0) };
    readonly StackPanel llmBox = new() { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    readonly Button closeBtn;
    readonly Button cancelBtn;
    List<ShortProposal> proposals = new();
    readonly HashSet<ShortProposal> chosen = new();
    CancellationTokenSource? analyzeCts;
    Task? analyzeTask;
    bool busy;

    internal Button CloseButton => closeBtn;
    internal Button CancelButton => cancelBtn;
    internal TextBlock StatusText => status;
    internal TextBox PromptBox => promptBox;
    internal CheckBox AutoEditBox => autoEdit;
    internal CheckBox LlmToggle => llmOn;
    internal StackPanel LlmFields => llmBox;
    internal IReadOnlyList<ShortProposal> Proposals => proposals;
    internal int ChosenCount => chosen.Count;
    internal bool Busy => busy;
    internal Task? AnalyzeTask => analyzeTask;

    public ShortsWindow(MainWindow main, Editor ed)
    {
        this.main = main; this.ed = ed;
        status.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        Title = "Auto-create Shorts"; Width = 900; Height = 680; MinWidth = 720; MinHeight = 480;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.Transparent;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; UseLayoutRounding = true;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 44, GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(8), UseAeroCaptionButtons = false });
        var root = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Glass.Tint");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Glass.Edge");
        Content = root;
        SourceInitialized += (_, _) => AlertWindow.Backdrop(this, root);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { RequestClose(); e.Handled = true; } };
        Closing += (_, _) => analyzeCts?.Cancel();

        var grid = new Grid { Margin = new Thickness(16, 0, 16, 16), ClipToBounds = true };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new DockPanel();
        closeBtn = new Button { Content = "", FontSize = 10, Style = (Style)main.FindResource("Icon"), Width = 36, Height = 30, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Close" };
        System.Windows.Automation.AutomationProperties.SetName(closeBtn, "Close");
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(closeBtn, true);
        closeBtn.Click += (_, _) => RequestClose();
        DockPanel.SetDock(closeBtn, Dock.Right);
        head.Children.Add(closeBtn);
        head.Children.Add(Th(new TextBlock { Text = "Auto-create Shorts", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, "B.Fg"));
        Grid.SetRow(head, 0); Panel.SetZIndex(head, 1); grid.Children.Add(head);

        var body = new DockPanel();
        var intro = new TextBlock
        {
            Text = "Finds vertical Short candidates from markers, speech or on-screen text, loud audio, and shot changes on V1 (ffmpeg scene score). "
                 + "Each proposal gets a 0–99 score with Hook, Flow and Value reasons. Type a prompt to prefer certain moments, the way OpusClip does. "
                 + "An optional language model (off by default) can propose extra spans from the transcript. "
                 + "Each Short is a new 1080×1920 sequence (Fill layout).",
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 8)
        };
        intro.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        DockPanel.SetDock(intro, Dock.Top); body.Children.Add(intro);

        var foot = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(Th(new TextBlock { Text = "Find clips about (optional)", FontWeight = FontWeights.SemiBold }, "B.Fg"));
        promptBox.ToolTip = "Example: the best aha moments, money, a failure story";
        foot.Children.Add(promptBox);
        foot.Children.Add(Th(new TextBlock { Text = "Max length per Short", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) }, "B.Fg"));
        foot.Children.Add(maxLen);
        maxLenSecs.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        UpdateMaxLenLabel();
        maxLen.ValueChanged += (_, _) => UpdateMaxLenLabel();
        foot.Children.Add(maxLenSecs);
        foot.Children.Add(autoEdit);
        var S = AppSettings.Current;
        llmOn.IsChecked = S.LlmEnabled;
        llmMode.Items.Add("Local (Ollama or llama.cpp on this PC)");
        llmMode.Items.Add("Cloud (your own API key)");
        llmMode.SelectedIndex = S.LlmMode == "cloud" ? 1 : 0;
        llmEndpoint.Text = string.IsNullOrWhiteSpace(S.LlmEndpoint) ? "http://127.0.0.1:11434/v1" : S.LlmEndpoint;
        llmModel.Text = string.IsNullOrWhiteSpace(S.LlmModel) ? "llama3.2" : S.LlmModel;
        llmKey.Password = S.LlmApiKey ?? "";
        llmBox.Children.Add(Dim("Local stays on this PC. Cloud uses only the key you paste — nothing is uploaded unless you turn this on."));
        llmBox.Children.Add(llmMode);
        llmBox.Children.Add(Dim("Endpoint"));
        llmBox.Children.Add(llmEndpoint);
        llmBox.Children.Add(Dim("Model"));
        llmBox.Children.Add(llmModel);
        llmBox.Children.Add(Dim("API key (cloud only)"));
        llmBox.Children.Add(llmKey);
        llmOn.Checked += (_, _) => llmBox.Visibility = Visibility.Visible;
        llmOn.Unchecked += (_, _) => llmBox.Visibility = Visibility.Collapsed;
        llmBox.Visibility = llmOn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        foot.Children.Add(llmOn);
        foot.Children.Add(llmBox);
        var footScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 260, Content = foot };
        DockPanel.SetDock(footScroll, Dock.Bottom); body.Children.Add(footScroll);

        listPanel.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = listPanel });
        Grid.SetRow(body, 1); grid.Children.Add(body);

        var actions = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var analyze = Btn("Analyze again", () => analyzeTask = AnalyzeAsync());
        var create = new Button { Content = "Create selected Shorts", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        create.SetResourceReference(StyleProperty, "Primary");
        create.Click += (_, _) => Create();
        var exportAll = Btn("Export all Shorts", () => main.ExportAllShorts());
        exportAll.ToolTip = "Add every Short sequence to the render queue (YouTube Shorts preset)";
        var calendar = Btn("Posting calendar…", () => main.OpenPostCalendar());
        calendar.ToolTip = "Schedule YouTube and Facebook posts from the upload queue";
        cancelBtn = Btn("Cancel", RequestClose);
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(analyze);
        row.Children.Add(Btn("Select all", () => { foreach (var p in proposals) chosen.Add(p); RenderList(); }));
        row.Children.Add(Btn("Select none", () => { chosen.Clear(); RenderList(); }));
        row.Children.Add(cancelBtn);
        actions.Children.Add(row);
        actions.Children.Add(create);
        var exportRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        exportRow.Children.Add(exportAll);
        exportRow.Children.Add(calendar);
        actions.Children.Add(exportRow);
        actions.Children.Add(status);
        Grid.SetRow(actions, 2); grid.Children.Add(actions);
        root.Child = grid;

        Loaded += (_, _) => analyzeTask = AnalyzeAsync();
    }

    internal void RequestClose()
    {
        analyzeCts?.Cancel();
        if (IsVisible) Close();
    }

    static T Th<T>(T e, string key) where T : FrameworkElement { e.SetResourceReference(TextBlock.ForegroundProperty, key); return e; }
    TextBlock Dim(string s) => Th(new TextBlock { Text = s, FontSize = 11.5, TextWrapping = TextWrapping.Wrap }, "B.Fg.Dim");
    Button Btn(string text, Action a) { var b = new Button { Content = text, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 8, 6) }; b.Click += (_, _) => a(); return b; }

    void UpdateMaxLenLabel() => maxLenSecs.Text = $"{maxLen.Value:0} seconds";

    void RenderList()
    {
        listPanel.Children.Clear();
        if (proposals.Count == 0)
        {
            listPanel.Children.Add(Dim("No Short-sized spans found — try markers, speech (Whisper), or a longer video."));
            return;
        }
        foreach (var p in proposals)
        {
            var card = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "B.Input.Bg"); card.SetResourceReference(Border.BorderBrushProperty, "B.Input.Border");
            var dp = new DockPanel();
            var cb = new CheckBox { IsChecked = chosen.Contains(p), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
            cb.Click += (_, _) => { if (cb.IsChecked == true) chosen.Add(p); else chosen.Remove(p); };
            DockPanel.SetDock(cb, Dock.Left); dp.Children.Add(cb);
            var play = new Button { Content = "", FontSize = 12, Style = (Style)main.FindResource("Icon"), Width = 28, ToolTip = "Go to this range in the timeline" };
            System.Windows.Automation.AutomationProperties.SetName(play, "Go to " + p.Label);
            play.Click += (_, _) => { ed.Seek(p.Start); ed.MarkIn = p.Start; ed.MarkOut = p.End; };
            DockPanel.SetDock(play, Dock.Right); dp.Children.Add(play);
            var col = new StackPanel();
            var title = new DockPanel();
            var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            badge.SetResourceReference(Border.BackgroundProperty, "B.Accent");
            var badgeTx = new TextBlock { Text = p.Viral > 0 ? p.Viral.ToString() : "—", FontWeight = FontWeights.Bold, FontSize = 12 };
            badgeTx.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent.Fg");
            badge.Child = badgeTx;
            DockPanel.SetDock(badge, Dock.Right); title.Children.Add(badge);
            title.Children.Add(Th(new TextBlock { Text = p.Label, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, "B.Fg"));
            col.Children.Add(title);
            col.Children.Add(Dim($"{TimeUtil.Format(p.Start, false)} – {TimeUtil.Format(p.End, false)} ({p.End - p.Start:0.#} s) · score {p.Viral} · {p.Why}"));
            if (p.Hook.Length > 0) col.Children.Add(Dim($"Hook: {p.Hook}"));
            if (p.Flow.Length > 0) col.Children.Add(Dim($"Flow: {p.Flow}"));
            if (p.Value.Length > 0) col.Children.Add(Dim($"Value: {p.Value}"));
            dp.Children.Add(col);
            card.Child = dp;
            listPanel.Children.Add(card);
        }
    }

    async Task AnalyzeAsync()
    {
        analyzeCts?.Cancel();
        analyzeCts = new CancellationTokenSource();
        var ct = analyzeCts.Token;
        busy = true;
        status.Text = "Analyzing…";
        proposals.Clear(); chosen.Clear(); RenderList();
        var notes = new List<string>();
        try
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            ContentInfo? info = main.LastAnalysis;
            var ff = Exporter.FindFfmpeg();
            if (ff == null) notes.Add("ffmpeg is missing — shot changes and loudness are skipped.");
            if (!Whisper.Present) notes.Add("Whisper is not installed — speech hooks are skipped.");
            if (info == null || !info.HasSpeech)
            {
                if (Whisper.Present && ff != null)
                {
                    status.Text = "Listening for speech (Whisper)…";
                    info = await Analyzer.AnalyzeAsync(ed, main.ProjectTitle, new Progress<(double p, string what)>(x => status.Text = x.what), ct, models: true);
                    main.LastAnalysis = info;
                }
                else info = await Analyzer.AnalyzeAsync(ed, main.ProjectTitle, null, ct, models: false);
            }
            List<(Clip, List<double>)>? scenes = null;
            if (ff != null)
            {
                var vids = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video && ed.MediaOf(c) is { Seq: null, Offline: false } m && m.Type == ClipKind.Video).ToList();
                if (vids.Count > 0)
                {
                    status.Text = "Finding shot changes on V1…";
                    scenes = new List<(Clip, List<double>)>();
                    for (int i = 0; i < vids.Count; i++)
                    {
                        var c = vids[i]; var m = ed.MediaOf(c)!; var (lo, hi) = TimeMap.Span(c);
                        var hits = await Task.Run(() => SceneDetect.Find(ff, m, lo, hi, 50, 0.5, ct), ct);
                        scenes.Add((c, hits));
                        status.Text = $"Shot changes: clip {i + 1} of {vids.Count}…";
                    }
                }
            }
            status.Text = "Finding loud moments…";
            List<HookMoment> loud = new();
            if (ff != null)
            {
                var srcs = Mixer.Sources(ed, Transitions.Compute(ed), new()).ToArray();
                var master = Mixer.MasterOf(ed);
                double duration = ed.End;
                loud = await Task.Run(() => Hooks.FromLoudness(srcs, master, duration, ct), ct);
            }
            double maxDur = maxLen.Value;
            string prompt = promptBox.Text.Trim();
            proposals = ShortsPlanner.Plan(ed, info, scenes, maxDur, loud, prompt);
            SaveLlmSettings();
            if (llmOn.IsChecked == true)
            {
                var words = ShortsPlanner.WordsOf(info);
                if (words.Count == 0)
                    notes.Add("Language model skipped — transcribe speech first. Heuristic proposals kept.");
                else
                {
                    status.Text = "Asking the language model for hook-to-payoff spans…";
                    try
                    {
                        var settings = CurrentLlm();
                        string llmPrompt = ShortsScore.BuildPrompt(words, ed.End, maxDur);
                        if (prompt.Length > 0) llmPrompt += "\nUser request: " + prompt;
                        string raw = await LlmClient.CompleteAsync(settings, llmPrompt, ct);
                        var hints = ShortsScore.ParseLlmJson(raw);
                        proposals = ShortsPlanner.BlendLlm(proposals, hints, info, ed.End, maxDur);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        notes.Add("Language model failed — heuristic proposals kept. " + ex.Message);
                    }
                }
            }
            chosen.Clear();
            foreach (var p in proposals) chosen.Add(p);
            RenderList();
            string done = proposals.Count == 0
                ? "Nothing to propose — need at least 15 s of timeline and one strong signal."
                : $"{proposals.Count} proposal{(proposals.Count == 1 ? "" : "s")}. Tick the ones to keep, then create sequences (review in the Project panel; open each to fine-tune pan with Auto reframe).";
            status.Text = notes.Count == 0 ? done : done + " " + string.Join(" ", notes);
        }
        catch (OperationCanceledException) { if (IsLoaded) status.Text = "Analysis cancelled."; }
        catch (Exception ex) { status.Text = "Analysis failed: " + ex.Message; }
        finally { busy = false; }
    }

    void Create()
    {
        var picked = proposals.Where(chosen.Contains).OrderBy(p => p.Start).ToList();
        if (picked.Count == 0) { status.Text = "Select at least one proposal."; return; }
        var fmt = ShortsPlanner.ShortFormat(ed);
        var plans = picked.Select((p, i) => (p.Start, p.End, Regex.Replace(p.Label, @"[^\w\s\-#]+", "").Trim().Length > 0 ? "Short — " + p.Label : $"Short {i + 1:00}")).ToList();
        var made = ed.CreateShortSequences(plans, fmt);
        if (made.Count == 0) { status.Text = "Could not create sequences (empty ranges or offline media)."; return; }
        ed.Activate(made[0]);
        if (autoEdit.IsChecked == true) _ = AutoEditCreatedAsync(made);
        status.Text = $"Created {made.Count} Short sequence{(made.Count == 1 ? "" : "s")} in the Project panel. Open each to preview; use Auto reframe on V1 in Fill layout if needed; export with YouTube Shorts preset.";
    }

    async Task AutoEditCreatedAsync(List<Sequence> sequences)
    {
        var home = ed.Seq;
        try
        {
            status.Text = "Auto-editing new Shorts…";
            foreach (var sq in sequences)
            {
                ed.Activate(sq);
                await AutoEditEngine.ApplyAsync(main, ed, AutoEditLevel.Medium, main.LastAnalysis, new Progress<string>(s => status.Text = s), CancellationToken.None);
            }
            status.Text = $"Auto-edit applied to {sequences.Count} Short sequence{(sequences.Count == 1 ? "" : "s")}.";
        }
        catch (Exception ex) { status.Text = "Auto-edit: " + ex.Message; }
        finally { ed.Activate(home); }
    }

    LlmSettings CurrentLlm() => new()
    {
        Enabled = llmOn.IsChecked == true,
        Mode = llmMode.SelectedIndex == 1 ? "cloud" : "local",
        Endpoint = llmEndpoint.Text.Trim(),
        Model = llmModel.Text.Trim(),
        ApiKey = llmKey.Password,
    };

    void SaveLlmSettings()
    {
        var s = AppSettings.Current;
        var n = CurrentLlm();
        s.LlmEnabled = n.Enabled; s.LlmMode = n.Mode; s.LlmEndpoint = n.Endpoint; s.LlmModel = n.Model; s.LlmApiKey = n.ApiKey;
        if (!AppSettings.ReadOnly) AppSettings.Save();
    }
}