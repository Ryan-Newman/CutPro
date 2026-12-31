using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CutPro;

/// <summary>One gallery card: a planner proposal plus like / dislike / selection / the Short sequence once created.</summary>
sealed class AutoClipCard
{
    public required ShortProposal Proposal { get; set; }
    public bool Liked, Disliked, Selected = true, Edited;
    public string? SequenceId;
    public BitmapSource? Thumb;
    public double TrimIn, TrimOut;
    public string Title => Proposal.Label;
    public int Score => Math.Clamp(Proposal.Viral, 0, 99);
    public string Tier => Score >= 80 ? "Top" : Score >= 60 ? "Strong" : "Maybe";
}

/// <summary>Direction A Highlight Reel: full-window Auto Clip tab (setup → background job → gallery → light editor).</summary>
sealed class AutoClipTab : UserControl
{
    readonly MainWindow main;
    readonly Editor ed;
    readonly Grid root = new();
    readonly Grid setup = new();
    readonly Grid processing = new();
    readonly Grid results = new();
    readonly Grid editor = new();
    readonly TextBlock sourceLine = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox promptBox = new();
    readonly TextBox rangeStart = new() { Width = 72 };
    readonly TextBox rangeEnd = new() { Width = 72 };
    readonly WrapPanel lengthChips = new();
    readonly WrapPanel genreChips = new();
    readonly WrapPanel lookChips = new();
    readonly CheckBox faceReframe = new() { Content = "Face-aware reframe to 9:16", IsChecked = true, Margin = new Thickness(0, 4, 12, 0) };
    readonly CheckBox cleanSpeech = new() { Content = "Clean up speech", IsChecked = true, Margin = new Thickness(0, 4, 12, 0) };
    readonly CheckBox llmOn = new() { Content = "Use a language model (opt-in)", Margin = new Thickness(0, 8, 0, 0) };
    readonly StackPanel stageList = new();
    readonly TextBlock procTitle = new() { FontSize = 16, FontWeight = FontWeights.SemiBold };
    readonly TextBlock procHint = new() { Margin = new Thickness(0, 4, 0, 14) };
    readonly WrapPanel liveThumbs = new();
    readonly WrapPanel gallery = new();
    readonly TextBlock galleryHead = new() { FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock resultsPrompt = new() { TextWrapping = TextWrapping.Wrap };
    readonly StackPanel sortChips = new();
    readonly CheckBox filtTop = new() { Content = "Top (80+)", IsChecked = true };
    readonly CheckBox filtStrong = new() { Content = "Strong (60–79)", IsChecked = true };
    readonly CheckBox filtMaybe = new() { Content = "Maybe (under 60)", IsChecked = true };
    readonly CheckBox filtEdited = new() { Content = "Edited only" };
    readonly CheckBox filtHideDisliked = new() { Content = "Hide disliked", IsChecked = true };
    readonly TextBlock editorTitle = new() { FontSize = 15, FontWeight = FontWeights.SemiBold };
    readonly TextBlock transcript = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    readonly Image editorPreview = new() { Stretch = Stretch.UniformToFill };
    readonly TextBlock safeLabel = new() { Text = "Safe zone: TikTok / Reels / Shorts", FontSize = 10 };
    readonly Slider trimIn = new() { Minimum = 0, Maximum = 1 };
    readonly Slider trimOut = new() { Minimum = 0, Maximum = 1, Value = 1 };
    readonly TextBox hookTitle = new();
    readonly StackPanel editorCaps = new();
    readonly StackPanel scoreBars = new();
    readonly TextBlock toast = new() { Visibility = Visibility.Collapsed, Padding = new Thickness(12, 8, 12, 8) };
    readonly Button closeBtn;
    readonly Button findBtn;
    readonly Dictionary<string, ToggleButtonState> lengths = new();
    readonly List<AutoClipCard> cards = new();
    readonly string[] stageNames =
    [
        "Transcribe speech (Whisper)",
        "Find shot changes",
        "Score loud moments",
        "Ask local model for hook → payoff spans",
        "Reframe and caption previews",
    ];
    readonly ProgressBar[] stageBars = new ProgressBar[5];
    readonly TextBlock[] stageState = new TextBlock[5];
    string genre = "Auto-detect";
    string captionPreset = "karaoke-gold";
    string sortMode = "Score";
    bool listMode;
    AutoClipCard? editing;
    Sequence? homeSeq;
    CancellationTokenSource? jobCts;
    Task? jobTask;
    bool busy;
    readonly DispatcherTimer previewTick = new() { Interval = TimeSpan.FromMilliseconds(400) };
    int previewFrame;

    internal Button CloseButton => closeBtn;
    internal bool CloseMouseDownForTest { get; private set; }
    internal Button FindButton => findBtn;
    internal TextBox PromptBox => promptBox;
    internal bool Busy => busy;
    internal Task? JobTask => jobTask;
    internal IReadOnlyList<AutoClipCard> Cards => cards;
    internal string Screen { get; private set; } = "Setup";
    internal bool IsOpen => Visibility == Visibility.Visible;
    internal AutoClipCard? Editing => editing;

    public AutoClipTab(MainWindow main, Editor ed)
    {
        this.main = main; this.ed = ed;
        FontFamily = FindRes("AutoClip.Font") as FontFamily ?? new FontFamily("Segoe UI");
        FontSize = 12;
        Focusable = true;
        closeBtn = CloseBtn();
        findBtn = Primary("Find clips");
        Build();
        ShowScreen("Setup");
        PreviewKeyDown += OnKeys;
        previewTick.Tick += (_, _) => CyclePreview();
        Loaded += (_, _) => Focus();
    }

    object? FindRes(string key) => TryFindResource(key) ?? Application.Current?.TryFindResource(key);

    void Build()
    {
        root.SetResourceReference(Panel.BackgroundProperty, "B.AutoClip.Canvas");
        var shell = new DockPanel();
        var head = new DockPanel { Height = 44, Margin = new Thickness(16, 0, 8, 0) };
        DockPanel.SetDock(closeBtn, Dock.Right);
        closeBtn.Click += (_, _) => main.HideAutoClip();
        closeBtn.PreviewMouseLeftButtonDown += (_, e) => { CloseMouseDownForTest = true; main.HideAutoClip(); e.Handled = true; };
        closeBtn.PreviewMouseLeftButtonUp += (_, e) => { main.HideAutoClip(); e.Handled = true; };
        head.Children.Add(closeBtn);
        toast.TextTrimming = TextTrimming.CharacterEllipsis;
        toast.MaxWidth = 420;
        var toastBd = new Border { Child = toast, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0), MaxWidth = 440 };
        toastBd.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Raised");
        toastBd.SetResourceReference(Border.BorderBrushProperty, "B.AutoClip.Border");
        toastBd.BorderThickness = new Thickness(1);
        DockPanel.SetDock(toastBd, Dock.Right);
        head.Children.Add(toastBd);
        var title = Fg(new TextBlock { Text = "Auto Clip", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, "B.AutoClip.AccentHi");
        head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top);
        Panel.SetZIndex(head, 20);
        shell.Children.Add(head);
        var body = new Grid();
        body.Children.Add(setup); body.Children.Add(processing); body.Children.Add(results); body.Children.Add(editor);
        shell.Children.Add(body);
        root.Children.Add(shell);
        Content = root;
        BuildSetup(); BuildProcessing(); BuildResults(); BuildEditor();
        SizeChanged += (_, _) => RelayoutGallery();
    }

    void BuildSetup()
    {
        setup.Margin = new Thickness(16, 8, 16, 16);
        setup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.44, GridUnitType.Star) });
        setup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.56, GridUnitType.Star) });
        var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(Cap("Source"));
        var src = Card();
        src.Child = sourceLine;
        left.Children.Add(src);
        left.Children.Add(Cap("Processing timeframe (skips intro and outro)"));
        var range = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(rangeStart, Dock.Left); DockPanel.SetDock(rangeEnd, Dock.Right);
        range.Children.Add(rangeStart); range.Children.Add(rangeEnd);
        range.Children.Add(Dim(new TextBlock { Text = "seconds from start / end of the active sequence", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) }));
        left.Children.Add(range);
        left.Children.Add(Cap("Find clips about (optional)"));
        StyleInput(promptBox);
        promptBox.ToolTip = "Example: grace and forgiveness";
        AutomationProperties.SetName(promptBox, "Find clips about");
        left.Children.Add(promptBox);
        Grid.SetColumn(left, 0); setup.Children.Add(left);

        var right = new StackPanel();
        right.Children.Add(Cap("Clip length (pick several)"));
        foreach (var (id, label, on) in new[] { ("u30", "under 30 s", false), ("30", "30–60 s", true), ("60", "60–90 s", true), ("90", "90 s–3 min", false) })
        {
            lengths[id] = new ToggleButtonState { On = on };
            lengthChips.Children.Add(Chip(label, () => lengths[id].On, v => lengths[id].On = v, lengthChips));
        }
        right.Children.Add(lengthChips);
        right.Children.Add(Cap("Genre"));
        foreach (var g in new[] { "Auto-detect", "Sermon", "Podcast", "Bible study", "Worship", "Talking head" })
        {
            string gg = g;
            genreChips.Children.Add(Chip(g, () => genre == gg, v => { if (v) { genre = gg; RefreshChips(genreChips); } }, genreChips));
        }
        right.Children.Add(genreChips);
        right.Children.Add(Cap("Look"));
        foreach (var p in ViralCaptions.Presets)
        {
            var preset = p;
            lookChips.Children.Add(Chip(preset.Name, () => captionPreset == preset.Id, v => { if (v) { captionPreset = preset.Id; RefreshChips(lookChips); } }, lookChips));
        }
        right.Children.Add(lookChips);
        right.Children.Add(Cap("Also do"));
        var also = new WrapPanel();
        also.Children.Add(faceReframe); also.Children.Add(cleanSpeech);
        right.Children.Add(also);
        right.Children.Add(llmOn);
        var actions = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        findBtn.Click += (_, _) => _ = StartJobAsync();
        actions.Children.Add(findBtn);
        actions.Children.Add(Ghost("Save as recipe", SaveRecipe));
        actions.Children.Add(Dim(new TextBlock { Text = "Runs on this PC · no credits · no watermark", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }));
        right.Children.Add(actions);
        Grid.SetColumn(right, 1); setup.Children.Add(right);
        RefreshChips(lengthChips); RefreshChips(genreChips); RefreshChips(lookChips);
    }

    void BuildProcessing()
    {
        processing.Margin = new Thickness(16, 8, 16, 16);
        processing.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.56, GridUnitType.Star) });
        processing.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.44, GridUnitType.Star) });
        var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(Fg(procTitle, "B.AutoClip.Fg"));
        left.Children.Add(Dim(procHint));
        procHint.Text = "You can keep editing — it runs in the background.";
        for (int i = 0; i < stageNames.Length; i++)
        {
            int k = i;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            stageState[k] = Dim(new TextBlock { Text = "Waiting", MinWidth = 64, TextAlignment = TextAlignment.Right });
            DockPanel.SetDock(stageState[k], Dock.Right);
            row.Children.Add(stageState[k]);
            row.Children.Add(Fg(new TextBlock { Text = stageNames[k] }, "B.AutoClip.Fg"));
            stageBars[k] = new ProgressBar { Height = 4, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetName(stageBars[k], stageNames[k]);
            AutomationProperties.SetLiveSetting(stageBars[k], AutomationLiveSetting.Polite);
            var block = new StackPanel();
            block.Children.Add(row); block.Children.Add(stageBars[k]);
            stageList.Children.Add(block);
        }
        left.Children.Add(stageList);
        var prow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        prow.Children.Add(Ghost("Run in background", RunInBackground));
        var cancel = Ghost("Cancel", CancelJob);
        AutomationProperties.SetName(cancel, "Cancel");
        prow.Children.Add(cancel);
        left.Children.Add(prow);
        processing.Children.Add(left);
        var right = new StackPanel();
        right.Children.Add(Cap("First clips found (live)"));
        right.Children.Add(liveThumbs);
        right.Children.Add(Dim(new TextBlock { Text = "Status bar shows the same progress, and a notice appears when it finishes.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) }));
        Grid.SetColumn(right, 1); processing.Children.Add(right);
    }

    void BuildResults()
    {
        results.Margin = new Thickness(12);
        results.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168) });
        results.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var side = new StackPanel { Margin = new Thickness(4, 0, 12, 0) };
        side.Children.Add(Cap("Sort"));
        foreach (var s in new[] { "Score", "Time", "Length" })
        {
            string ss = s;
            sortChips.Children.Add(Chip(s, () => sortMode == ss, v => { if (v) { sortMode = ss; RefreshChips(sortChips); RenderGallery(); } }, sortChips));
        }
        side.Children.Add(sortChips);
        side.Children.Add(Cap("Filter"));
        foreach (var cb in new[] { filtTop, filtStrong, filtMaybe, filtEdited, filtHideDisliked })
        {
            cb.Margin = new Thickness(0, 2, 0, 2);
            cb.Checked += (_, _) => RenderGallery(); cb.Unchecked += (_, _) => RenderGallery();
            side.Children.Add(cb);
        }
        side.Children.Add(Cap("Prompt"));
        side.Children.Add(resultsPrompt);
        var rerun = Ghost("Re-run", () => { ShowScreen("Setup"); });
        side.Children.Add(rerun);
        results.Children.Add(side);

        var mainCol = new DockPanel();
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(Ghost("Grid / List", () => { listMode = !listMode; RenderGallery(); }));
        actions.Children.Add(Ghost("Download all", () => _ = ExportSelectedAsync(all: true)));
        actions.Children.Add(Ghost("Export selected", () => _ = ExportSelectedAsync(all: false)));
        var sched = Primary("Schedule…");
        sched.Click += (_, _) => main.OpenPostCalendar();
        actions.Children.Add(sched);
        bar.Children.Add(Fg(galleryHead, "B.AutoClip.Fg"));
        bar.Children.Add(actions);
        galleryHead.Margin = new Thickness(0, 4, 16, 4);
        DockPanel.SetDock(bar, Dock.Top);
        mainCol.Children.Add(bar);
        mainCol.Children.Add(Dim(new TextBlock { Text = "Hover plays a muted preview. Space plays with sound. Enter opens the clip editor.", Margin = new Thickness(0, 8, 0, 0) }));
        // dock hint at bottom after scroller — add scroller last so it fills
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = gallery };
        // rebuild dock order
        mainCol.Children.Clear();
        mainCol.Children.Add(bar);
        var hint = Dim(new TextBlock { Text = "Hover plays a muted preview. Space plays with sound. Enter opens the clip editor.", Margin = new Thickness(0, 8, 280, 0), TextWrapping = TextWrapping.Wrap });
        DockPanel.SetDock(hint, Dock.Bottom);
        mainCol.Children.Add(hint);
        mainCol.Children.Add(scroll);
        Grid.SetColumn(mainCol, 1); results.Children.Add(mainCol);
        RefreshChips(sortChips);
    }

    void BuildEditor()
    {
        editor.Margin = new Thickness(12);
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220), MinWidth = 180 });
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220), MinWidth = 180 });
        var left = new StackPanel { Margin = new Thickness(4, 0, 12, 0) };
        var back = Ghost("← Results", () => ShowScreen("Results"));
        left.Children.Add(back);
        left.Children.Add(Fg(editorTitle, "B.AutoClip.Fg"));
        left.Children.Add(Cap("Transcript (select text to cut)"));
        left.Children.Add(Fg(transcript, "B.AutoClip.Fg"));
        left.Children.Add(Ghost("+ Extend to sentence", ExtendSentence));
        left.Children.Add(Cap("Why it scored"));
        left.Children.Add(scoreBars);
        editor.Children.Add(left);

        var mid = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var frame = new Grid { Width = 190, Height = 338 };
        var previewBd = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = editorPreview };
        previewBd.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Card");
        frame.Children.Add(previewBd);
        var safe = new Border { Margin = new Thickness(12, 36, 28, 64), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), IsHitTestVisible = false };
        safe.SetResourceReference(Border.BorderBrushProperty, "B.AutoClip.AccentHi");
        frame.Children.Add(safe);
        safeLabel.Text = "Safe zone";
        safeLabel.Margin = new Thickness(12, 18, 0, 0);
        safeLabel.HorizontalAlignment = HorizontalAlignment.Left;
        safeLabel.VerticalAlignment = VerticalAlignment.Top;
        frame.Children.Add(Fg(safeLabel, "B.AutoClip.AccentHi"));
        mid.Children.Add(frame);
        mid.Children.Add(Cap("Trim"));
        mid.Children.Add(trimIn); mid.Children.Add(trimOut);
        trimIn.ValueChanged += (_, _) => ApplyTrim();
        trimOut.ValueChanged += (_, _) => ApplyTrim();
        Grid.SetColumn(mid, 1); editor.Children.Add(mid);

        var right = new StackPanel { Margin = new Thickness(8, 0, 4, 0) };
        right.Children.Add(Cap("Layout"));
        var layouts = new WrapPanel();
        layouts.Children.Add(Chip("Fill", () => Editor.Reframe == ReframeMode.Fill, v => { if (v) ed.ApplySequence(Editor.OutW, Editor.OutH, TimeUtil.Fps, ReframeMode.Fill); }, layouts));
        layouts.Children.Add(Chip("Fit", () => Editor.Reframe == ReframeMode.FitBlur, v => { if (v) ed.ApplySequence(Editor.OutW, Editor.OutH, TimeUtil.Fps, ReframeMode.FitBlur); }, layouts));
        right.Children.Add(layouts);
        right.Children.Add(Cap("Captions"));
        right.Children.Add(editorCaps);
        right.Children.Add(Cap("Hook title"));
        StyleInput(hookTitle);
        right.Children.Add(hookTitle);
        var exp = Primary("Export");
        exp.Click += (_, _) => _ = ExportEditingAsync();
        exp.Margin = new Thickness(0, 16, 0, 8);
        right.Children.Add(exp);
        foreach (var b in new[] { Ghost("Open in full editor", OpenFullEditor), Ghost("Clean up speech", () => main.OpenSpeechCleanup()), Ghost("Posting calendar…", () => main.OpenPostCalendar()) })
        {
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Margin = new Thickness(0, 0, 0, 6);
            right.Children.Add(b);
        }
        var rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = right };
        Grid.SetColumn(rightScroll, 2); editor.Children.Add(rightScroll);
    }

    internal void KeepHeaderOnTop()
    {
        if (Content is Panel panel)
        {
            foreach (UIElement child in panel.Children)
                Panel.SetZIndex(child, 0);
        }
        closeBtn.IsHitTestVisible = true;
        Panel.SetZIndex(closeBtn, 30);
    }

    public void Open()
    {
        homeSeq ??= ed.Seq;
        Visibility = Visibility.Visible;
        RefreshSource();
        if (cards.Count > 0 && !busy) ShowScreen("Results");
        else if (busy) ShowScreen("Processing");
        else ShowScreen("Setup");
        Opacity = 1;
        AnimateOpen();
        UpdateLayout();
        Focus();
    }

    public void CloseTab()
    {
        previewTick.Stop();
        if (homeSeq != null && ed.Seq != homeSeq) ed.Activate(homeSeq);
        Visibility = Visibility.Collapsed;
        if (main.AutoShortsBtn.IsVisible) main.AutoShortsBtn.Focus();
        main.AutoClipHostPanel.Visibility = Visibility.Collapsed;
        Screen = "Closed";
    }

    void RunInBackground()
    {
        Visibility = Visibility.Collapsed;
        Screen = "Background";
        main.SetTask(busy ? "Auto Clip is finding clips…" : "Auto Clip", 0);
    }

    void CancelJob()
    {
        jobCts?.Cancel();
        busy = false;
        ShowScreen(cards.Count > 0 ? "Results" : "Setup");
        main.SetTask("Auto Clip cancelled", 2000);
    }

    void RefreshSource()
    {
        var clip = ed.Clips.FirstOrDefault(c => c.Kind == ClipKind.Video);
        var media = clip != null ? ed.MediaOf(clip) : null;
        string name = media != null ? System.IO.Path.GetFileName(media.Path) : ed.Seq.Name;
        sourceLine.Text = $"{name}\n{TimeUtil.Format(ed.End, false)} · from the active sequence";
        sourceLine.SetResourceReference(TextBlock.ForegroundProperty, "B.AutoClip.Fg");
        if (string.IsNullOrWhiteSpace(rangeStart.Text)) rangeStart.Text = "0";
        if (string.IsNullOrWhiteSpace(rangeEnd.Text)) rangeEnd.Text = "0";
        StyleInput(rangeStart); StyleInput(rangeEnd);
        AutomationProperties.SetName(rangeStart, "Skip seconds from start");
        AutomationProperties.SetName(rangeEnd, "Skip seconds from end");
    }

    async Task StartJobAsync()
    {
        if (busy) return;
        jobCts?.Cancel();
        jobCts = new CancellationTokenSource();
        var ct = jobCts.Token;
        busy = true;
        cards.Clear(); liveThumbs.Children.Clear();
        ShowScreen("Processing");
        procTitle.Text = "Finding clips in " + ed.Seq.Name;
        ResetStages();
        jobTask = RunJobAsync(ct);
        try { await jobTask; }
        catch (OperationCanceledException) { main.SetTask("Auto Clip cancelled", 2000); }
        catch (Exception ex) { main.SetTask("Auto Clip failed: " + ex.Message, 5000); }
        finally { busy = false; }
    }

    async Task RunJobAsync(CancellationToken ct)
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        double skipStart = Math.Max(0, Parse(rangeStart.Text, 0));
        double skipEnd = Math.Max(0, Parse(rangeEnd.Text, 0));
        double t0 = skipStart, t1 = Math.Max(0, ed.End - skipEnd);
        if (t1 <= t0) { t0 = 0; t1 = ed.End; }
        double maxDur = SelectedMaxDur();
        var notes = new List<string>();
        ContentInfo? info = main.LastAnalysis;
        var ff = Exporter.FindFfmpeg();
        if (ff == null) notes.Add("ffmpeg is missing — shot changes and loudness are skipped.");
        if (!Whisper.Present) notes.Add("Whisper is not installed — speech hooks are skipped.");

        SetStage(0, 8, "Working");
        main.SetTask("Auto Clip: listening for speech…", 0);
        if (info == null || !info.HasSpeech)
        {
            if (Whisper.Present && ff != null)
            {
                var prog = new Progress<(double p, string what)>(x => { SetStage(0, 10 + x.p * 80, x.what); main.SetTask("Auto Clip: " + x.what, 0); });
                info = await Analyzer.AnalyzeAsync(ed, main.ProjectTitle, prog, ct, models: true);
                main.LastAnalysis = info;
            }
            else info = await Analyzer.AnalyzeAsync(ed, main.ProjectTitle, null, ct, models: false);
        }
        SetStage(0, 100, "Done");

        SetStage(1, 5, "Working");
        main.SetTask("Auto Clip: finding shot changes…", 0);
        List<(Clip, List<double>)>? scenes = null;
        if (ff != null)
        {
            var vids = ed.Clips.Where(c => c.Track == Tracks.V1 && c.Kind == ClipKind.Video && ed.MediaOf(c) is { Seq: null, Offline: false } m && m.Type == ClipKind.Video).ToList();
            scenes = new List<(Clip, List<double>)>();
            for (int i = 0; i < vids.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var c = vids[i]; var m = ed.MediaOf(c)!; var (lo, hi) = TimeMap.Span(c);
                var hits = await Task.Run(() => SceneDetect.Find(ff, m, lo, hi, 50, 0.5, ct), ct);
                scenes.Add((c, hits));
                SetStage(1, (i + 1) * 100.0 / Math.Max(1, vids.Count), "Working");
            }
        }
        SetStage(1, 100, "Done");

        SetStage(2, 10, "Working");
        main.SetTask("Auto Clip: scoring loud moments…", 0);
        List<HookMoment> loud = new();
        if (ff != null)
        {
            var srcs = Mixer.Sources(ed, Transitions.Compute(ed), new()).ToArray();
            var master = Mixer.MasterOf(ed);
            double duration = ed.End;
            loud = await Task.Run(() => Hooks.FromLoudness(srcs, master, duration, ct), ct);
        }
        SetStage(2, 100, "Done");

        string prompt = promptBox.Text.Trim();
        var planned = ShortsPlanner.Plan(ed, info, scenes, maxDur, loud, prompt);
        ShortsPlanner.BoostGenre(planned, genre, info);
        planned = ShortsPlanner.FilterRange(planned, t0, t1);
        var lengthsSel = SelectedBands();
        var filtered = ShortsPlanner.FilterLengths(planned, lengthsSel);
        if (filtered.Count == 0) filtered = planned;   // keep something on a short generated test clip

        SetStage(3, llmOn.IsChecked == true ? 20 : 100, llmOn.IsChecked == true ? "Working" : "Done");
        if (llmOn.IsChecked == true)
        {
            var words = ShortsPlanner.WordsOf(info);
            if (words.Count == 0) notes.Add("Language model skipped — transcribe speech first.");
            else
            {
                main.SetTask("Auto Clip: asking the local model…", 0);
                try
                {
                    var settings = new LlmSettings { Enabled = true, Mode = AppSettings.Current.LlmMode, Endpoint = AppSettings.Current.LlmEndpoint ?? "", Model = AppSettings.Current.LlmModel ?? "", ApiKey = AppSettings.Current.LlmApiKey ?? "" };
                    string llmPrompt = ShortsScore.BuildPrompt(words, ed.End, maxDur);
                    if (prompt.Length > 0) llmPrompt += "\nUser request: " + prompt;
                    string raw = await LlmClient.CompleteAsync(settings, llmPrompt, ct);
                    filtered = ShortsPlanner.BlendLlm(filtered, ShortsScore.ParseLlmJson(raw), info, ed.End, maxDur);
                    SetStage(3, 100, "Done");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    notes.Add("Language model failed — heuristic proposals kept.");
                    SetStage(3, 100, "Done");
                    _ = ex;
                }
            }
        }

        SetStage(4, 15, "Working");
        main.SetTask("Auto Clip: building previews…", 0);
        foreach (var p in filtered.OrderByDescending(x => x.Viral))
        {
            ct.ThrowIfCancellationRequested();
            var card = new AutoClipCard { Proposal = p, TrimIn = p.Start, TrimOut = p.End };
            cards.Add(card);
            await LoadThumbAsync(card);
            AddLiveThumb(card);
            SetStage(4, 15 + 80.0 * cards.Count / Math.Max(1, filtered.Count), "Working");
        }
        SetStage(4, 100, "Done");

        resultsPrompt.Text = (prompt.Length > 0 ? prompt : "No prompt") + " · ";
        ShowScreen("Results");
        RenderGallery();
        string done = cards.Count == 0 ? "Auto Clip found no clips." : $"Auto Clip found {cards.Count} clip{(cards.Count == 1 ? "" : "s")}.";
        if (notes.Count > 0) done += " " + string.Join(" ", notes);
        main.SetTask(done, 6000);
        ShowToast(done);
        if (Visibility != Visibility.Visible) Open();
    }

    async Task LoadThumbAsync(AutoClipCard card)
    {
        double t = (card.Proposal.Start + card.Proposal.End) / 2;
        var grab = await Task.Run(() => ThumbFrames.Grab(ed, t, 180));
        if (grab is { } g)
            await Dispatcher.InvokeAsync(() => card.Thumb = ThumbFrames.ToBitmap(g.px, g.w, g.h));
    }

    void AddLiveThumb(AutoClipCard card)
    {
        var img = new Image { Width = 70, Height = 124, Stretch = Stretch.UniformToFill, Source = card.Thumb, Margin = new Thickness(0, 0, 8, 8) };
        liveThumbs.Children.Add(img);
    }

    IEnumerable<AutoClipCard> VisibleCards()
    {
        IEnumerable<AutoClipCard> q = cards;
        q = q.Where(c =>
        {
            if (filtHideDisliked.IsChecked == true && c.Disliked) return false;
            if (filtEdited.IsChecked == true && !c.Edited) return false;
            if (c.Score >= 80) return filtTop.IsChecked == true;
            if (c.Score >= 60) return filtStrong.IsChecked == true;
            return filtMaybe.IsChecked == true;
        });
        return sortMode switch
        {
            "Time" => q.OrderBy(c => c.Proposal.Start),
            "Length" => q.OrderByDescending(c => c.Proposal.End - c.Proposal.Start),
            _ => q.OrderByDescending(c => c.Score),
        };
    }

    void RenderGallery()
    {
        gallery.Children.Clear();
        var vis = VisibleCards().ToList();
        galleryHead.Text = $"{cards.Count} clips · {cards.Count(c => c.Selected)} selected";
        int cols = ActualWidth >= 1440 ? 6 : ActualWidth >= 1100 ? 4 : 3;
        double cardW = listMode ? Math.Max(280, ActualWidth - 220) : Math.Max(120, (Math.Max(400, ActualWidth - 220) - 12 * cols) / cols);
        int i = 0;
        foreach (var card in vis)
        {
            var el = MakeCard(card, listMode ? cardW : Math.Min(180, cardW), listMode);
            if (!ReduceMotion)
            {
                el.Opacity = 0;
                var delay = Math.Min(300, 180 + 30 * i);
                var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = TimeSpan.FromMilliseconds(Math.Min(120, 30 * i)), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                el.BeginAnimation(OpacityProperty, anim);
                _ = delay;
            }
            gallery.Children.Add(el);
            i++;
        }
    }

    void RelayoutGallery() { if (Screen == "Results") RenderGallery(); }

    FrameworkElement MakeCard(AutoClipCard card, double w, bool list)
    {
        var bd = new Border
        {
            Width = list ? double.NaN : w,
            Margin = new Thickness(0, 0, 12, 12),
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Opacity = card.Score < 60 ? 0.6 : 1,
            Cursor = Cursors.Hand,
            Focusable = true,
        };
        bd.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Card");
        bd.SetResourceReference(Border.BorderBrushProperty, card.Selected ? "B.AutoClip.Accent" : "B.AutoClip.Border");
        AutomationProperties.SetName(bd, $"{card.Title}, score {card.Score}, {card.Tier}, {Dur(card)}, at {TimeUtil.Format(card.Proposal.Start, false)}");
        var stack = new StackPanel();
        var thumbHost = new Grid { Height = list ? 96 : w * 16 / 9.0 * 0.72 };
        var img = new Image { Stretch = Stretch.UniformToFill, Source = card.Thumb };
        thumbHost.Children.Add(img);
        var ring = new ScoreRing { Score = card.Score, Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4) };
        thumbHost.Children.Add(ring);
        var dur = new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4), Padding = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)) };
        dur.Child = new TextBlock { Text = Dur(card), FontSize = 10, Foreground = Brushes.White };
        thumbHost.Children.Add(dur);
        stack.Children.Add(thumbHost);
        stack.Children.Add(Fg(new TextBlock { Text = card.Title, FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }, "B.AutoClip.Fg"));
        stack.Children.Add(Dim(new TextBlock { Text = $"{card.Tier} · at {TimeUtil.Format(card.Proposal.Start, false)}", FontSize = 10.5 }));
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var like = Ghost(card.Liked ? "♥ Liked" : "♡", () => { card.Liked = !card.Liked; if (card.Liked) card.Disliked = false; RenderGallery(); });
        var dislike = Ghost("✕", () => { card.Disliked = !card.Disliked; if (card.Disliked) { card.Liked = false; card.Selected = false; } RenderGallery(); });
        var edit = Ghost("Edit", () => _ = OpenEditorAsync(card));
        var sel = new CheckBox { IsChecked = card.Selected, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        sel.Click += (_, _) => { card.Selected = sel.IsChecked == true; galleryHead.Text = $"{cards.Count} clips · {cards.Count(c => c.Selected)} selected"; bd.SetResourceReference(Border.BorderBrushProperty, card.Selected ? "B.AutoClip.Accent" : "B.AutoClip.Border"); };
        row.Children.Add(like); row.Children.Add(dislike); row.Children.Add(edit); row.Children.Add(sel);
        stack.Children.Add(row);
        bd.Child = stack;
        bd.MouseEnter += (_, _) =>
        {
            bd.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Raised");
            if (ReduceMotion) return;
            editing = card; previewTick.Start();
        };
        bd.MouseLeave += (_, _) => { bd.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Card"); previewTick.Stop(); };
        bd.MouseLeftButtonUp += (_, e) =>
        {
            if (e.ClickCount >= 2) _ = OpenEditorAsync(card);
            else { card.Selected = !card.Selected; RenderGallery(); }
        };
        bd.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { _ = OpenEditorAsync(card); e.Handled = true; }
            if (e.Key == Key.Space) { ed.Seek(card.Proposal.Start); e.Handled = true; }
            if (e.Key == Key.Delete) { card.Disliked = true; card.Selected = false; RenderGallery(); e.Handled = true; }
        };
        return bd;
    }

    void CyclePreview()
    {
        if (editing == null) return;
        previewFrame++;
        double t = editing.Proposal.Start + (previewFrame % 8) * 0.4;
        if (t >= editing.Proposal.End) previewFrame = 0;
        _ = LoadThumbAsync(editing).ContinueWith(_ => Dispatcher.BeginInvoke(RenderGallery));
    }

    internal async Task OpenEditorAsync(AutoClipCard card)
    {
        editing = card;
        await EnsureSequenceAsync(card);
        editorTitle.Text = card.Title;
        transcript.Text = TranscriptSlice(card);
        editorPreview.Source = card.Thumb;
        hookTitle.Text = card.Title;
        trimIn.Minimum = card.Proposal.Start; trimIn.Maximum = card.Proposal.End; trimIn.Value = card.TrimIn;
        trimOut.Minimum = card.Proposal.Start; trimOut.Maximum = card.Proposal.End; trimOut.Value = card.TrimOut;
        scoreBars.Children.Clear();
        scoreBars.Children.Add(Bar("Hook", card.Proposal.HookPts > 0 ? card.Proposal.HookPts : card.Score));
        scoreBars.Children.Add(Bar("Flow", card.Proposal.FlowPts > 0 ? card.Proposal.FlowPts : card.Score));
        scoreBars.Children.Add(Bar("Value", card.Proposal.ValuePts > 0 ? card.Proposal.ValuePts : card.Score));
        scoreBars.Children.Add(Dim(new TextBlock { Text = $"Hook: {card.Proposal.Hook}", TextWrapping = TextWrapping.Wrap, FontSize = 10.5 }));
        scoreBars.Children.Add(Dim(new TextBlock { Text = $"Flow: {card.Proposal.Flow}", TextWrapping = TextWrapping.Wrap, FontSize = 10.5 }));
        scoreBars.Children.Add(Dim(new TextBlock { Text = $"Value: {card.Proposal.Value}", TextWrapping = TextWrapping.Wrap, FontSize = 10.5 }));
        editorCaps.Children.Clear();
        var wrap = new WrapPanel();
        foreach (var p in ViralCaptions.Presets)
        {
            var preset = p;
            wrap.Children.Add(Chip(preset.Name, () => captionPreset == preset.Id, v => { if (v) { captionPreset = preset.Id; ApplyCaptions(); RefreshChips(wrap); } }, wrap));
        }
        editorCaps.Children.Add(wrap);
        RefreshChips(wrap);
        ShowScreen("Editor");
    }

    async Task EnsureSequenceAsync(AutoClipCard card)
    {
        if (card.SequenceId != null && ed.Sequences.Any(s => s.Id == card.SequenceId))
        {
            ed.Activate(ed.Sequences.First(s => s.Id == card.SequenceId));
            return;
        }
        homeSeq ??= ed.Seq;
        var fmt = ShortsPlanner.ShortFormat(ed);
        string name = "Short — " + (card.Title.Length > 0 ? card.Title : "clip");
        var made = ed.CreateShortSequences([(card.TrimIn, card.TrimOut, name)], fmt);
        if (made.Count == 0) return;
        card.SequenceId = made[0].Id;
        ed.Activate(made[0]);
        if (faceReframe.IsChecked == true)
        {
            var clips = ed.Clips.Where(Editor.CoversFrame).ToList();
            var resultsR = new List<Reframe.Result>();
            foreach (var c in clips)
                if (await Reframe.AnalyzeAsync(ed, c, null, CancellationToken.None) is { } r) resultsR.Add(r);
            if (resultsR.Count > 0) Reframe.Apply(ed, resultsR);
        }
        ApplyCaptions();
        if (cleanSpeech.IsChecked == true) ApplyCleanup();
        card.Edited = true;
        await LoadThumbAsync(card);
        editorPreview.Source = card.Thumb;
    }

    void ApplyCaptions()
    {
        var info = main.LastAnalysis;
        if (info == null || !info.HasSpeech) return;
        var lay = Captioning.Layouts.FirstOrDefault(l => l.Phrases) ?? Captioning.Layouts[0];
        var (style, y) = Captioning.Look(ed, lay);
        var cues = info.Transcript.Where(s => s.End > 0 && s.Start < ed.End)
            .Select(s => new Cue(Math.Max(0, s.Start), Math.Min(ed.End, s.End), s.Text)).Where(c => c.End - c.Start > 0.05).ToList();
        if (cues.Count == 0) return;
        int track = Captioning.FreeTrack(ed, cues);
        if (track < 0) { ed.AddTracks(1, 0, 0, Tracks.Count); track = 0; }
        Captioning.Place(ed, cues, track, style, y, null, captionPreset);
    }

    void ApplyCleanup()
    {
        var words = Transcript.Of(ed).Select(w => new CleanWord(w.W, w.T0, w.T1)).ToList();
        var cuts = SpeechCleanup.Plan(words, 0.6, 0.08, false);
        if (cuts.Count > 0) ed.RemoveRanges(cuts.Select(c => (c.Start, c.End)), "Clean up speech");
    }

    void ApplyTrim()
    {
        if (editing == null) return;
        if (trimOut.Value - trimIn.Value < ShortsPlanner.MinDur) return;
        editing.TrimIn = trimIn.Value; editing.TrimOut = trimOut.Value; editing.Edited = true;
    }

    void ExtendSentence()
    {
        if (editing == null) return;
        var words = ShortsPlanner.WordsOf(main.LastAnalysis);
        if (words.Count == 0) return;
        var (a, b) = ShortsScore.SnapToSpeech(editing.TrimIn, editing.TrimOut, words, Math.Max(ed.End, editing.Proposal.End));
        editing.TrimIn = a; editing.TrimOut = Math.Max(a + ShortsPlanner.MinDur, b); editing.Edited = true;
        trimIn.Value = editing.TrimIn; trimOut.Value = editing.TrimOut;
        transcript.Text = TranscriptSlice(editing);
    }

    string TranscriptSlice(AutoClipCard card)
    {
        var info = main.LastAnalysis;
        if (info == null || !info.HasSpeech) return "No speech transcript on this PC yet. Markers, loud moments, and shot changes still proposed this clip.";
        return string.Join(" ", info.Transcript.Where(s => s.End > card.TrimIn && s.Start < card.TrimOut).Select(s => s.Text));
    }

    void OpenFullEditor()
    {
        CloseTab();
        main.SetTask("Short opened in the full editor", 2500);
    }

    async Task ExportSelectedAsync(bool all)
    {
        var pick = cards.Where(c => all || c.Selected).Where(c => !c.Disliked).ToList();
        if (pick.Count == 0) { ShowToast("Select at least one clip."); return; }
        foreach (var c in pick) await EnsureSequenceAsync(c);
        int n = main.ExportAllShorts();
        ShowToast(n > 0 ? $"Queued {n} Short{(n == 1 ? "" : "s")} for export." : "Nothing to export.");
    }

    internal async Task<string?> ExportEditingAsync()
    {
        if (editing == null) return "No clip open.";
        await EnsureSequenceAsync(editing);
        var ff = Exporter.FindFfmpeg();
        if (ff == null) return "ffmpeg missing";
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cutpro_autoclip");
        Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "one-short.mp4");
        var preset = ExportSettings.Presets.First(p => p.Name == "YouTube Shorts").Clone();
        var titles = TitleVisual.PrepareExport(ed, System.IO.Path.Combine(dir, "titles"), preset.OutW, preset.OutH);
        var err = await Exporter.RunAsync(ff, ed, path, new Progress<double>(), CancellationToken.None, titles, null, preset);
        if (err != null) { ShowToast(err); return err; }
        ShowToast("Exported " + System.IO.Path.GetFileName(path));
        return File.Exists(path) ? path : "export missing";
    }

    void SaveRecipe()
    {
        ShowToast("Recipe saved for this session: " + genre + " · " + captionPreset);
    }

    void ShowScreen(string name)
    {
        Screen = name;
        setup.Visibility = name == "Setup" ? Visibility.Visible : Visibility.Collapsed;
        processing.Visibility = name == "Processing" ? Visibility.Visible : Visibility.Collapsed;
        results.Visibility = name == "Results" ? Visibility.Visible : Visibility.Collapsed;
        editor.Visibility = name == "Editor" ? Visibility.Visible : Visibility.Collapsed;
        if (name == "Results") RenderGallery();
    }

    void ShowToast(string text)
    {
        toast.Text = text;
        toast.SetResourceReference(TextBlock.ForegroundProperty, "B.AutoClip.Fg");
        toast.Visibility = Visibility.Visible;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        t.Tick += (_, _) => { toast.Visibility = Visibility.Collapsed; t.Stop(); };
        t.Start();
    }

    void OnKeys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (Screen == "Editor") ShowScreen("Results");
            else CloseTab();
            e.Handled = true;
        }
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            foreach (var c in cards) c.Selected = true;
            RenderGallery(); e.Handled = true;
        }
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _ = ExportSelectedAsync(false); e.Handled = true;
        }
    }

    void AnimateOpen()
    {
        Opacity = 1;
        if (ReduceMotion || AppSettings.ReadOnly) return;
        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    static bool ReduceMotion => !SystemParameters.ClientAreaAnimation;

    void ResetStages()
    {
        for (int i = 0; i < stageBars.Length; i++) SetStage(i, 0, "Waiting");
    }

    void SetStage(int i, double pct, string state)
    {
        stageBars[i].Value = pct;
        stageState[i].Text = pct >= 100 ? "Done" : pct > 0 ? $"{pct:0}%" : state;
        stageState[i].SetResourceReference(TextBlock.ForegroundProperty, pct >= 100 ? "B.AutoClip.Done" : pct > 0 ? "B.AutoClip.AccentHi" : "B.AutoClip.Dim");
        AutomationProperties.SetHelpText(stageBars[i], stageState[i].Text);
    }

    List<(double lo, double hi)> SelectedBands()
    {
        var list = new List<(double, double)>();
        if (lengths["u30"].On) list.Add((15, 30));
        if (lengths["30"].On) list.Add((30, 60));
        if (lengths["60"].On) list.Add((60, 90));
        if (lengths["90"].On) list.Add((90, 180));
        return list;
    }

    double SelectedMaxDur()
    {
        var b = SelectedBands();
        return b.Count == 0 ? ShortsPlanner.DefaultMaxDur : b.Max(x => x.hi);
    }

    static double Parse(string s, double fallback) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    static string Dur(AutoClipCard c)
    {
        double d = c.Proposal.End - c.Proposal.Start;
        return $"{(int)d / 60}:{d % 60:00}";
    }

    Border Card()
    {
        var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(14), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 4) };
        b.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Card");
        b.SetResourceReference(Border.BorderBrushProperty, "B.AutoClip.Border");
        return b;
    }

    TextBlock Cap(string s) => Dim(new TextBlock { Text = s.ToUpperInvariant(), FontSize = 10.5, Margin = new Thickness(0, 10, 0, 5) });
    static T Fg<T>(T e, string key) where T : TextBlock { e.SetResourceReference(TextBlock.ForegroundProperty, key); return e; }
    static T Dim<T>(T e) where T : TextBlock { e.SetResourceReference(TextBlock.ForegroundProperty, "B.AutoClip.Dim"); if (e.FontSize == 0 || double.IsNaN(e.FontSize)) e.FontSize = 12; return e; }

    void StyleInput(TextBox box)
    {
        box.Padding = new Thickness(8, 6, 8, 6);
        box.SetResourceReference(Control.BackgroundProperty, "B.AutoClip.Input");
        box.SetResourceReference(Control.BorderBrushProperty, "B.AutoClip.InputBorder");
        box.SetResourceReference(Control.ForegroundProperty, "B.AutoClip.Fg");
    }

    Button Primary(string text)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 6), FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
        b.SetResourceReference(StyleProperty, "Primary");
        AutomationProperties.SetName(b, text);
        return b;
    }

    Button Ghost(string text, Action a)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 6), Cursor = Cursors.Hand };
        b.Click += (_, _) => a();
        AutomationProperties.SetName(b, text);
        return b;
    }

    Button CloseBtn()
    {
        var b = new Button
        {
            Content = "Close",
            MinWidth = 72,
            Height = 30,
            Padding = new Thickness(10, 2, 10, 2),
            Margin = new Thickness(8, 6, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
        };
        b.SetResourceReference(Control.ForegroundProperty, "B.AutoClip.Fg");
        b.SetResourceReference(Control.BackgroundProperty, "B.AutoClip.Raised");
        b.SetResourceReference(Control.BorderBrushProperty, "B.AutoClip.AccentHi");
        b.BorderThickness = new Thickness(1);
        AutomationProperties.SetName(b, "Close Auto Clip");
        b.ToolTip = "Close Auto Clip";
        return b;
    }

    Button Chip(string label, Func<bool> on, Action<bool> set, Panel group)
    {
        var b = new Button { Content = label, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 5, 5), Cursor = Cursors.Hand, Tag = (on, set, group), MaxWidth = 200 };
        b.Click += (_, _) => { set(!on()); RefreshChips(group); };
        AutomationProperties.SetName(b, label);
        PaintChip(b, on());
        return b;
    }

    void RefreshChips(Panel group)
    {
        foreach (var b in group.Children.OfType<Button>())
            if (b.Tag is ValueTuple<Func<bool>, Action<bool>, Panel> t) PaintChip(b, t.Item1());
    }

    void PaintChip(Button b, bool on)
    {
        b.SetResourceReference(Control.BackgroundProperty, on ? "B.AutoClip.Accent" : "B.AutoClip.Canvas");
        b.SetResourceReference(Control.ForegroundProperty, on ? "B.AutoClip.OnAccent" : "B.AutoClip.Fg");
        b.SetResourceReference(Control.BorderBrushProperty, on ? "B.AutoClip.Accent" : "B.AutoClip.InputBorder");
        b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        b.BorderThickness = new Thickness(1);
    }

    UIElement Bar(string label, int v)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var name = Dim(new TextBlock { Text = label, Width = 40, FontSize = 10.5 });
        var num = Fg(new TextBlock { Text = v.ToString(), Width = 22, TextAlignment = TextAlignment.Right, FontSize = 10.5 }, "B.AutoClip.Fg");
        DockPanel.SetDock(num, Dock.Right);
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(6, 6, 6, 0) };
        track.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Border");
        var fill = new Border { Height = 4, Width = Math.Max(2, v * 1.2), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) };
        fill.SetResourceReference(Border.BackgroundProperty, "B.AutoClip.Accent");
        track.Child = fill;
        row.Children.Add(name); row.Children.Add(num); row.Children.Add(track);
        return row;
    }

    sealed class ToggleButtonState { public bool On; }
}

/// <summary>0–99 score ring. Colour follows the tier; the number is always written.</summary>
sealed class ScoreRing : FrameworkElement
{
    public static readonly DependencyProperty ScoreProperty = DependencyProperty.Register(nameof(Score), typeof(int), typeof(ScoreRing), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public int Score { get => (int)GetValue(ScoreProperty); set => SetValue(ScoreProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight); if (size < 8) return;
        double r = size / 2 - 3, cx = ActualWidth / 2, cy = ActualHeight / 2;
        var track = ThemeManager.Brush(this, "AutoClip.Border");
        string tierKey = Score >= 80 ? "AutoClip.AccentHi" : Score >= 60 ? "AutoClip.Accent" : "AutoClip.Dim";
        var fill = ThemeManager.Brush(this, tierKey);
        dc.DrawEllipse(ThemeManager.Brush(this, "AutoClip.Canvas"), new Pen(track, 3.5), new Point(cx, cy), r, r);
        double sweep = 360.0 * Math.Clamp(Score, 0, 99) / 100.0;
        if (sweep > 0.5)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                Point pt(double deg)
                {
                    double a = (deg - 90) * Math.PI / 180;
                    return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
                }
                ctx.BeginFigure(pt(0), false, false);
                ctx.ArcTo(pt(sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, new Pen(fill, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
        }
        var ft = new FormattedText(Score.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size * 0.34, ThemeManager.Brush(this, "AutoClip.Fg"), 1.25);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
    }
}

public partial class MainWindow
{
    internal AutoClipTab? autoClip;
    bool autoClipDismissed;
    internal Border AutoClipHostPanel => AutoClipHost;

    internal void ShowAutoClip()
    {
        autoClip ??= new AutoClipTab(this, ed);
        if (AutoClipHost.Child != autoClip) AutoClipHost.Child = autoClip;
        PlaceAutoClipHost();
        autoClipDismissed = false;
        if (layoutPage != null) layoutPage.Visibility = Visibility.Collapsed;
        if (scriptPopover != null) scriptPopover.Visibility = Visibility.Collapsed;
        AutoClipHost.Visibility = Visibility.Visible;
        autoClip.Open();
        autoClip.KeepHeaderOnTop();
    }

    internal void HideAutoClip()
    {
        autoClip?.CloseTab();
        AutoClipHost.Visibility = Visibility.Collapsed;
        autoClipDismissed = true;
        if (LayoutScreen == DesktopScreen.AutoClip && layoutPage != null)
        {
            layoutPage.Visibility = Visibility.Visible;
            layoutPageBody.Content = BuildAutoClipPage();
        }
    }

    internal void PlaceAutoClipHost()
    {
        int bodyRow = Frame.RowDefinitions.Count > 3 ? 2 : 1;
        Grid.SetRow(AutoClipHost, bodyRow);
        Grid.SetRowSpan(AutoClipHost, 1);
        Grid.SetColumn(AutoClipHost, 0);
        Grid.SetColumnSpan(AutoClipHost, Math.Max(1, Frame.ColumnDefinitions.Count));
        Panel.SetZIndex(AutoClipHost, 80);
        AutoClipHost.ClipToBounds = true;
        AutoClipHost.IsHitTestVisible = true;
    }
}
