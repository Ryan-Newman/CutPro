using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CutPro;

/// <summary>Sequence format UI: the Format toggle (16:9 / Shorts 9:16 / 1:1 / 4:5) and layout in the Program monitor bar,
/// the status-bar format chip, the Sequence settings dialog, and the clip-mismatch offer for the first clip.</summary>
public partial class MainWindow
{
    bool seqSync;

    void InitSequence()
    {
        Editor.SequenceChanged += OnSequenceChanged;
        ed.FirstVideo += OfferMatch;
        OnSequenceChanged();
    }

    void OnSequenceChanged()
    {
        Pv.Resize();
        StatusSeqText.Text = $"{Editor.OutW}×{Editor.OutH} · {TimeUtil.Label(TimeUtil.Fps)} fps";
        double a = Editor.W / (double)Editor.H;
        seqSync = true;
        Fmt169.IsChecked = Math.Abs(a - 16 / 9.0) < 0.02; Fmt916.IsChecked = Math.Abs(a - 9 / 16.0) < 0.02;
        Fmt11.IsChecked = Math.Abs(a - 1) < 0.02; Fmt45.IsChecked = Math.Abs(a - 0.8) < 0.02;
        bool other = Fmt169.IsChecked != true;
        LayoutBox.Visibility = other || Editor.Reframe != ReframeMode.Fit ? Visibility.Visible : Visibility.Collapsed;
        LayoutBox.SelectedIndex = Editor.Reframe switch { ReframeMode.Fill => 0, ReframeMode.FitBlur => 1, _ => 2 };
        AutoReframeBtn.Visibility = Editor.Reframe == ReframeMode.Fill ? Visibility.Visible : Visibility.Collapsed;
        AutoShortsBtn.Visibility = ed.End >= ShortsPlanner.MinDur - 0.1 ? Visibility.Visible : Visibility.Collapsed;
        seqSync = false;
        BuildInspector(); Tl.InvalidateVisual(); Mo.InvalidateVisual(); if (Kfe.IsVisible) Kfe.InvalidateVisual();
        if (IsLoaded) Dispatcher.BeginInvoke(FitEditorTools, System.Windows.Threading.DispatcherPriority.Loaded);   // layout box / Auto reframe shown or hidden
    }

    /// <summary>The monitor's tool strip shares the row with the Program tab: when they'd overlap, drop the labels ("Format",
    /// "Objects", "Select object" keeps its ✦ icon and tooltip) and the sequence name.</summary>
    bool fittingLayout;
    void EditorGrid_SizeChanged(object? s, SizeChangedEventArgs? e) { FitEditorTools(); FitTransport(); McLayout(); }
    void FitEditorTools()
    {
        if (fittingTools) return;
        fittingTools = true;
        try { FitEditorToolsCore(); }
        finally { fittingTools = false; }
    }

    bool fittingTools;
    void FitEditorToolsCore()
    {
        var trackBtns = EditorTools.Children.OfType<Button>().Where(b => b.Tag is string t && t is "-1" or "1" or "0").ToList();
        var drawTools = new UIElement[] { ToolAI, ToolEllipse, ToolRect, ToolFree };
        void Show(bool labels, bool tracks, bool draw)
        {
            var v = labels ? Visibility.Collapsed : Visibility.Visible;
            FmtLabel.Visibility = ObjLabel.Visibility = AiLabel.Visibility = ProgramTabSub.Visibility = v;
            foreach (var b in trackBtns) b.Visibility = tracks ? Visibility.Collapsed : Visibility.Visible;
            foreach (var el in drawTools) el.Visibility = draw ? Visibility.Collapsed : Visibility.Visible;
        }
        Grid.SetRow(EditorTools, 0);
        EditorToolsRow.Height = new GridLength(0);
        Show(false, false, false);
        EditorGrid.UpdateLayout();
        if (RowOverlap(ProgramTab, EditorTools)) { Show(true, false, false); EditorGrid.UpdateLayout(); }
        if (RowOverlap(ProgramTab, EditorTools)) { Show(true, true, false); EditorGrid.UpdateLayout(); }
        if (RowOverlap(ProgramTab, EditorTools)) { Show(true, true, true); EditorGrid.UpdateLayout(); }
        if (RowOverlap(ProgramTab, EditorTools))
        {
            Show(false, false, false);
            Grid.SetRow(EditorTools, 1);
            EditorTools.HorizontalAlignment = HorizontalAlignment.Left;
            EditorToolsRow.Height = new GridLength(35);
            EditorGrid.UpdateLayout();
        }
        else EditorTools.HorizontalAlignment = HorizontalAlignment.Right;
    }

    bool RowOverlap(FrameworkElement left, FrameworkElement right)
    {
        if (!left.IsVisible || !right.IsVisible || left.ActualWidth < 1 || right.ActualWidth < 1) return false;
        var a = left.TranslatePoint(new Point(left.ActualWidth, 0), this);
        var b = right.TranslatePoint(new Point(0, 0), this);
        return a.X + 4 > b.X;
    }

    /// <summary>Play controls sit between the timecode and the duration / proxies cluster. Hide the secondary cluster when the row is too narrow.</summary>
    void FitTransport()
    {
        if (TransportBar.ActualWidth < 40) return;
        TransportBar.SizeChanged -= TransportBar_SizeChanged;
        TransportBar.SizeChanged += TransportBar_SizeChanged;
        if (TransportBar.ActualWidth < 640)
        {
            TimeText.Visibility = Visibility.Collapsed;
            DurText.Visibility = Visibility.Collapsed;
            ProxyBtn.Visibility = Visibility.Collapsed;
            TransportPlay.HorizontalAlignment = HorizontalAlignment.Center;
            return;
        }
        DurText.Visibility = ProxyBtn.Visibility = Visibility.Visible;
        TimeText.Visibility = Visibility.Visible;
        TransportPlay.HorizontalAlignment = HorizontalAlignment.Center;
        TimeText.FontSize = 18;
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        TimeText.Measure(inf); TransportRight.Measure(inf); TransportPlay.Measure(inf);
        double need = TimeText.DesiredSize.Width + TransportPlay.DesiredSize.Width + TransportRight.DesiredSize.Width + 24;
        if (need > TransportBar.ActualWidth)
        {
            DurText.Visibility = Visibility.Collapsed;
            ProxyBtn.Visibility = Visibility.Collapsed;
            TransportPlay.HorizontalAlignment = HorizontalAlignment.Right;
            TimeText.FontSize = 14;
            TransportBar.UpdateLayout();
            if (RowOverlap(TimeText, TransportPlay))
                TimeText.Visibility = Visibility.Collapsed;
        }
        else TimeText.Visibility = Visibility.Visible;
    }

    void TransportBar_SizeChanged(object sender, SizeChangedEventArgs e) { if (e.WidthChanged) FitTransport(); }

    /// <summary>Keep the side bar, inspector, and center editor inside the window. Saved widths come back when the window grows.</summary>
    void FitColumns()
    {
        if (fittingLayout || !IsLoaded || SideCol.Parent is not Grid body || body.ActualWidth < 200) return;
        fittingLayout = true;
        try { FitColumnsCore(body); }
        finally { fittingLayout = false; }
    }

    void FitColumnsCore(Grid body)
    {
        double activity = ActivityCard.Visibility == Visibility.Visible ? (ActivityCard.ActualWidth > 1 ? ActivityCard.ActualWidth : 48) : 0;
        double side = sideVisible ? Math.Max(160, S.SideBarWidth) : 0;
        double insp = inspVisible ? Math.Max(180, S.InspectorWidth) : 0;
        const double centerMin = 280;
        double room = Math.Max(200, Math.Min(body.ActualWidth, ActualWidth) - activity);
        if (side + insp + centerMin > room)
        {
            double overflow = side + insp + centerMin - room;
            double takeInsp = Math.Min(overflow, Math.Max(0, insp - (inspVisible ? 168 : 0)));
            insp -= takeInsp; overflow -= takeInsp;
            double takeSide = Math.Min(overflow, Math.Max(0, side - (sideVisible ? 148 : 0)));
            side -= takeSide;
        }
        if (sideVisible && Math.Abs(SideCol.Width.Value - side) > 0.5) SideCol.Width = new GridLength(side);
        if (inspVisible && Math.Abs(InspCol.Width.Value - insp) > 0.5) InspCol.Width = new GridLength(insp);
        if (body.ColumnDefinitions.Count > 2)
            body.ColumnDefinitions[2].MinWidth = Math.Max(200, Math.Min(400, room - side - insp));
        FitInspectorChrome();
        FitPanelTools();
        FitEditorTools();
        FitTransport();
    }

    void FitInspectorChrome()
    {
        bool compact = inspVisible && InspCol.Width.Value > 1 && InspCol.Width.Value < 290;
        Inspector.Margin = compact ? new Thickness(8, 4, 6, 8) : new Thickness(16, 4, 12, 12);
        foreach (var row in Inspector.Children.OfType<Grid>().Where(g => Equals(g.Tag, "prop-row")))
        {
            if (row.ColumnDefinitions.Count < 6) continue;
            row.ColumnDefinitions[1].Width = new GridLength(compact ? 58 : 72);
            row.ColumnDefinitions[4].Width = new GridLength(compact ? 0 : 54);
            row.ColumnDefinitions[5].Width = new GridLength(compact ? 0 : 26);
            foreach (UIElement child in row.Children)
            {
                int col = Grid.GetColumn(child);
                if (col is 4 or 5) child.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    /// <summary>Timeline / keyframe toolbars share their row with the panel tabs: when narrow (side panels open, material-theme
    /// gaps), icon-only Select / Razor, a shorter zoom slider, then fewer easing buttons.</summary>
    void PanelCard_SizeChanged(object s, SizeChangedEventArgs e) { if (e.WidthChanged) QueuePanelFit(); }
    bool fittingPanelTools, panelFitQueued;
    internal void QueuePanelFit()
    {
        if (fittingPanelTools || panelFitQueued) return;
        panelFitQueued = true;
        Dispatcher.BeginInvoke(() => { panelFitQueued = false; FitPanelTools(); }, System.Windows.Threading.DispatcherPriority.Background);
    }
    void FitPanelTools()
    {
        if (fittingPanelTools) return;
        fittingPanelTools = true;
        try { FitPanelToolsCore(); }
        finally { fittingPanelTools = false; }
    }
    void FitPanelToolsCore()
    {
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double avail = PanelGrid.ActualWidth;                                  // (the bottom panel may be in its own window)
        bool Fits(FrameworkElement bar) { bar.Measure(inf); PanelTabs.Measure(inf); return PanelTabs.DesiredSize.Width + PanelTabs.Margin.Left + bar.DesiredSize.Width + bar.Margin.Right + 12 <= avail; }
        SelectLabel.Visibility = RazorLabel.Visibility = TrimLabel.Visibility = Visibility.Visible; ZoomSlider.Width = 140;
        SnapChk.Visibility = Visibility.Visible;
        Grid.SetRow(TlBar, 0); Grid.SetRow(KeyBar, 0); PanelToolsRow.Height = new GridLength(0);
        if (TimeSnapCombo != null) { TimeSnapCombo.Visibility = Visibility.Visible; TimeSnapCombo.Width = 64; }
        // (longer words in other languages: then Lift / Extract go too — they stay in the Edit menu and on ; and ')
        var spare = TlBar.Children.OfType<Button>().Where(b => b.Content is string s && Loc.English(s) is "Lift" or "Extract").ToList();
        foreach (var b in spare) b.Visibility = Visibility.Visible;
        TabKeysText.Text = "KEYFRAMES";
        if (!Fits(TlBar)) { SelectLabel.Visibility = RazorLabel.Visibility = Visibility.Collapsed; ZoomSlider.Width = 80; }
        if (!Fits(TlBar) && TimeSnapCombo != null) TimeSnapCombo.Width = 52;
        if (!Fits(TlBar)) { ZoomSlider.Width = 50; foreach (var b in spare) b.Visibility = Visibility.Collapsed; }
        if (!Fits(TlBar) && TimeSnapCombo != null) TimeSnapCombo.Visibility = Visibility.Collapsed;
        // Still overlapping: drop In / Out / zoom. Add Edit, Ripple Delete, and Snap stay, and the menus keep the rest.
        var marks = TlBar.Children.OfType<Button>().Where(b => b.Content is string s && Loc.English(s) is "In" or "Out").ToList();
        foreach (var b in marks) b.Visibility = Visibility.Visible;
        ZoomSlider.Visibility = Visibility.Visible;
        if (!Fits(TlBar)) foreach (var b in marks) b.Visibility = Visibility.Collapsed;
        if (!Fits(TlBar)) ZoomSlider.Visibility = Visibility.Collapsed;
        var edits = TlBar.Children.OfType<Button>().Where(b => b.Content is string s && Loc.English(s) is "Add Edit" or "Ripple Delete").ToList();
        foreach (var b in edits) b.Visibility = Visibility.Visible;
        if (!Fits(TlBar)) foreach (var b in edits) b.Visibility = Visibility.Collapsed;
        if (RowOverlap(PanelTabs, TlBar))
        {
            TabKeysText.Text = "KEYS";
            SelectLabel.Visibility = RazorLabel.Visibility = TrimLabel.Visibility = Visibility.Collapsed;
            ZoomSlider.Visibility = Visibility.Collapsed;
            if (TimeSnapCombo != null) TimeSnapCombo.Visibility = Visibility.Collapsed;
            foreach (var b in spare.Concat(marks).Concat(edits)) b.Visibility = Visibility.Collapsed;
            }
        if (RowOverlap(PanelTabs, TlBar))
        {
            SnapChk.Visibility = Visibility.Collapsed;
            }
        bool thinGuided = DesktopLayout == DesktopLayoutKind.GuidedScript && LayoutScreen == DesktopScreen.Edit && !TimelineExpandedForTest;
        if (thinGuided) TlBar.Visibility = Visibility.Collapsed;
        bool wrap = !thinGuided && TlBar.Visibility == Visibility.Visible && RowOverlap(PanelTabs, TlBar);
        Grid.SetRow(TlBar, wrap ? 1 : 0);
        Grid.SetRow(KeyBar, wrap ? 1 : 0);
        PanelToolsRow.Height = new GridLength(wrap ? 35 : 0);
        TlBar.HorizontalAlignment = wrap ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        KeyBar.HorizontalAlignment = wrap ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        TlBar.Margin = wrap ? new Thickness(8, 0, 8, 0) : new Thickness(0, 0, 10, 0);
        KeyBar.Margin = wrap ? new Thickness(8, 0, 8, 0) : new Thickness(0, 0, 10, 0);
        if (wrap)
        {
            // The second row is only as wide as the timeline panel. Keep the tools inside it.
            TabKeysText.Text = "KEYFRAMES";
            SelectLabel.Visibility = RazorLabel.Visibility = TrimLabel.Visibility = Visibility.Collapsed;
            ZoomSlider.Visibility = Visibility.Visible;
            ZoomSlider.Width = 72;
            SnapChk.Visibility = Visibility.Visible;
            if (TimeSnapCombo != null) TimeSnapCombo.Visibility = Visibility.Collapsed;
            foreach (var b in spare.Concat(marks).Concat(edits)) b.Visibility = Visibility.Collapsed;
                if (TlBar.ActualWidth > PanelHeader.ActualWidth - 8)
            {
                ZoomSlider.Visibility = Visibility.Collapsed;
                    }
            if (TlBar.ActualWidth > PanelHeader.ActualWidth - 8)
            {
                SnapChk.Visibility = Visibility.Collapsed;
                    }
        }
        var optional = KeyBar.Children.OfType<Button>().Where(b => (b.Tag as string) is "Ease In" or "Ease Out" or "Auto Bezier").ToList();
        foreach (var b in optional) b.Visibility = Visibility.Visible;
        if (!Fits(KeyBar)) foreach (var b in optional) b.Visibility = Visibility.Collapsed;
    }

    /// <summary>Output size for an aspect, keeping the current size class (the short side: 720, 1080, 2160 …); the social
    /// shapes (Shorts, square, 4:5) use at least 1080 — what every platform asks for.</summary>
    static (int w, int h) SizeFor(string aspect)
    {
        int s = Math.Min(Editor.OutW, Editor.OutH);
        if (aspect != "16:9") s = Math.Max(s, 1080);
        return aspect switch
        {
            "9:16" => (s, ExportSettings.Even(s * 16 / 9.0)),
            "1:1" => (s, s),
            "4:5" => (s, ExportSettings.Even(s * 5 / 4.0)),
            "4:3" => (ExportSettings.Even(s * 4 / 3.0), s),
            _ => (ExportSettings.Even(s * 16 / 9.0), s),
        };
    }

    void Format_Click(object sender, RoutedEventArgs e)
    {
        string aspect = (string)((FrameworkElement)sender).Tag;
        var (w, h) = SizeFor(aspect);
        // Shorts and other narrow frames start in Fill (crop); back to 16:9 fits again
        var mode = aspect == "16:9" ? ReframeMode.Fit : Editor.Reframe == ReframeMode.Fit ? ReframeMode.Fill : Editor.Reframe;
        ed.ApplySequence(w, h, TimeUtil.Fps, mode);
        if (aspect == "9:16")
        {
            double len = ed.End;
            string fit = len <= 60 ? "fits every Shorts / Reels / TikTok limit" : len <= 90 ? "fits YouTube Shorts, TikTok and Reels (Facebook Reels max 90 s)"
                       : len <= 180 ? "fits YouTube Shorts (3 min), TikTok and Instagram Reels; too long for Facebook Reels (90 s)"
                       : "longer than a YouTube Short (3 min) — fine for TikTok (10 min) and Instagram Reels";
            SetTask($"Shorts 9:16 ({w}×{h}) — {TimeUtil.Format(len, false)} {fit}. Layout: {LayoutBox.Text}; Ctrl+Z goes back", 9000);
        }
        else SetTask($"Format {aspect} ({w}×{h}) — Ctrl+Z goes back", 4000);
    }

    void Layout_Changed(object s, SelectionChangedEventArgs e)
    {
        if (seqSync || !IsLoaded) return;
        var mode = LayoutBox.SelectedIndex switch { 0 => ReframeMode.Fill, 1 => ReframeMode.FitBlur, _ => ReframeMode.Fit };
        if (mode != Editor.Reframe) ed.ApplySequence(Editor.OutW, Editor.OutH, TimeUtil.Fps, mode);
    }

    void StatusSeq_Click(object s, RoutedEventArgs e) => SequenceSettings();

    CancellationTokenSource? reframeCts;
    void AutoReframe_Click(object s, RoutedEventArgs e) => AutoReframe(0);
    async void AutoReframe(double zoom)
    {
        if (reframeCts != null) { reframeCts.Cancel(); return; }
        var clips = ed.Clips.Where(Editor.CoversFrame).OrderBy(c => c.Start).ToList();
        if (clips.Count == 0) { SetTask("Auto reframe works on V1 clips in the Fill layout", 4000); return; }
        if (Exporter.FindFfmpeg() == null) { Alert.Show(this, FfmpegLocator.MissingToolsMessage(), "ffmpeg required", AlertKind.Warning); return; }
        Pause();
        var cts = reframeCts = new CancellationTokenSource();
        var results = new List<Reframe.Result>();
        try
        {
            for (int i = 0; i < clips.Count; i++)
            {
                int k = i;
                var prog = new Progress<double>(p => SetTask($"Auto reframe: clip {k + 1} of {clips.Count} — {p * 100:0}% (click to stop)", 0));
                SetTask($"Auto reframe: clip {i + 1} of {clips.Count}…", 0);
                if (await Reframe.AnalyzeAsync(ed, clips[i], prog, cts.Token, zoom) is { } r) results.Add(r);
            }
            Reframe.Apply(ed, results);
            int moving = results.Count(r => r.Keys.Count > 1);
            int faces = results.Count(r => r.How.Contains("face"));
            int two = results.Count(r => r.TwoFaces);
            SetTask(results.Count == 0 ? "Nothing to reframe — every V1 clip already fills the frame without cropping"
                    : two > 0 ? $"Auto reframe: {two} clip{(two == 1 ? "" : "s")} with two faces — top / bottom layout. Ctrl+Z undoes"
                    : faces > 0 ? $"Auto reframe: following the face on {faces} clip{(faces == 1 ? "" : "s")}. Fine-tune with Reframe pan; Ctrl+Z undoes"
                    : $"Auto reframe: {results.Count} clip{(results.Count == 1 ? "" : "s")} ({moving} following movement). Fine-tune with Reframe pan / its keyframes; Ctrl+Z undoes", 8000);
        }
        catch (OperationCanceledException) { SetTask("Auto reframe stopped", 3000); }
        catch (Exception ex) { Alert.Show(this, ex.Message, "Auto reframe failed", AlertKind.Error); }
        finally { reframeCts = null; }
    }

    static readonly (string name, int w, int h)[] SizePresets =
    {
        ("HD 1080p 16:9", 1920, 1080), ("HD 720p 16:9", 1280, 720), ("4K UHD 16:9", 3840, 2160), ("QHD 1440p 16:9", 2560, 1440),
        ("Shorts / Reels / TikTok 9:16", 1080, 1920), ("Square 1:1", 1080, 1080), ("Portrait 4:5", 1080, 1350),
        ("Cinema 2.39:1", 1920, 804), ("Classic 4:3", 1440, 1080),
    };

    /// <summary>Sequence settings (glass dialog): frame size, frame rate, layout. One undo step.</summary>
    void SequenceSettings()
    {
        var form = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        Grid Row(string label, UIElement c)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }; l.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
            Grid.SetColumn(c, 1); g.Children.Add(l); g.Children.Add(c); form.Children.Add(g); return g;
        }
        var preset = new ComboBox { ItemsSource = SizePresets.Select(p => $"{p.name}  ({p.w}×{p.h})").Append("Custom").ToList() };
        var wBox = new TextBox { Text = Editor.OutW.ToString(), Width = 70 }; var hBox = new TextBox { Text = Editor.OutH.ToString(), Width = 70 };
        var size = new StackPanel { Orientation = Orientation.Horizontal };
        size.Children.Add(wBox); size.Children.Add(new TextBlock { Text = "  ×  ", VerticalAlignment = VerticalAlignment.Center }); size.Children.Add(hBox);
        var rate = new ComboBox { ItemsSource = TimeUtil.Standard.Select(f => TimeUtil.Label(f) + " fps").ToList() };
        rate.SelectedIndex = Array.FindIndex(TimeUtil.Standard, f => Math.Abs(TimeUtil.Exact(f) - TimeUtil.Fps) < 0.001);
        var layout = new ComboBox { ItemsSource = new[] { "Fill (crop to the frame)", "Fit + blurred background", "Fit (black bars)" },
                                    SelectedIndex = Editor.Reframe switch { ReframeMode.Fill => 0, ReframeMode.FitBlur => 1, _ => 2 } };
        var colour = new ComboBox { ItemsSource = Ocio.WorkingSpaces.ToList(), SelectedIndex = Ocio.WorkingIndex };
        var display = new ComboBox { ItemsSource = Ocio.Displays.ToList(), SelectedItem = Ocio.DisplayName };
        var view = new ComboBox();
        void SyncViews()
        {
            string d = display.SelectedItem as string ?? Ocio.DisplayName;
            var views = Ocio.ViewsForDisplay(d).ToList();
            view.ItemsSource = views;
            string cur = Ocio.ViewName;
            view.SelectedItem = views.FirstOrDefault(x => x.Equals(cur, StringComparison.OrdinalIgnoreCase)) ?? views.FirstOrDefault();
        }
        SyncViews();
        display.SelectionChanged += (_, _) => SyncViews();
        var cfgBox = new TextBox { Text = AppSettings.Current.OcioConfigPath ?? "", MinWidth = 180 };
        var cfgRow = new StackPanel { Orientation = Orientation.Horizontal };
        cfgRow.Children.Add(cfgBox);
        var browse = new Button { Content = "Browse…", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        browse.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog
            {
                Title = "OCIO config",
                Filter = "OCIO config (*.ocio;*.yml;*.yaml)|*.ocio;*.yml;*.yaml|All files|*.*",
                CheckFileExists = true,
            };
            if (dlg.ShowDialog() == true) cfgBox.Text = dlg.FileName;
        };
        cfgRow.Children.Add(browse);
        var clearCfg = new Button { Content = "Built-in", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        clearCfg.Click += (_, _) => cfgBox.Text = "";
        cfgRow.Children.Add(clearCfg);
        Row("Frame size", preset); Row("Width × height", size); Row("Frame rate", rate); Row("Other shapes", layout);
        Row("Working space", colour);
        Row("Display", display);
        Row("View", view);
        Row("OCIO config", cfgRow);
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0),
                                   Text = "Titles, blur and positions keep their look at any size (they scale with the frame). A new frame rate moves clip edges, keyframes and mask frames to its frame grid. Colour: OCIO working space + display/view (preview = export via the grade LUT). Empty config = built-in ACES. Ctrl+Z undoes size / rate changes." };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        form.Children.Add(note);
        void SyncPreset()
        {
            int.TryParse(wBox.Text, out int w); int.TryParse(hBox.Text, out int h);
            int i = Array.FindIndex(SizePresets, p => p.w == w && p.h == h);
            preset.SelectedIndex = i >= 0 ? i : SizePresets.Length;
        }
        SyncPreset();
        bool busy = false;
        preset.SelectionChanged += (_, _) =>
        {
            if (busy || preset.SelectedIndex < 0 || preset.SelectedIndex >= SizePresets.Length) return;
            busy = true; wBox.Text = SizePresets[preset.SelectedIndex].w.ToString(); hBox.Text = SizePresets[preset.SelectedIndex].h.ToString(); busy = false;
        };
        wBox.TextChanged += (_, _) => { if (!busy) { busy = true; SyncPreset(); busy = false; } };
        hBox.TextChanged += (_, _) => { if (!busy) { busy = true; SyncPreset(); busy = false; } };
        if (Alert.Show(this, $"Currently {Editor.OutW}×{Editor.OutH} at {TimeUtil.Label(TimeUtil.Fps)} fps.", "Sequence settings", AlertKind.Info, new[] { "Apply", "Cancel" }, form) != 0) return;
        if (!int.TryParse(wBox.Text, out int nw) || !int.TryParse(hBox.Text, out int nh) || nw < 16 || nh < 16 || nw > 16384 || nh > 16384)
        { Alert.Show(this, "Width and height must be whole numbers between 16 and 16384.", "Sequence settings", AlertKind.Warning); return; }
        double fps = rate.SelectedIndex >= 0 ? TimeUtil.Standard[rate.SelectedIndex] : TimeUtil.Fps;
        var mode = layout.SelectedIndex switch { 0 => ReframeMode.Fill, 1 => ReframeMode.FitBlur, _ => ReframeMode.Fit };
        string newCfg = (cfgBox.Text ?? "").Trim();
        string newDisp = display.SelectedItem as string ?? Ocio.DisplayName;
        string newView = view.SelectedItem as string ?? Ocio.ViewName;
        int newSpace = colour.SelectedIndex >= 0 ? colour.SelectedIndex : Ocio.WorkingIndex;
        bool colourChanged = newSpace != Ocio.WorkingIndex
            || !string.Equals(newDisp, Ocio.DisplayName, StringComparison.Ordinal)
            || !string.Equals(newView, Ocio.ViewName, StringComparison.Ordinal)
            || !string.Equals(newCfg, AppSettings.Current.OcioConfigPath ?? "", StringComparison.OrdinalIgnoreCase);
        if (colourChanged)
        {
            AppSettings.Current.OcioConfigPath = string.IsNullOrEmpty(newCfg) ? null : newCfg;
            Ocio.Reload();
            Ocio.WorkingIndex = newSpace;
            Ocio.DisplayName = newDisp;
            Ocio.ViewName = newView;
            Grade.Forget();
            ed.Touch();
            if (Ocio.Active.Error != null)
                Alert.Show(this, $"OCIO config could not be fully loaded ({Ocio.Active.Error}). Using built-in displays and spaces.", "Colour management", AlertKind.Warning);
        }
        ed.ApplySequence(nw, nh, fps, mode);
        SetTask($"Sequence: {Editor.OutW}×{Editor.OutH} · {TimeUtil.Label(TimeUtil.Fps)} fps · {Ocio.Label} (Ctrl+Z undoes)", 5000);
    }

    /// <summary>Premiere's clip-mismatch warning: the first clip on an empty timeline can set the sequence format.</summary>
    void OfferMatch(MediaItem m)
    {
        if (m.Width <= 0 || m.Height <= 0 || AppSettings.ReadOnly) return;   // automated runs keep their sequence (and never block on a dialog)
        double fps = m.Fps > 0 ? TimeUtil.Standard.OrderBy(f => Math.Abs(TimeUtil.Exact(f) - m.Fps)).First() : TimeUtil.Fps;
        bool sameSize = m.Width == Editor.OutW && m.Height == Editor.OutH, sameRate = Math.Abs(TimeUtil.Exact(fps) - TimeUtil.Fps) < 0.001;
        if (sameSize && sameRate) return;
        Dispatcher.BeginInvoke(() =>
        {
            int pick = Alert.Show(this,
                $"{m.Name} is {m.Width}×{m.Height} at {TimeUtil.Label(TimeUtil.Exact(fps))} fps; the sequence is {Editor.OutW}×{Editor.OutH} at {TimeUtil.Label(TimeUtil.Fps)} fps.",
                "Clip mismatch", AlertKind.Question, new[] { "Change sequence settings", "Keep existing settings" });
            if (pick != 0) return;
            ed.ApplySequence(m.Width, m.Height, fps, Editor.Reframe);
            SetTask($"Sequence set to {Editor.OutW}×{Editor.OutH} · {TimeUtil.Label(TimeUtil.Fps)} fps to match {m.Name}", 5000);
        });
    }
}
