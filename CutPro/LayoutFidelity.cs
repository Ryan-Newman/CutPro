using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CutPro;

/// <summary>Mockup-faithful Edit chrome, Auto Clip cards, and layout-picker miniatures.</summary>
public partial class MainWindow
{
    bool timelineExpanded;
    bool guidedTimelineOpen;
    Border? scenesBar;
    Button? fullTimelineBtn;
    Border? scriptPopover;
    Border? scriptSample;

    internal bool TimelineExpandedForTest => timelineExpanded;
    internal FrameworkElement? ScenesBarForTest => scenesBar;
    internal FrameworkElement? TitleMarkForTest => TitleMark;
    internal FrameworkElement? ScriptPopoverForTest => scriptPopover;

    static readonly (string Title, string Cap, int Score, int Hook, int Flow, int Value, string Dur, string At, string Quote)[] SampleClips =
    [
        ("When the storm doesn't stop", "THE STORM DOESN'T STOP", 92, 95, 88, 91, "0:52", "12:31", "Peace isn't the absence of wind. Peace is the presence of the One who speaks to it…"),
        ("Peace isn't the absence of wind", "PEACE ISN'T THE ABSENCE", 87, 84, 90, 88, "0:41", "12:52", "Peace isn't the absence of wind. Peace is the presence of the One who speaks to it…"),
        ("Mark 4:39: Peace, be still", "QUIET! BE STILL!", 84, 80, 86, 87, "0:34", "13:05", "He got up, rebuked the wind, and said to the waves, Quiet! Be still!"),
        ("Your boat is not too small", "YOUR BOAT IS NOT TOO SMALL", 78, 76, 79, 80, "0:58", "21:40", "Your boat is not too small for the One who made the sea."),
        ("He is in the boat with you", "HE IS IN THE BOAT", 74, 72, 77, 73, "0:45", "30:12", "When the storm doesn't stop you start to wonder if He's even in the boat."),
        ("Rest is an act of faith", "REST IS AN ACT OF FAITH", 71, 70, 74, 69, "0:38", "41:03", "Rest is an act of faith, not a reward for finishing the work."),
    ];

    static readonly string[] SceneColors = ["#3B2A1A", "#1F2A3A", "#2E2236", "#1E3328", "#3A1F1F", "#2A2A2A"];

    void ApplyEditFidelity()
    {
        if (LayoutScreen != DesktopScreen.Edit)
        {
            if (scenesBar != null) scenesBar.Visibility = Visibility.Collapsed;
            HideScriptChrome();
            return;
        }
        if (DesktopLayout == DesktopLayoutKind.GuidedScript) ApplyGuidedEdit();
        else if (DesktopLayout == DesktopLayoutKind.StudioPages) ApplyStudioEdit();
        else ApplyClipEdit();
    }

    void ApplyGuidedEdit()
    {
        ActivityCard.Visibility = Visibility.Collapsed;
        EditorTools.Visibility = Visibility.Collapsed;
        ShowSideView("Transcript", animate: false);
        SetInspector(false, animate: false);
        SideCol.Width = new GridLength(Math.Max(420, ActualWidth * 0.52));
        StyleTranscriptAsScript();
        if (trTools != null) trTools.Visibility = layoutShotMode ? Visibility.Collapsed : Visibility.Visible;
        ShowStudioSource(false);
        EnsureScenesBar();
        RestyleScenes();
        scenesBar!.Visibility = LayoutCompact ? Visibility.Collapsed : Visibility.Visible;
        PlaceScenesBelowPreview();
        SetTimelineExpanded(guidedTimelineOpen);
        ShowScriptSampleIfNeeded();
        UpdateScriptPopover();
    }

    void ApplyStudioEdit()
    {
        HideScriptChrome();
        ActivityCard.Visibility = Visibility.Collapsed;
        EditorTools.Visibility = Visibility.Visible;
        ShowSideView("Project", animate: false);
        SetInspector(!LayoutCompact, animate: false);
        if (scenesBar != null) scenesBar.Visibility = Visibility.Collapsed;
        if (trTools != null) trTools.Visibility = Visibility.Visible;
        guidedTimelineOpen = false;
        timelineExpanded = true;
        PanelRow.MinHeight = LayoutCompact ? 100 : 160;
        PanelRow.Height = new GridLength(LayoutCompact ? 140 : 250);
        TlBar.Visibility = Visibility.Visible;
        TabKeys.Visibility = Visibility.Visible;
        if (fullTimelineBtn != null) fullTimelineBtn.Visibility = Visibility.Collapsed;
        ShowStudioSource(!LayoutCompact);
        if (ProgramTabSub != null) ProgramTabSub.Text = "  " + (string.IsNullOrWhiteSpace(StatusProjectText.Text) ? "Sequence" : StatusProjectText.Text);
    }

    void ApplyClipEdit()
    {
        HideScriptChrome();
        ActivityCard.Visibility = Visibility.Collapsed;
        EditorTools.Visibility = Visibility.Collapsed;
        ShowSideView("Project", animate: false);
        SetInspector(!LayoutCompact, animate: false);
        if (scenesBar != null) scenesBar.Visibility = Visibility.Collapsed;
        if (trTools != null) trTools.Visibility = Visibility.Visible;
        guidedTimelineOpen = false;
        timelineExpanded = true;
        PanelRow.MinHeight = LayoutCompact ? 100 : 160;
        PanelRow.Height = new GridLength(LayoutCompact ? 150 : 236);
        TlBar.Visibility = Visibility.Visible;
        TabKeys.Visibility = Visibility.Visible;
        if (fullTimelineBtn != null) fullTimelineBtn.Visibility = Visibility.Collapsed;
        ShowStudioSource(false);
        if (binIconTemplate != null && BinList != null)
        {
            BinList.ItemTemplate = binIconTemplate;
            if (binViewBtn != null) binViewBtn.IsChecked = false;
        }
    }

    void HideScriptChrome()
    {
        if (scriptPopover != null) scriptPopover.Visibility = Visibility.Collapsed;
        if (scriptSample != null) scriptSample.Visibility = Visibility.Collapsed;
        if (trScroll != null) trScroll.Visibility = Visibility.Visible;
        if (trTools != null) trTools.Visibility = Visibility.Visible;
        if (fullTimelineBtn != null) fullTimelineBtn.Visibility = Visibility.Collapsed;
        ShowStudioSource(false);
        guidedTimelineOpen = false;
    }

    void StyleTranscriptAsScript()
    {
        if (TranscriptView?.Children.OfType<Grid>().FirstOrDefault() is Grid head)
        {
            if (head.Children.OfType<TextBlock>().FirstOrDefault() is TextBlock title)
            {
                int fillers = trWords.Count(w => Transcript.IsFiller(w.W));
                title.Text = fillers > 0
                    ? $"Script · {(string.IsNullOrWhiteSpace(StatusProjectText.Text) ? "Untitled" : StatusProjectText.Text)}"
                    : "Script · " + (string.IsNullOrWhiteSpace(StatusProjectText.Text) ? "Untitled" : StatusProjectText.Text);
                title.FontSize = 12;
                title.FontWeight = FontWeights.SemiBold;
            }
            if (head.Children.OfType<Button>().All(b => AutomationProperties.GetName(b) != "Remove all filler words"))
            {
                var remove = new Button
                {
                    Content = "2 filler words · Remove all",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 10, 0),
                    Padding = new Thickness(8, 2, 8, 2),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                };
                AutomationProperties.SetName(remove, "Remove all filler words");
                remove.Click += (_, _) =>
                {
                    trSel.Clear();
                    for (int i = 0; i < trWords.Count; i++) if (Transcript.IsFiller(trWords[i].W)) trSel.Add(i);
                    if (trSel.Count > 0) DeleteTranscriptSelection();
                    else SetTask("No filler words in this transcript.", 2000);
                };
                head.Children.Add(remove);
            }
            if (head.Children.OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == "Remove all filler words") is Button fillerBtn)
            {
                int fillers = trWords.Count(w => Transcript.IsFiller(w.W));
                fillerBtn.Content = fillers > 0 ? $"{fillers} filler word{(fillers == 1 ? "" : "s")} · Remove all" : "Remove all";
            }
        }
        if (trWrap != null)
        {
            trWrap.Margin = new Thickness(22, 8, 16, 16);
            foreach (var tb in trBlocks) tb.FontSize = 15;
        }
    }

    internal void UpdateScriptPopover()
    {
        if (DesktopLayout != DesktopLayoutKind.GuidedScript || LayoutScreen != DesktopScreen.Edit || TranscriptView == null)
        {
            if (scriptPopover != null) scriptPopover.Visibility = Visibility.Collapsed;
            return;
        }
        EnsureScriptPopover();
        bool show = trSel.Count > 0 || layoutShotMode;
        scriptPopover!.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) PlaceScriptPopover();
    }

    void EnsureScriptPopover()
    {
        if (scriptPopover != null || TranscriptView == null) return;
        var p = CurrentPalette();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(PopoverBtn(p, "Delete", false, () => { if (trSel.Count > 0) DeleteTranscriptSelection(); }));
        row.Children.Add(PopoverBtn(p, "Make a Short", true, () =>
        {
            if (ed.End < ShortsPlanner.MinDur - 0.1) { SetTask("Add at least 15 seconds of video first.", 2500); return; }
            OpenShorts();
        }));
        row.Children.Add(PopoverBtn(p, "Add title", false, () => ed.AddTitle(TextRole.Title)));
        scriptPopover = new Border
        {
            Child = row, Padding = new Thickness(4), CornerRadius = new CornerRadius(10),
            Background = Brush(p.Raised), BorderBrush = Brush(p.Border), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(110, 172, 0, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Opacity = 0.35 },
        };
        AutomationProperties.SetName(scriptPopover, "Transcript selection actions");
        Panel.SetZIndex(scriptPopover, 50);
        RootGrid.Children.Add(scriptPopover);
    }

    void PlaceScriptPopover()
    {
        if (scriptPopover == null || TranscriptView == null || !TranscriptView.IsVisible) return;
        var origin = TranscriptView.TranslatePoint(new Point(0, 0), RootGrid);
        scriptPopover.Margin = new Thickness(origin.X + 72, origin.Y + 118, 0, 0);
    }

    Button PopoverBtn(DesktopPalette p, string label, bool primary, Action click)
    {
        var btn = new Button
        {
            Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(1),
            FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand,
            Background = primary ? Brush(p.Gold) : Brushes.Transparent,
            Foreground = Brush(primary ? p.OnGold : p.Text),
            BorderThickness = new Thickness(0),
        };
        AutomationProperties.SetName(btn, label);
        btn.Click += (_, _) => click();
        return btn;
    }

    void ShowScriptSampleIfNeeded()
    {
        if (!layoutShotMode || trWords.Count > 0 || TranscriptView == null) 
        {
            if (scriptSample != null) scriptSample.Visibility = Visibility.Collapsed;
            if (trScroll != null) trScroll.Visibility = Visibility.Visible;
            return;
        }
        var p = CurrentPalette();
        if (scriptSample != null)
        {
            TranscriptView.Children.Remove(scriptSample);
            scriptSample = null;
        }
        if (trScroll != null) trScroll.Visibility = Visibility.Collapsed;
        var doc = new StackPanel { Margin = new Thickness(22, 14, 16, 16) };
        doc.Children.Add(new TextBlock { Text = "PASTOR JAMES", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text2), Margin = new Thickness(0, 0, 0, 12) });
        AddSampleLine(doc, p, "12:31", "When the storm doesn't stop, um, you start to wonder if He's even in the boat.", filler: "um");
        AddSampleLine(doc, p, "12:44", "But Mark tells us Jesus was right there, asleep on a cushion.");
        AddSampleLine(doc, p, "12:52", "Peace isn't the absence of wind. Peace is the presence of the One who speaks to it.", selected: true);
        AddSampleLine(doc, p, "13:05", "He got up, rebuked the wind, uh, and said to the waves, \"Quiet! Be still!\"", filler: "uh");
        scriptSample = new Border
        {
            Child = doc, Background = Brush(p.Surface),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
        };
        AutomationProperties.SetName(scriptSample, "Sample script");
        Panel.SetZIndex(scriptSample, 4);
        TranscriptView.Children.Add(scriptSample);
        scriptSample.Visibility = Visibility.Visible;
    }

    void AddSampleLine(StackPanel doc, DesktopPalette p, string time, string text, string? filler = null, bool selected = false)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var stamp = new TextBlock { Text = time, FontSize = 10.5, Foreground = Brush(p.Text2), FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 3, 10, 0) };
        DockPanel.SetDock(stamp, Dock.Left);
        row.Children.Add(stamp);
        var line = new TextBlock { FontSize = 15, LineHeight = 26, TextWrapping = TextWrapping.Wrap, Foreground = Brush(p.Text) };
        foreach (var word in text.Split(' '))
        {
            var run = new System.Windows.Documents.Run(word + " ");
            if (filler != null && word.Trim(',', '.', '!', '?') == filler)
            {
                run.TextDecorations = TextDecorations.Strikethrough;
                run.Foreground = Brush(p.Text2);
            }
            if (selected) run.Background = Brush(p.Gold, 0.20);
            line.Inlines.Add(run);
        }
        row.Children.Add(line);
        doc.Children.Add(row);
    }

    void EnsureScenesBar()
    {
        if (scenesBar != null) return;
        var p = CurrentPalette();
        var col = new DockPanel();
        var head = new TextBlock { Text = "Scenes", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), Margin = new Thickness(10, 6, 10, 0) };
        DockPanel.SetDock(head, Dock.Top);
        col.Children.Add(head);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 10, 8) };
        int[] keys = [0, 1, 0, 2, 3];
        for (int i = 0; i < keys.Length; i++)
        {
            int k = i;
            var thumb = new Border
            {
                Width = 70, Height = 40, Margin = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(8),
                Background = Brush(SceneColors[keys[i]]),
                BorderBrush = Brush(i == 2 ? p.Gold : p.Border),
                BorderThickness = new Thickness(i == 2 ? 2 : 1),
                Cursor = Cursors.Hand,
            };
            thumb.MouseLeftButtonUp += (_, _) => { if (ed.End > 0) ed.Seek(ed.End * k / 5.0); };
            AutomationProperties.SetName(thumb, "Scene " + (i + 1));
            row.Children.Add(thumb);
        }
        col.Children.Add(row);
        scenesBar = new Border
        {
            Height = 72, Background = Brush(p.Surface), BorderBrush = Brush(p.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Margin = new Thickness(8, 0, 8, 4), Child = col,
        };
        AutomationProperties.SetName(scenesBar, "Scenes");
        RestyleScenes();
        if (EditorGrid.RowDefinitions.Count == 3)
            EditorGrid.RowDefinitions.Insert(2, new RowDefinition { Height = new GridLength(0) });
        EditorGrid.Children.Add(scenesBar);
        Grid.SetRow(scenesBar, 2);
        Grid.SetRow(TransportBar, 3);
        Panel.SetZIndex(scenesBar, 3);
    }

    Border? studioSourceHost;
    Panel? sourceHome;

    void ShowStudioSource(bool show)
    {
        if (EditorCard.Parent is not Grid host) return;
        if (show)
        {
            if (studioSourceHost == null)
            {
                studioSourceHost = new Border
                {
                    Background = Brush(CurrentPalette().Surface),
                    BorderBrush = Brush(CurrentPalette().Border),
                    BorderThickness = new Thickness(0, 0, 1, 0),
                    Margin = new Thickness(0, 0, 1, 0),
                };
                AutomationProperties.SetName(studioSourceHost, "Source monitor");
            }
            if (host.ColumnDefinitions.Count == 0)
            {
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumnSpan(PanelCard, 2);
                Grid.SetColumnSpan(PanelSash, 2);
            }
            host.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(EditorCard, 1);
            Grid.SetColumn(studioSourceHost, 0);
            Grid.SetRow(studioSourceHost, 0);
            if (!host.Children.Contains(studioSourceHost)) host.Children.Add(studioSourceHost);
            if (!ReferenceEquals(SourceView.Parent, studioSourceHost) && SourceView.Parent is Panel parent)
            {
                sourceHome ??= parent;
                parent.Children.Remove(SourceView);
                studioSourceHost.Child = SourceView;
            }
            SourceView.Visibility = Visibility.Visible;
            studioSourceHost.Visibility = Visibility.Visible;
        }
        else
        {
            if (studioSourceHost != null)
            {
                studioSourceHost.Visibility = Visibility.Collapsed;
                studioSourceHost.Child = null;
            }
            if (sourceHome != null && SourceView.Parent != sourceHome)
            {
                if (SourceView.Parent is Panel parent) parent.Children.Remove(SourceView);
                else if (SourceView.Parent is Border border) border.Child = null;
                sourceHome.Children.Add(SourceView);
                SourceView.Visibility = Visibility.Collapsed;
            }
            if (host.ColumnDefinitions.Count > 1)
            {
                host.ColumnDefinitions[0].Width = new GridLength(0);
                Grid.SetColumn(EditorCard, 1);
            }
        }
    }

    void RestyleScenes()
    {
        if (scenesBar == null) return;
        var p = CurrentPalette();
        scenesBar.Background = Brush(p.Surface);
        scenesBar.BorderBrush = Brush(p.Border);
        if (scenesBar.Child is DockPanel col && col.Children.OfType<TextBlock>().FirstOrDefault() is TextBlock head)
            head.Foreground = Brush(p.Text);
    }

    void PlaceScenesBelowPreview()
    {
        if (scenesBar == null || EditorGrid.RowDefinitions.Count < 4) return;
        bool show = DesktopLayout == DesktopLayoutKind.GuidedScript && LayoutScreen == DesktopScreen.Edit && !LayoutCompact;
        EditorGrid.RowDefinitions[2].Height = new GridLength(show ? 76 : 0);
        scenesBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(TransportBar, 3);
    }

    void SetTimelineExpanded(bool expanded)
    {
        guidedTimelineOpen = expanded;
        timelineExpanded = expanded;
        if (DesktopLayout != DesktopLayoutKind.GuidedScript || LayoutScreen != DesktopScreen.Edit) return;
        PanelRow.MinHeight = expanded ? 160 : 96;
        PanelRow.Height = new GridLength(expanded ? Math.Max(180, timelineBeforeLayout) : 108);
        TlBar.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        TabKeys.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        EnsureFullTimelineButton();
        fullTimelineBtn!.Visibility = Visibility.Visible;
        fullTimelineBtn.Content = expanded ? "Hide full timeline" : "Show full timeline";
        AutomationProperties.SetName(fullTimelineBtn, expanded ? "Hide full timeline" : "Show full timeline");
        // The thin strip hides the tool row. A previous fit can leave the header's second row open,
        // which drops the timeline view to about 19 px inside the 108 px panel.
        if (!expanded)
        {
            Grid.SetRow(TlBar, 0);
            Grid.SetRow(KeyBar, 0);
            PanelToolsRow.Height = new GridLength(0);
        }
        if (IsLoaded) FitPanelTools();
        if (!expanded) PanelToolsRow.Height = new GridLength(0);
    }

    void EnsureFullTimelineButton()
    {
        if (fullTimelineBtn != null) return;
        fullTimelineBtn = new Button
        {
            Content = "Show full timeline",
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(8, 0, 8, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        AutomationProperties.SetName(fullTimelineBtn, "Show full timeline");
        fullTimelineBtn.Click += (_, _) => SetTimelineExpanded(!timelineExpanded);
        PanelTabs.Children.Add(fullTimelineBtn);
    }

    internal void ExpandTimelineForTest(bool expanded) => SetTimelineExpanded(expanded);

    UIElement BuildAutoClipGallery(DesktopPalette p)
    {
        var cards = LiveOrSampleCards();
        if (DesktopLayout == DesktopLayoutKind.StudioPages) return StudioClipGallery(p, cards);
        if (DesktopLayout == DesktopLayoutKind.ClipFirstDesk) return ClipFirstGallery(p, cards);
        return GuidedClipGallery(p, cards);
    }

    List<ClipFace> LiveOrSampleCards()
    {
        var live = autoClip?.Cards;
        if (live is { Count: > 0 })
        {
            return live.Select(c => new ClipFace(
                c.Title,
                string.IsNullOrWhiteSpace(c.Proposal.Hook) ? c.Title.ToUpperInvariant() : c.Proposal.Hook.ToUpperInvariant(),
                c.Score,
                c.Proposal.HookPts > 0 ? c.Proposal.HookPts : c.Score,
                c.Proposal.FlowPts > 0 ? c.Proposal.FlowPts : Math.Max(0, c.Score - 4),
                c.Proposal.ValuePts > 0 ? c.Proposal.ValuePts : Math.Max(0, c.Score - 2),
                FormatDur(c.Proposal.End - c.Proposal.Start),
                TimeUtil.Format(c.Proposal.Start),
                string.IsNullOrWhiteSpace(c.Proposal.Why) ? c.Proposal.Label : c.Proposal.Why)).ToList();
        }
        if (layoutShotMode)
            return SampleClips.Select(c => new ClipFace(c.Title, c.Cap, c.Score, c.Hook, c.Flow, c.Value, c.Dur, c.At, c.Quote)).ToList();
        return [];
    }

    static string FormatDur(double seconds)
    {
        int s = Math.Max(0, (int)Math.Round(seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    UIElement GuidedClipGallery(DesktopPalette p, List<ClipFace> cards)
    {
        var root = new DockPanel { Margin = new Thickness(20), Background = Brush(p.Bg) };
        var head = new Border
        {
            Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(14),
            Background = Brush(p.Surface), BorderBrush = Brush(p.Border), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 16),
        };
        var sentence = new WrapPanel();
        sentence.Children.Add(new TextBlock { Text = "Find ", FontSize = 15, Foreground = Brush(p.Text), VerticalAlignment = VerticalAlignment.Center });
        sentence.Children.Add(Chip(p, "30–60 second", true));
        sentence.Children.Add(new TextBlock { Text = " clips about ", FontSize = 15, Foreground = Brush(p.Text), VerticalAlignment = VerticalAlignment.Center });
        sentence.Children.Add(Chip(p, "peace in hard times", true));
        sentence.Children.Add(new TextBlock { Text = " with ", FontSize = 15, Foreground = Brush(p.Text), VerticalAlignment = VerticalAlignment.Center });
        sentence.Children.Add(Chip(p, "Karaoke gold", true));
        sentence.Children.Add(new TextBlock { Text = " captions", FontSize = 15, Foreground = Brush(p.Text), VerticalAlignment = VerticalAlignment.Center });
        var find = LayoutBtn(p, "Find clips", true, FindClipsFromGallery);
        var headRow = new DockPanel();
        DockPanel.SetDock(find, Dock.Right);
        headRow.Children.Add(find);
        headRow.Children.Add(sentence);
        head.Child = headRow;
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        if (cards.Count == 0) root.Children.Add(EmptyClipState(p));
        else
        {
            var list = new StackPanel();
            for (int i = 0; i < Math.Min(cards.Count, LayoutCompact ? 2 : 4); i++)
                list.Children.Add(GuidedScoreRow(p, cards[i], i == 0));
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            AutomationProperties.SetName(scroll, "Ranked clip cards");
            root.Children.Add(scroll);
        }
        return root;
    }

    UIElement StudioClipGallery(DesktopPalette p, List<ClipFace> cards)
    {
        var grid = new Grid { Background = Brush(p.Bg) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var setup = new StackPanel { Margin = new Thickness(12) };
        setup.Children.Add(TitleText(p, "Auto Clip setup", 15, display: false));
        setup.Children.Add(GroupLabel(p, "LENGTH"));
        setup.Children.Add(ChipRow(p, ["Auto", "Under 30 s", "30–60 s", "60–90 s"], "30–60 s"));
        setup.Children.Add(GroupLabel(p, "GENRE"));
        setup.Children.Add(ChipRow(p, ["Sermon", "Podcast", "Interview"], "Sermon"));
        setup.Children.Add(GroupLabel(p, "FIND CLIPS ABOUT"));
        setup.Children.Add(new Border { Height = 28, CornerRadius = new CornerRadius(4), BorderBrush = Brush(p.Border), BorderThickness = new Thickness(1), Background = Brush(p.Raised), Child = new TextBlock { Text = "peace in hard times", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(p.Text), FontSize = 12 } });
        setup.Children.Add(GroupLabel(p, "CAPTIONS"));
        setup.Children.Add(ChipRow(p, ["Karaoke gold", "None"], "Karaoke gold"));
        setup.Children.Add(LayoutBtn(p, "Find clips", true, FindClipsFromGallery));
        setup.Children.Add(DimText(p, cards.Count > 0 ? $"Done: {cards.Count} clips" : "Import a sermon, then find clips.", 11));
        var left = Pane(p, setup);
        grid.Children.Add(left);
        UIElement rightBody;
        if (cards.Count == 0) rightBody = EmptyClipState(p);
        else
        {
            var wrap = new WrapPanel { Margin = new Thickness(16) };
            for (int i = 0; i < cards.Count; i++) wrap.Children.Add(VerticalScoreCard(p, cards[i], 150, i == 0));
            rightBody = wrap;
            AutomationProperties.SetName(wrap, "Ranked clip cards");
        }
        var right = Pane(p, rightBody);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    UIElement ClipFirstGallery(DesktopPalette p, List<ClipFace> cards)
    {
        var grid = new Grid { Margin = new Thickness(8), Background = Brush(p.Bg) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        if (!LayoutCompact) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
        var left = new DockPanel();
        var chips = new WrapPanel { Margin = new Thickness(8) };
        foreach (var c in new[] { "30–60 s", "Sermon", "About: peace in hard times", "Karaoke gold", "Whole video" })
            chips.Children.Add(Chip(p, c, c != "Whole video"));
        chips.Children.Add(new TextBlock { Text = cards.Count + " clips · Score", FontSize = 12, Foreground = Brush(p.Text2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 6) });
        var chipPane = Pane(p, chips);
        DockPanel.SetDock(chipPane, Dock.Top);
        left.Children.Add(chipPane);
        if (cards.Count == 0) left.Children.Add(EmptyClipState(p));
        else
        {
            var wrap = new WrapPanel { Margin = new Thickness(14) };
            for (int i = 0; i < cards.Count; i++) wrap.Children.Add(VerticalScoreCard(p, cards[i], LayoutCompact ? 120 : 140, i == 0));
            AutomationProperties.SetName(wrap, "Ranked clip cards");
            left.Children.Add(Pane(p, wrap));
        }
        grid.Children.Add(left);
        if (!LayoutCompact && cards.Count > 0)
        {
            var x = cards[0];
            var detail = new StackPanel { Margin = new Thickness(12) };
            detail.Children.Add(TitleText(p, "Clip 1 of " + cards.Count, 14, display: false));
            detail.Children.Add(VerticalThumb(p, x, 160, true));
            detail.Children.Add(new TextBlock { Text = x.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), Margin = new Thickness(0, 10, 0, 8) });
            detail.Children.Add(ScoreBars(p, x));
            detail.Children.Add(new TextBlock { Text = x.Quote, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brush(p.Text), Margin = new Thickness(0, 8, 0, 8) });
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(LayoutBtn(p, "Open in Edit", false, () => ShowDesktopScreen(DesktopScreen.Edit)));
            actions.Children.Add(LayoutBtn(p, "Export", true, () => Export_Click(this, new RoutedEventArgs())));
            detail.Children.Add(actions);
            var pane = Pane(p, detail);
            Grid.SetColumn(pane, 1);
            pane.Margin = new Thickness(8, 0, 0, 0);
            grid.Children.Add(pane);
        }
        return grid;
    }

    void FindClipsFromGallery()
    {
        if (ed.End < ShortsPlanner.MinDur - 0.1) { Import_Click(this, new RoutedEventArgs()); return; }
        ShowAutoClip();
        if (layoutPage != null) layoutPage.Visibility = Visibility.Collapsed;
    }

    Border EmptyClipState(DesktopPalette p)
    {
        var empty = new StackPanel { Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        empty.Children.Add(TitleText(p, "Drop a sermon to find clips", 22));
        empty.Children.Add(DimText(p, "Find clips ranks the best moments as vertical score cards. The Highlight Reel stays one click away.", 13));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(LayoutBtn(p, "Import a sermon…", true, () => Import_Click(this, new RoutedEventArgs())));
        row.Children.Add(LayoutBtn(p, "Open Highlight Reel", false, () =>
        {
            if (ed.End < ShortsPlanner.MinDur - 0.1) { SetTask("Add at least 15 seconds of video to the timeline first.", 2500); return; }
            ShowAutoClip();
            if (layoutPage != null) layoutPage.Visibility = Visibility.Collapsed;
        }));
        empty.Children.Add(row);
        var pane = Pane(p, empty);
        AutomationProperties.SetName(pane, "Auto Clip empty state");
        return pane;
    }

    Border GuidedScoreRow(DesktopPalette p, ClipFace card, bool selected)
    {
        var row = new DockPanel { Margin = new Thickness(12) };
        var thumb = VerticalThumb(p, card, 54, false);
        DockPanel.SetDock(thumb, Dock.Left);
        row.Children.Add(thumb);
        var actions = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        actions.Children.Add(LayoutBtn(p, "Preview", false, FindClipsFromGallery));
        actions.Children.Add(LayoutBtn(p, "Add to my Shorts", true, FindClipsFromGallery));
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        var ring = ScoreRing(card.Score, 44);
        DockPanel.SetDock(ring, Dock.Right);
        row.Children.Add(ring);
        if (!LayoutCompact)
        {
            var why = ScoreBars(p, card);
            why.Width = 200;
            why.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(why, Dock.Right);
            row.Children.Add(why);
        }
        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        text.Children.Add(new TextBlock { Text = card.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text) });
        text.Children.Add(new TextBlock { Text = "\"" + card.Quote + "\"", FontSize = 12.5, FontStyle = FontStyles.Italic, Foreground = Brush(p.Text2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        text.Children.Add(new TextBlock { Text = card.Dur + " · starts at " + card.At, FontSize = 11.5, Foreground = Brush(p.Text2), Margin = new Thickness(0, 6, 0, 0) });
        row.Children.Add(text);
        var pane = new Border
        {
            Child = row, Margin = new Thickness(0, 0, 0, 10), CornerRadius = new CornerRadius(14),
            Background = Brush(p.Surface), BorderBrush = Brush(selected ? p.Gold : p.Border), BorderThickness = new Thickness(selected ? 2 : 1),
        };
        AutomationProperties.SetName(pane, "Clip card " + card.Title);
        return pane;
    }

    Border VerticalScoreCard(DesktopPalette p, ClipFace card, double width, bool selected)
    {
        var col = new StackPanel { Width = width, Margin = new Thickness(0, 0, 18, 18) };
        col.Children.Add(VerticalThumb(p, card, width, selected));
        col.Children.Add(new TextBlock { Text = card.Title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        col.Children.Add(new TextBlock { Text = $"Hook {card.Hook} · Flow {card.Flow} · Value {card.Value}", FontSize = 10, Foreground = Brush(p.Text2), Margin = new Thickness(0, 2, 0, 0) });
        var pane = new Border { Child = col };
        AutomationProperties.SetName(pane, "Clip card " + card.Title);
        return pane;
    }

    Border VerticalThumb(DesktopPalette p, ClipFace card, double width, bool selected)
    {
        double height = Math.Round(width * 16 / 9);
        var grid = new Grid();
        grid.Children.Add(new Border { Background = Brush(SceneColors[Math.Abs(card.Title.Length) % SceneColors.Length]) });
        var ring = ScoreRing(card.Score, width > 80 ? 30 : 22);
        ring.HorizontalAlignment = HorizontalAlignment.Left;
        ring.VerticalAlignment = VerticalAlignment.Top;
        ring.Margin = new Thickness(6);
        grid.Children.Add(ring);
        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(5, 1, 5, 1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(6),
            Child = new TextBlock { Text = card.Dur, FontSize = 10, Foreground = Brushes.White },
        });
        grid.Children.Add(new TextBlock
        {
            Text = card.Cap, FontSize = width > 80 ? 11 : 7, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 6, height * 0.28),
        });
        return new Border
        {
            Width = width, Height = height, CornerRadius = new CornerRadius(DesktopTokens.RadiiOf(DesktopLayout).Card),
            BorderBrush = Brush(selected ? p.Gold : p.Border), BorderThickness = new Thickness(selected ? 2 : 0),
            Child = grid, ClipToBounds = true, Margin = new Thickness(0, 0, 14, 0),
        };
    }

    Border ScoreRing(int score, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
        BorderBrush = Brush("#FFD25A"), BorderThickness = new Thickness(3),
        Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
        Child = new TextBlock { Text = score.ToString(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = size * 0.32, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        Margin = new Thickness(8, 0, 0, 0),
    };

    StackPanel ScoreBars(DesktopPalette p, ClipFace card)
    {
        var col = new StackPanel();
        col.Children.Add(new TextBlock { Text = "Why it scores", FontSize = 11, Foreground = Brush(p.Text2), Margin = new Thickness(0, 0, 0, 6) });
        foreach (var (label, value) in new[] { ("Hook", card.Hook), ("Flow", card.Flow), ("Value", card.Value) })
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            row.Children.Add(new TextBlock { Text = label, Width = 40, FontSize = 11, Foreground = Brush(p.Text2) });
            var num = new TextBlock { Text = value.ToString(), Width = 22, TextAlignment = TextAlignment.Right, FontSize = 11, Foreground = Brush(p.Text) };
            DockPanel.SetDock(num, Dock.Right);
            row.Children.Add(num);
            row.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(3), Background = Brush(p.Border), Child = new Border { Width = Math.Max(4, value * 1.2), Height = 5, CornerRadius = new CornerRadius(3), Background = Brush(p.Gold), HorizontalAlignment = HorizontalAlignment.Left } });
            col.Children.Add(row);
        }
        return col;
    }

    TextBlock GroupLabel(DesktopPalette p, string text) => new()
    {
        Text = text, FontSize = 10.5, Foreground = Brush(p.Text2), Margin = new Thickness(0, 10, 0, 6),
    };

    WrapPanel ChipRow(DesktopPalette p, string[] labels, string on)
    {
        var row = new WrapPanel();
        foreach (var label in labels) row.Children.Add(Chip(p, label, label == on));
        return row;
    }

    UIElement LayoutPreview(DesktopPalette p, DesktopLayoutKind kind)
    {
        var pal = DesktopTokens.PaletteOf(kind, ThemeManager.Current.Name == "Light Theme" || !ThemeManager.Current.Dark ? DesktopThemeMode.Light : DesktopThemeMode.Dark);
        var frame = new Border
        {
            Height = 118, CornerRadius = new CornerRadius(8), Background = Brush(pal.Bg),
            BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1), ClipToBounds = true,
        };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
        grid.RowDefinitions.Add(new RowDefinition());
        var title = new DockPanel { Background = Brush(pal.Chrome), LastChildFill = false };
        title.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = Brush(pal.Gold), Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        title.Children.Add(new TextBlock { Text = "V-Edit", FontSize = 8, Foreground = Brush(pal.Text), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetRow(title, 0);
        grid.Children.Add(title);
        var tools = new Border { Background = Brush(pal.Chrome), BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1) };
        if (kind == DesktopLayoutKind.GuidedScript)
            tools.Child = new TextBlock { Text = "1  Import    2  Script    3  Clips", FontSize = 7, Foreground = Brush(pal.GoldText), Margin = new Thickness(6, 2, 0, 0) };
        else if (kind == DesktopLayoutKind.StudioPages)
            tools.Child = new TextBlock { Text = "Undo   Redo          Export", FontSize = 7, Foreground = Brush(pal.Text2), Margin = new Thickness(6, 2, 0, 0) };
        else
            tools.Child = new TextBlock { Text = "Gallery    List              Export", FontSize = 7, Foreground = Brush(pal.Text2), Margin = new Thickness(6, 2, 0, 0) };
        Grid.SetRow(tools, 1);
        grid.Children.Add(tools);
        var body = new Grid { Margin = new Thickness(4) };
        Grid.SetRow(body, 2);
        if (kind == DesktopLayoutKind.GuidedScript)
        {
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            body.RowDefinitions.Add(new RowDefinition());
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            var script = MiniPane(pal, "Script  ·  Peace isn't…");
            var preview = MiniPane(pal, "Preview");
            Grid.SetColumn(preview, 1);
            var strip = new Border { Background = Brush(pal.Surface), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 3, 0, 0), Child = new Border { Height = 6, Margin = new Thickness(4), Background = Brush("#3D5A8A"), VerticalAlignment = VerticalAlignment.Center } };
            Grid.SetRow(strip, 1); Grid.SetColumnSpan(strip, 2);
            body.Children.Add(script); body.Children.Add(preview); body.Children.Add(strip);
        }
        else if (kind == DesktopLayoutKind.StudioPages)
        {
            body.RowDefinitions.Add(new RowDefinition());
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            var pages = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var name in new[] { "Home", "Clip", "Edit", "Cap", "Exp" })
                pages.Children.Add(new TextBlock { Text = name, FontSize = 7, Foreground = Brush(name == "Edit" ? pal.GoldText : pal.Text2), Margin = new Thickness(3, 0, 3, 0) });
            var pageBar = new Border { Background = Brush(pal.Chrome), Child = pages };
            Grid.SetRow(pageBar, 1);
            var desks = new Grid();
            desks.ColumnDefinitions.Add(new ColumnDefinition());
            desks.ColumnDefinitions.Add(new ColumnDefinition());
            desks.ColumnDefinitions.Add(new ColumnDefinition());
            desks.Children.Add(MiniPane(pal, "Media"));
            var prog = MiniPane(pal, "Program"); Grid.SetColumn(prog, 1); desks.Children.Add(prog);
            var fx = MiniPane(pal, "Effects"); Grid.SetColumn(fx, 2); desks.Children.Add(fx);
            body.Children.Add(desks);
            body.Children.Add(pageBar);
        }
        else
        {
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            var rail = new StackPanel { Background = Brush(pal.Chrome) };
            foreach (var name in new[] { "Home", "Clip", "Edit" })
                rail.Children.Add(new TextBlock { Text = name, FontSize = 7, Foreground = Brush(name == "Clip" ? pal.GoldText : pal.Text), Margin = new Thickness(2) });
            var desk = new Grid();
            desk.ColumnDefinitions.Add(new ColumnDefinition());
            desk.ColumnDefinitions.Add(new ColumnDefinition());
            desk.Children.Add(MiniPane(pal, "Browser"));
            var viewer = MiniPane(pal, "Viewer"); Grid.SetColumn(viewer, 1); desk.Children.Add(viewer);
            Grid.SetColumn(desk, 1);
            body.Children.Add(rail); body.Children.Add(desk);
        }
        grid.Children.Add(body);
        frame.Child = grid;
        AutomationProperties.SetName(frame, DesktopTokens.LayoutName(kind) + " preview");
        return frame;
    }

    Border MiniPane(DesktopPalette pal, string label) => new()
    {
        Background = Brush(pal.Surface), BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4), Margin = new Thickness(2),
        Child = new TextBlock { Text = label, FontSize = 8, Foreground = Brush(pal.Text2), Margin = new Thickness(4) },
    };

    readonly record struct ClipFace(string Title, string Cap, int Score, int Hook, int Flow, int Value, string Dur, string At, string Quote);
}
