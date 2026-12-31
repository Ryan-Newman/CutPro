using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace CutPro;

/// <summary>Spotlight tour step: title, body, optional UI target for the cutout.</summary>
internal readonly record struct SpotlightStep(string Title, string Body, Func<MainWindow, FrameworkElement?>? Target);

/// <summary>
/// First-run spotlight tour (Atlassian Spotlight / coach-mark style): short steps, cutout focus,
/// compact card with progress, optional “Don’t show again”. Honours <see cref="AppSettings.TutorialDone"/>.
/// </summary>
public static class Tutorial
{
    static readonly SpotlightStep[] Steps =
    {
        new("Meet your desk",
         "Import, preview, cut, and export — all on one screen. This takes under a minute.",
         null),
        new("Bring in your media",
         "Import with Ctrl+I. Clips land here; drag them onto the timeline below.",
         w => w.SideCard),
        new("Watch and cut",
         "Space plays. J / K / L shuttle. Select (V) and Razor (C) live on the timeline.",
         w => w.EditorCard),
        new("Shape the cut",
         "Edit on the timeline. Click the Properties chip for a quick edit of the selected clip.",
         w => w.PanelCard),
        new("Auto-create Shorts",
         "Auto-create Shorts (beside Auto reframe on the Program monitor) analyzes this sequence and proposes vertical 1080×1920 Shorts. Turn on Auto-edit in that window if you want pauses trimmed before sequences are created. Publish → Auto-create Shorts… opens the same tool.",
         w => w.AutoShortsBtn),
        new("Timeline sections",
         "Coloured bands (Intro, Hook, Footage, Ending…) show structure on the timeline. Sequence → Sections from markers, or apply Sequence → Viral Video Template… for a ready-made viral layout.",
         w => w.PanelCard),
        new("Auto-edit",
         "Sequence → Auto-edit… (or right-click a clip ▸ Auto-edit) builds containers, cuts, transitions, and overlays. Low still makes real trims; High can pull an intro from the clip.",
         w => w.MenuBar),
        new("Thumbnail Studio",
         "Publish → Thumbnail Studio… turns a frame into a YouTube thumbnail: text styles, subject cut-out, shapes, and a JPG under 2 MB for upload.",
         w => w.MenuBar),
        new("Make it yours",
         "Theme menu (top right) defaults to Black & Gold; pick another look anytime. Help → How to… covers text masks and popular cuts. Help → Advanced Tutorial… covers every major feature.",
         w => w.ThemeDrop),
        new("Support / Donate",
         "Optional support lives on the left icon bar (black & gold, above Settings). First click shows a short prayer prompt; Continue or a later click opens Stripe. V-Edit stays free — support does not unlock features.",
         w => w.ActSupportDonate),
    };

    public static void MaybeStart(MainWindow win)
    {
        if (AppSettings.Current.TutorialDone || AppSettings.ReadOnly) return;
        win.Dispatcher.BeginInvoke(() => Show(win), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public static void Show(MainWindow win, bool force = false)
    {
        if (!force && AppSettings.Current.TutorialDone) return;
        win.ShowLayoutPicker(() => new TutorialHost(win, StepsFor(win.DesktopLayout), persistTutorialDone: true, showDontShowAgain: true).Start());
    }

    /// <summary>Tutorial step titles (tests). The live tour starts with the layout picker, then these steps.</summary>
    internal static IReadOnlyList<string> StepTitles => new[] { "Choose your layout" }.Concat(Steps.Select(s => s.Title)).ToList();

    internal static SpotlightStep[] StepsFor(DesktopLayoutKind kind)
    {
        var first = kind switch
        {
            DesktopLayoutKind.StudioPages => new SpotlightStep("Meet Studio Pages",
                "Home, Auto Clip, Edit, Captions and Export sit on the page bar. Ctrl+1 through Ctrl+5 switch pages.",
                w => w.LayoutNavForTest),
            DesktopLayoutKind.ClipFirstDesk => new SpotlightStep("Meet Clip First Desk",
                "The sidebar leads with Auto Clip. Ctrl+1 through Ctrl+6 jump Home, Auto Clip, Edit, Captions, Export and Calendar. Ctrl+B collapses the sidebar.",
                w => w.LayoutNavForTest),
            _ => new SpotlightStep("Meet Guided Script",
                "Import, Script, Clips, Captions, Share. The transcript is the editing surface. Ctrl+1 through Ctrl+5 jump steps, Ctrl+Enter goes Next.",
                w => w.LayoutBarForTest),
        };
        return new[] { first }.Concat(Steps.Skip(1)).ToArray();
    }
}

/// <summary>Long-form spotlight tour of the editor (Help → Advanced Tutorial…). Does not change first-run skip.</summary>
public static class AdvancedTutorial
{
    static readonly SpotlightStep[] Steps =
    {
        new("Advanced tour",
         "This walkthrough names real menus and panels in V-Edit. Press Escape to close; reopen anytime from Help → Advanced Tutorial….",
         null),
        new("Menus & commands",
         "File through Help across the top. Click the center bar or press Ctrl+Shift+P for the command palette (every action and shortcut).",
         w => w.CommandCenterBtn),
        new("Project & import",
         "Project panel: bins, ratings, keywords, proxies. File → Import Media (Ctrl+I), Record Screen / Webcam / Voice-over, Relink Offline Media, Collect Files, Import Sequence (XML, OTIO, EDL).",
         w => w.ActProject),
        new("Auto-save versions",
         "File → Auto-Save Versions… lists automatic snapshots of this project; open one as an unsaved copy.",
         w => w.MenuBar),
        new("Source monitor",
         "Window → Source Monitor (or the command palette) for Insert (, ) and Overwrite (. ) at the playhead, Match Frame (F), and In / Out marks.",
         w => w.EditorCard),
        new("Program monitor",
         "Space and transport controls play the active sequence. Resolution 1/2 and 1/4 ease scrubbing; F11 is full-screen playback.",
         w => w.EditorCard),
        new("Formats & layout",
         "16:9, Shorts (9:16), 1:1, and 4:5 toggles set the sequence shape. Layout chooses Fill (crop), Fit + blur, or Fit (bars). Sequence menu mirrors these and adds Sequence Settings….",
         w => w.Fmt169),
        new("Auto reframe",
         "With Layout on Fill, Auto reframe pans V1 clips to keep a tracked object or subject in frame. Clip → Auto Reframe with Push-in… adds a zoom path.",
         w => w.AutoReframeBtn.IsVisible ? w.AutoReframeBtn : w.EditorTools),
        new("Auto-create Shorts",
         "Auto-create Shorts scans markers, speech, loud moments, and cuts, then offers 1080×1920 Short sequences. Enable Auto-edit in the window to trim pauses on each new Short. Program monitor button or Publish → Auto-create Shorts….",
         w => w.AutoShortsBtn),
        new("Timeline sections",
         "Sequence → Sections from markers paints Intro / Hook / Footage / Ending containers on the timeline. Viral Video Template… adds hooks every N seconds and ending CTAs.",
         w => w.PanelCard),
        new("Viral Video template",
         "Sequence → Viral Video Template… colour-codes Intro, Footage, recurring Hook bands, and an Ending with Like and Subscribe graphics.",
         w => w.MenuBar),
        new("Auto-edit",
         "Sequence → Auto-edit… or right-click a clip — containers, visible cuts at every level, dissolves and hooks on Medium+, intro/outro on High.",
         w => w.MenuBar),
        new("Thumbnail Studio",
         "Publish → Thumbnail Studio… (same as Publish window Design…) — frame grab, templates, cut-out subject, export a cover JPG.",
         w => w.MenuBar),
        new("How to & text mask",
         "Help → How to… walks through retention edits, grades, and Shorts. Text mask: add a title, Effect Controls → Text mask → Reveal so video shows only through the letters (try the button in How to).",
         w => w.MenuBar),
        new("Objects & masks",
         "Select object (AI click), ellipse, rectangle, or freehand masks on the Program monitor. ◀ Track / Track ▶ / ◀ Both ▶ propagate masks; keyframes live in Effect Controls.",
         w => w.ToolAI),
        new("AI model download",
         "First use of Select object (AI) asks to download the segmentation model to this PC; nothing is uploaded. Same consent path for Remove Background and similar tools.",
         w => w.ToolAI),
        new("Remove object & clean plate",
         "Effect Controls → Object masks (with a tracked mask): Remove Object… fills the mask from other frames; Clean Plate adds a still background to the Project panel.",
         w => w.InspCard),
        new("Timeline tools",
         "Select (V), Razor (C), Trim (B ripple, N rolling, R rate, Y slip, U slide). Add Edit (Ctrl+K), Delete / Ripple Delete, In–Out Lift (;) and Extract ('), Snap (S), time snap, zoom.",
         w => w.ToolSelect),
        new("Keyframes",
         "KEYFRAMES tab: dope sheet and graph editor for the selected clip — Linear, Easy Ease, Hold, and more on the bar above.",
         w => w.TabKeys),
        new("Sequences & nests",
         "Tabs across the timeline switch sequences (+ for New Sequence). Sequence → Nest…, Adjustment Layer, render previews, duplicate / rename / delete.",
         w => w.SeqTabs),
        new("Multi-camera",
         "Sequence → Create Multi-Camera Source Sequence…, then Multi-Camera View (Shift+0). Program monitor Multi-Cam shows every angle; click one or press 1–9 to cut.",
         w => w.MultiCamBtn.IsVisible ? w.MultiCamBtn : w.PanelCard),
        new("Effect Controls",
         "Motion, opacity, colour, transitions, and stacked effects for the selected clip. Ctrl+Alt+B toggles this panel; drag chips in the Inspector header to reorder FX.",
         w => w.InspCard),
        new("Node Comp",
         "Clip → Edit Node Comp… or Window → Node Comp… opens the node graph (MediaIn, blur, merge, …). Effect Controls → Node Comp enables it on the clip.",
         w => w.InspCard),
        new("OCIO colour",
         "Sequence → Sequence Settings…: colour working space, OCIO config path, display and view (preview matches export through the grade LUT).",
         w => w.MenuBar),
        new("Clip menu",
         "Clip menu: Speed/Duration (Ctrl+R), frame hold, presets, scene edit detection, sync by sound, beats / cut to the beat, auto ducking, colour match, remove background, blur faces, and nest.",
         w => w.MenuBar),
        new("Titles & captions",
         "Titles panel: styled text, themes, roll/crawl, verse graphics. Captions panel builds speech captions and SRT/VTT; Marker → Copy YouTube Chapters.",
         w => w.ActTitles),
        new("Graphic templates",
         "Titles view lists built-in graphics (lower thirds, stickers, …). Clip → Save as Graphic Template… saves your title to that gallery.",
         w => w.ActTitles),
        new("Transitions library",
         "Library → Transitions: drag Cross Dissolve, Page Peel, and the rest onto a cut (double-click to apply). Sequence → Apply Video Transition (Ctrl+D) uses the default.",
         w => w.ActEffects),
        new("Library looks & SFX",
         "Library → Looks, Sounds, and Favorites: preview on the selected clip, then drag or double-click to apply.",
         w => w.ActEffects),
        new("Colour & scopes",
         "Lumetri Scopes (waveform, parade, vectorscope, histogram). Clip → Auto Colour or Colour Match; grade in Effect Controls — curves, HSL secondary, LUTs, HDR tone-map (media HDR menu).",
         w => w.ActScopes),
        new("Audio",
         "Audio Track Mixer: volume, pan, mute, solo, automation, submixes, meters. Clip → Detect Beats, Auto Ducking…; Sequence → Match Loudness; Help → VST3 Plug-ins….",
         w => w.ActMixer),
        new("5.1 surround export",
         "File → Export… → Stereo / Mono / 5.1 surround. Right-click an audio track header → 5.1 Output to assign front, centre, surround, or LFE.",
         w => w.ActMixer),
        new("Transcript",
         "Transcript panel: edit the video by editing words. Captions panel is separate for timed subtitles and export.",
         w => w.ActTranscript),
        new("Markers & history",
         "Markers menu and Markers dock: sequence and clip markers, chapters. Edit → History lists undo steps; Edit → Markers opens the dock.",
         w => w.PanelCard),
        new("Export & queue",
         "Export (Ctrl+E) or the title-bar Export button: presets for YouTube, Shorts, ProRes, HDR, and more. File → Export EDL / OpenTimelineIO; Queue panel runs background jobs.",
         w => w.ActQueue),
        new("Smart render",
         "In File → Export…, turn on Copy unchanged stretches (smart render) for H.264 / HEVC when a stretch is one plain matching clip.",
         w => w.TitleCard),
        new("Publish",
         "Publish → Publish… (Ctrl+Shift+U), Thumbnail Studio…, Intro & Hook…, Auto-create Shorts…, and auto-upload after export.",
         w => w.MenuBar),
        new("Publish OAuth & accounts",
         "Publish → Accounts & Upload Settings…: paste your developer OAuth client, Connect, then use Publish → YouTube…, TikTok…, and the other platforms.",
         w => w.MenuBar),
        new("Keyboard shortcuts",
         "Help → Keyboard Shortcuts or Settings (activity bar): scroll the shortcut list, click a command to change keys, Reset for defaults.",
         w => w.ActSettings),
        new("Ministry link",
         "Title-bar ministry QR opens All Glory To God Ministries; Help → All Glory To God Ministries… is the same site.",
         w => w.MinistryBtn),
        new("View & workspaces",
         "View: side bar (Ctrl+B), panels, color themes, Nature Backgrounds, Customize Theme…. Window: float Program / Timeline, workspaces, maximize panel under mouse (`).",
         w => w.ActSettings),
        new("Help & status",
         "Status bar: task text, daily Bible verse, format chip. Help: Keyboard Shortcuts, Tutorial, Advanced Tutorial, How to…, Check for Updates, About.",
         w => w.StatusCard),
    };

    public static void Show(MainWindow win) => new TutorialHost(win, Steps, persistTutorialDone: false, showDontShowAgain: false).Start();

    internal static IReadOnlyList<string> StepTitles => Steps.Select(s => s.Title).ToList();
}

sealed class TutorialHost
{
    readonly MainWindow win;
    readonly SpotlightStep[] steps;
    readonly bool persistTutorialDone;
    readonly bool showDontShowAgain;
    readonly Canvas stage;
    readonly ShapePath dimPath = new() { IsHitTestVisible = true };
    readonly Border glow = new() { IsHitTestVisible = false, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2) };
    readonly Border card;
    readonly TextBlock stepLabel, title, body;
    readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
    readonly Button nextBtn, backBtn;
    readonly TranslateTransform cardShift = new();
    readonly Button neverLink;
    int step;
    Rect hole;
    bool dismissForever;

    internal static IReadOnlyList<string> StepTitles => Tutorial.StepTitles;

    public TutorialHost(MainWindow win, SpotlightStep[] steps, bool persistTutorialDone, bool showDontShowAgain)
    {
        this.win = win;
        this.steps = steps;
        this.persistTutorialDone = persistTutorialDone;
        this.showDontShowAgain = showDontShowAgain;
        stage = new Canvas { Background = Brushes.Transparent, ClipToBounds = true };
        Panel.SetZIndex(stage, 20000);
        if (win.Content is Grid root) { Grid.SetRowSpan(stage, 99); Grid.SetColumnSpan(stage, 99); root.Children.Add(stage); }
        else if (win.Content is Panel p) p.Children.Add(stage);

        dimPath.Fill = new SolidColorBrush(Color.FromArgb(152, 8, 10, 14));
        glow.BorderThickness = new Thickness(2.5);
        glow.BorderBrush = new SolidColorBrush(Color.FromArgb(240, 0xF0, 0xD0, 0x5A));
        glow.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Color.FromRgb(0xC9, 0xA2, 0x27), BlurRadius = 28, ShadowDepth = 0, Opacity = 0.92,
        };
        stage.Children.Add(dimPath);
        stage.Children.Add(glow);

        card = new Border
        {
            Width = 340, Padding = new Thickness(20, 18, 20, 16), CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1), SnapsToDevicePixels = true,
            RenderTransform = cardShift,
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.38 };

        stepLabel = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 0, 0, 6) };
        title = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        body = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 18, FontSize = 13, Opacity = 0.88, Margin = new Thickness(0, 0, 0, 4) };

        nextBtn = new Button
        {
            Content = "Next", Padding = new Thickness(18, 8, 18, 8), FontWeight = FontWeights.SemiBold,
            MinWidth = 84, Cursor = Cursors.Hand,
        };
        nextBtn.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        nextBtn.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        nextBtn.Click += (_, _) => Advance();

        backBtn = new Button
        {
            Content = "Back", Padding = new Thickness(12, 8, 12, 8), MinWidth = 64, Opacity = 0.85,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
        };
        backBtn.Click += (_, _) => { if (step > 0) { step--; Paint(animate: true); } };

        var skipLink = new Button
        {
            Content = "Skip", Padding = new Thickness(8, 8, 8, 8), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Opacity = 0.55, Cursor = Cursors.Hand, FontSize = 12,
        };
        skipLink.Click += (_, _) => Finish(dismissForever);

        neverLink = new Button
        {
            Content = "Don’t show again", Padding = new Thickness(0, 0, 0, 0), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Opacity = 0.5, Cursor = Cursors.Hand, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
            Visibility = showDontShowAgain ? Visibility.Visible : Visibility.Collapsed,
        };
        neverLink.Click += (_, _) => Finish(true);

        var nav = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(nextBtn, Dock.Right);
        DockPanel.SetDock(skipLink, Dock.Left);
        nav.Children.Add(skipLink);
        nav.Children.Add(nextBtn);
        nav.Children.Add(backBtn);

        var stack = new StackPanel();
        stack.Children.Add(stepLabel);
        stack.Children.Add(dots);
        stack.Children.Add(title);
        stack.Children.Add(body);
        stack.Children.Add(nav);
        stack.Children.Add(neverLink);
        card.Child = stack;
        stage.Children.Add(card);

        BuildDots();
        stage.Focusable = true;
        stage.PreviewKeyDown += Stage_KeyDown;
        stage.SizeChanged += (_, _) => Paint(animate: false);
        win.SizeChanged += OnWinSized;
        win.LocationChanged += OnWinSized;

        stage.Opacity = 0;
        stage.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        stage.Loaded += (_, _) => { stage.Focus(); Paint(animate: false); };
        if (stage.IsLoaded) { stage.Focus(); Paint(animate: false); }
    }

    public void Start() { }

    void OnWinSized(object? s, EventArgs e) => Paint(animate: false);

    void BuildDots()
    {
        dots.Children.Clear();
        for (int i = 0; i < steps.Length; i++)
        {
            var d = new Ellipse
            {
                Width = 7, Height = 7, Margin = new Thickness(3, 0, 3, 0),
                Fill = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            };
            dots.Children.Add(d);
        }
    }

    void Stage_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Finish(dismissForever); e.Handled = true; }
        else if (e.Key is Key.Right or Key.Enter or Key.Space) { Advance(); e.Handled = true; }
        else if (e.Key == Key.Left && step > 0) { step--; Paint(animate: true); e.Handled = true; }
    }

    void Paint(bool animate)
    {
        double sw = Math.Max(1, stage.ActualWidth), sh = Math.Max(1, stage.ActualHeight);
        var s = steps[step];
        stepLabel.Text = $"{step + 1} of {steps.Length}";
        title.Text = s.Title;
        body.Text = s.Body;
        bool last = step == steps.Length - 1;
        nextBtn.Content = last ? "Done" : "Next";
        backBtn.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;

        for (int i = 0; i < dots.Children.Count; i++)
        {
            if (dots.Children[i] is Ellipse el)
                el.Fill = new SolidColorBrush(i == step ? Color.FromRgb(255, 255, 255) : Color.FromArgb(55, 255, 255, 255));
        }

        FrameworkElement? target = null;
        try { target = s.Target?.Invoke(win); } catch { }
        bool hasHole = target is { IsVisible: true, ActualWidth: > 24, ActualHeight: > 24 };
        if (hasHole)
        {
            try
            {
                hole = target!.TransformToVisual(stage).TransformBounds(new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                hole.Inflate(6, 6);
                hole = Rect.Intersect(hole, new Rect(8, 8, sw - 16, sh - 16));
                if (hole.IsEmpty) hasHole = false;
            }
            catch { hasHole = false; }
        }

        if (!hasHole)
            hole = new Rect(sw / 2 - 1, sh / 2 - 1, 2, 2); // degenerate: full dim

        var full = new RectangleGeometry(new Rect(0, 0, sw, sh));
        Geometry cut = hasHole
            ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hole, 10, 10))
            : full;
        dimPath.Data = cut;
        Canvas.SetLeft(dimPath, 0); Canvas.SetTop(dimPath, 0);

        if (hasHole)
        {
            glow.Visibility = Visibility.Visible;
            glow.Width = hole.Width; glow.Height = hole.Height;
            Canvas.SetLeft(glow, hole.Left); Canvas.SetTop(glow, hole.Top);
        }
        else glow.Visibility = Visibility.Collapsed;

        PlaceCard(sw, sh, hasHole, animate);
    }

    void PlaceCard(double sw, double sh, bool hasHole, bool animate)
    {
        card.Measure(new Size(340, sh));
        double cw = 340, ch = Math.Max(160, card.DesiredSize.Height);
        double x, y;
        if (!hasHole)
        {
            x = (sw - cw) / 2; y = (sh - ch) / 2;
        }
        else
        {
            bool below = hole.Bottom + 16 + ch < sh - 16;
            x = Math.Clamp(hole.Left + hole.Width / 2 - cw / 2, 16, Math.Max(16, sw - cw - 16));
            y = below ? hole.Bottom + 14 : Math.Max(16, hole.Top - ch - 14);
            if (hole.Height > sh * 0.55)
            {
                y = hole.Top > sh * 0.4 ? 24 : sh - ch - 24;
                x = (sw - cw) / 2;
            }
        }

        if (animate)
        {
            var ax = new DoubleAnimation(x, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var ay = new DoubleAnimation(y, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            card.BeginAnimation(Canvas.LeftProperty, ax);
            card.BeginAnimation(Canvas.TopProperty, ay);
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(180)));
        }
        else
        {
            card.BeginAnimation(Canvas.LeftProperty, null);
            card.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetLeft(card, x); Canvas.SetTop(card, y);
            card.Opacity = 1;
        }
    }

    void Advance()
    {
        if (step >= steps.Length - 1) { Finish(dismissForever); return; }
        step++;
        Paint(animate: true);
    }

    void Finish(bool saveSkip)
    {
        dismissForever = saveSkip || dismissForever;
        if (persistTutorialDone && dismissForever)
        {
            AppSettings.Current.TutorialDone = true;
            AppSettings.Save();
        }
        win.SizeChanged -= OnWinSized;
        win.LocationChanged -= OnWinSized;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        fade.Completed += (_, _) =>
        {
            if (stage.Parent is Panel p) p.Children.Remove(stage);
        };
        stage.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}