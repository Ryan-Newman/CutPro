using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CutPro;

/// <summary>
/// Three swappable Windows layouts over the same editor: A Studio Pages, B Guided Script (default), C Clip First Desk.
/// Chrome and task pages are views; import, Auto Clip, captions, reframe, effects, export and updates stay on MainWindow.
/// </summary>
public partial class MainWindow
{
    readonly DesktopShell shell = new();
    internal DesktopLayoutKind DesktopLayout => shell.Layout;
    internal DesktopScreen LayoutScreen => shell.Screen;
    internal bool LayoutCompact { get; private set; }
    internal bool LayoutPickerOpen => layoutPicker is { IsVisible: true };
    internal FrameworkElement? LayoutBarForTest => layoutBar;
    internal FrameworkElement? LayoutPageForTest => layoutPage;
    internal FrameworkElement? LayoutNavForTest => layoutNav;

    Border? layoutBar, layoutPage, layoutNav, layoutPicker;
    readonly DockPanel layoutTools = new() { LastChildFill = true };
    readonly ContentControl layoutPageBody = new();
    bool layoutReady, layoutShotMode, applyingChrome, sideBeforeLayout = true, inspBeforeLayout = true;
    string chromeSig = "";
    double timelineBeforeLayout = 300;

    internal void InitLayout()
    {
        shell.Load(S.DesktopLayout, S.LayoutChosen, startOnEdit: AppSettings.ReadOnly);
        timelineBeforeLayout = S.TimelineHeight;
        sideBeforeLayout = sideVisible;
        inspBeforeLayout = inspVisible;
        BuildLayoutChrome();
        SizeChanged += (_, _) => ApplyLayoutChrome();
        ThemeManager.Changed += ApplyLayoutPalette;
        layoutReady = true;
        bool tests = AppSettings.ReadOnly && !layoutShotMode;
        ShowDesktopScreen(tests ? DesktopScreen.Edit : shell.Screen, animate: false);
        ApplyLayoutPalette();
    }

    internal void SetDesktopLayout(DesktopLayoutKind kind, bool persist = true)
    {
        chromeSig = "";
        shell.SelectLayout(kind);
        if (persist && !AppSettings.ReadOnly)
        {
            S.DesktopLayout = shell.StoreLetter;
            S.LayoutChosen = true;
            AppSettings.Save();
        }
        ApplyLayoutPalette();
        ApplyLayoutChrome();
        ShowDesktopScreen(LayoutScreen, animate: false);
        BuildLayoutSettings();
        SetTask(DesktopTokens.LayoutName(kind) + " layout", 1800);
    }

    internal void ShowDesktopScreen(DesktopScreen screen, bool animate = true)
    {
        chromeSig = "";
        shell.Show(screen);
        if (!layoutReady && layoutBar == null) return;
        ApplyLayoutChrome();
        bool home = screen == DesktopScreen.Home;
        bool clip = screen == DesktopScreen.AutoClip;
        bool cap = screen == DesktopScreen.Captions;
        bool exp = screen == DesktopScreen.Export;
        bool cal = screen == DesktopScreen.Calendar;
        bool page = home || cap || exp || cal || (clip && autoClip is not { IsOpen: true });

        if (layoutPage != null)
        {
            var pal = CurrentPalette();
            layoutPage.Background = Brush(pal.Bg);
            if (layoutNav != null) layoutNav.Background = Brush(pal.Chrome);
            layoutPage.Visibility = page ? Visibility.Visible : Visibility.Collapsed;
            if (page) layoutPageBody.Content = screen switch
            {
                DesktopScreen.Home => BuildHomePage(),
                DesktopScreen.Captions => BuildCaptionsPage(),
                DesktopScreen.Export => BuildExportPage(),
                DesktopScreen.AutoClip => BuildAutoClipPage(),
                DesktopScreen.Calendar => BuildCalendarPage(),
                _ => BuildHomePage(),
            };
        }

        if (screen is DesktopScreen.Edit or DesktopScreen.AutoClip or DesktopScreen.Captions or DesktopScreen.Export)
            PlaceImportedMediaOnTimeline();

        if (clip)
        {
            if (ed.End >= ShortsPlanner.MinDur - 0.1) ShowAutoClip();
            else if (layoutPage != null) layoutPage.Visibility = Visibility.Visible;
        }
        else if (autoClip is { IsOpen: true } && screen != DesktopScreen.AutoClip)
            HideAutoClip();

        if (screen == DesktopScreen.Edit) ApplyEditArrangement();
        else RestoreEditorChrome(keepTimeline: false);

        if (screen == DesktopScreen.Captions) ShowSideView("Captions", animate: false);
        if (animate && !ReduceMotion()) PulseLayoutPage();
        AutomationProperties.SetName(this, "V-Edit · " + DesktopTokens.LayoutName(DesktopLayout) + " · " + screen);
    }

    internal void ShowDesktopScreenForTest(DesktopScreen screen) => ShowDesktopScreen(screen, animate: false);

    void BuildLayoutChrome()
    {
        if (Frame.RowDefinitions.Count == 3)
        {
            Frame.RowDefinitions.Insert(1, new RowDefinition { Height = new GridLength(44) });
            foreach (UIElement child in Frame.Children)
            {
                int row = Grid.GetRow(child);
                if (row >= 1) Grid.SetRow(child, row + 1);
                if (Grid.GetRowSpan(child) >= 3) Grid.SetRowSpan(child, 4);
            }
        }

        layoutBar = new Border { Padding = new Thickness(12, 0, 12, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
        layoutBar.Child = layoutTools;
        Grid.SetRow(layoutBar, 1);
        Frame.Children.Add(layoutBar);
        AutomationProperties.SetName(layoutBar, "Layout toolbar");

        layoutNav = new Border { Visibility = Visibility.Collapsed };
        Grid.SetRow(layoutNav, 2);
        Grid.SetColumnSpan(layoutNav, 1);
        Panel.SetZIndex(layoutNav, 20);
        Frame.Children.Add(layoutNav);

        layoutPage = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(0), AllowDrop = true };
        layoutPage.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        layoutPage.Drop += (_, e) => Bin_Drop(this, e);
        layoutPage.Child = layoutPageBody;
        Grid.SetRow(layoutPage, 2);
        Grid.SetColumnSpan(layoutPage, 4);
        Panel.SetZIndex(layoutPage, 25);
        // The body lives in Frame row 2 after the insert; page covers that row.
        Frame.Children.Add(layoutPage);
        AutomationProperties.SetName(layoutPage, "Task page");
        PlaceAutoClipHost();
    }

    void ApplyLayoutChrome()
    {
        if (layoutBar == null || applyingChrome) return;
        applyingChrome = true;
        try { ApplyLayoutChromeCore(); }
        finally { applyingChrome = false; }
    }

    void ApplyLayoutChromeCore()
    {
        if (layoutBar == null) return;
        bool wasCompact = LayoutCompact;
        shell.SetSize(ActualWidth, ActualHeight);
        LayoutCompact = shell.Compact;
        if (wasCompact != LayoutCompact && LayoutScreen == DesktopScreen.Edit)
            Dispatcher.BeginInvoke(ApplyEditArrangement, System.Windows.Threading.DispatcherPriority.Background);
        string sig = $"{DesktopLayout}|{LayoutScreen}|{LayoutCompact}|{ThemeManager.Current.Name}|{ActualWidth:0}|{ActualHeight:0}";
        if (sig == chromeSig && layoutTools.Children.Count > 0) return;
        chromeSig = sig;
        var p = CurrentPalette();
        layoutBar.Background = Brush(p.Chrome);
        layoutBar.BorderBrush = Brush(p.Border);
        layoutBar.Height = LayoutCompact ? 40 : 44;
        if (Frame.RowDefinitions.Count > 1)
            Frame.RowDefinitions[1].Height = new GridLength(layoutBar.Height);

        layoutTools.Children.Clear();
        if (DesktopLayout == DesktopLayoutKind.GuidedScript) BuildStepBar(p);
        else if (DesktopLayout == DesktopLayoutKind.StudioPages) BuildStudioTools(p);
        else BuildClipTools(p);

        ApplyNav(p);
        ApplyMenuCompact();
        ActivityCard.Visibility = Visibility.Collapsed;
        FontFamily = new FontFamily(DesktopTokens.FontOf(DesktopLayout));
        if (LayoutScreen == DesktopScreen.Edit)
            Dispatcher.BeginInvoke(() => { FitColumns(); FitTransport(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void BuildStepBar(DesktopPalette p)
    {
        int active = DesktopTokens.StepOf(LayoutScreen);
        var steps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < DesktopTokens.StepNames.Length; i++)
        {
            int step = i;
            bool done = i < active, on = i == active;
            var num = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11),
                Background = i <= active ? Brush(p.Gold) : Brushes.Transparent,
                BorderBrush = Brush(i <= active ? p.Gold : p.Border), BorderThickness = new Thickness(1.5),
                Child = new TextBlock
                {
                    Text = done ? "✓" : (i + 1).ToString(), FontSize = 11, FontWeight = FontWeights.Bold,
                    Foreground = Brush(i <= active ? p.OnGold : p.Text2),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var label = new TextBlock
            {
                Text = DesktopTokens.StepNames[i], FontSize = 13,
                FontWeight = on ? FontWeights.Bold : FontWeights.Medium,
                Foreground = Brush(on ? p.Text : p.Text2), VerticalAlignment = VerticalAlignment.Center,
                Visibility = LayoutCompact && !on ? Visibility.Collapsed : Visibility.Visible,
            };
            var btn = new Button
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
                Padding = new Thickness(4, 2, 4, 2), MinHeight = 32,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { num, label } },
            };
            AutomationProperties.SetName(btn, "Step " + (i + 1) + " " + DesktopTokens.StepNames[i]);
            btn.Click += (_, _) => ShowDesktopScreen(DesktopTokens.ScreenOfStep(step));
            steps.Children.Add(btn);
            if (i < 4)
                steps.Children.Add(new Border { Width = LayoutCompact ? 10 : 22, Height = 1.5, Background = Brush(i < active ? p.Gold : p.Border), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(EffectsEntryButton(p));
        if (!LayoutCompact)
            right.Children.Add(LayoutBtn(p, "Back", false, () => ShowDesktopScreen(DesktopTokens.ScreenOfStep(Math.Max(0, active - 1)))));
        right.Children.Add(LayoutBtn(p, LayoutScreen == DesktopScreen.Export ? "Export" : "Next", true, () =>
        {
            if (LayoutScreen == DesktopScreen.Export) Export_Click(this, new RoutedEventArgs());
            else ShowDesktopScreen(DesktopTokens.ScreenOfStep(Math.Min(4, active + 1)));
        }));
        DockPanel.SetDock(right, Dock.Right);
        layoutTools.Children.Add(right);
        layoutTools.Children.Add(steps);
    }

    void BuildStudioTools(DesktopPalette p)
    {
        layoutTools.Children.Add(LayoutBtn(p, "Undo", false, ed.Undo));
        layoutTools.Children.Add(LayoutBtn(p, "Redo", false, ed.Redo));
        if (!LayoutCompact)
            layoutTools.Children.Add(new TextBlock { Text = ProjectTitleLine(), Foreground = Brush(p.Text2), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(EffectsEntryButton(p));
        right.Children.Add(LayoutBtn(p, LayoutCompact ? "Search" : "Search or run a command", false, () => OpenPalette()));
        right.Children.Add(LayoutBtn(p, "Export", true, () => Export_Click(this, new RoutedEventArgs())));
        DockPanel.SetDock(right, Dock.Right);
        layoutTools.Children.Add(right);
    }

    void BuildClipTools(DesktopPalette p)
    {
        if (!LayoutCompact)
        {
            string[] segs = LayoutScreen switch
            {
                DesktopScreen.Edit => ["Program", "Source", "Transcript"],
                DesktopScreen.AutoClip => ["Gallery", "List"],
                DesktopScreen.Captions => ["9:16", "16:9", "1:1"],
                DesktopScreen.Export => ["Export", "Schedule"],
                _ => [],
            };
            if (segs.Length > 0) layoutTools.Children.Add(Segmented(p, segs));
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(EffectsEntryButton(p));
        right.Children.Add(LayoutBtn(p, LayoutCompact ? "Search" : "Search or run a command", false, () => OpenPalette()));
        right.Children.Add(LayoutBtn(p, LayoutScreen == DesktopScreen.AutoClip ? "Export 3" : "Export", true, () => Export_Click(this, new RoutedEventArgs())));
        DockPanel.SetDock(right, Dock.Right);
        layoutTools.Children.Add(right);
    }

    void ApplyNav(DesktopPalette p)
    {
        if (layoutNav == null || layoutPage == null) return;
        bool studio = DesktopLayout == DesktopLayoutKind.StudioPages;
        bool desk = DesktopLayout == DesktopLayoutKind.ClipFirstDesk;
        layoutNav.Visibility = studio || desk ? Visibility.Visible : Visibility.Collapsed;
        layoutNav.Background = Brush(p.Chrome);
        layoutNav.BorderBrush = Brush(p.Border);

        if (studio)
        {
            layoutNav.BorderThickness = new Thickness(0, 1, 0, 0);
            layoutNav.VerticalAlignment = VerticalAlignment.Bottom;
            layoutNav.HorizontalAlignment = HorizontalAlignment.Stretch;
            layoutNav.Width = double.NaN;
            layoutNav.Height = LayoutCompact ? 34 : 48;
            layoutNav.Margin = new Thickness(0);
            Grid.SetColumn(layoutNav, 0);
            Grid.SetColumnSpan(layoutNav, 4);
            Panel.SetZIndex(layoutNav, 40);
            layoutNav.Child = PageBar(p);
            layoutPage.Margin = new Thickness(0, 0, 0, layoutNav.Height);
            BodyMargin(new Thickness(0, 0, 0, layoutNav.Height));
        }
        else if (desk)
        {
            bool rail = LayoutCompact || LayoutScreen is DesktopScreen.Edit or DesktopScreen.Captions;
            layoutNav.BorderThickness = new Thickness(0, 0, 1, 0);
            layoutNav.VerticalAlignment = VerticalAlignment.Stretch;
            layoutNav.HorizontalAlignment = HorizontalAlignment.Left;
            layoutNav.Width = rail ? 52 : 210;
            layoutNav.Height = double.NaN;
            layoutNav.Margin = new Thickness(0);
            Grid.SetColumn(layoutNav, 0);
            Grid.SetColumnSpan(layoutNav, 1);
            layoutNav.Child = SideNav(p, rail);
            layoutPage.Margin = new Thickness(layoutNav.Width, 0, 0, 0);
            BodyMargin(new Thickness(layoutNav.Width, 0, 0, 0));
        }
        else
        {
            layoutPage.Margin = new Thickness(0);
            BodyMargin(new Thickness(0));
        }
    }

    void BodyMargin(Thickness margin)
    {
        foreach (UIElement child in Frame.Children)
            if (child is Grid g && Grid.GetRow(g) == 2)
                g.Margin = margin;
    }

    UIElement PageBar(DesktopPalette p)
    {
        var row = new Grid();
        for (int i = 0; i < 5; i++) row.ColumnDefinitions.Add(new ColumnDefinition());
        (DesktopScreen Screen, string Label)[] items =
        [
            (DesktopScreen.Home, "Home"), (DesktopScreen.AutoClip, "Auto Clip"), (DesktopScreen.Edit, "Edit"),
            (DesktopScreen.Captions, "Captions"), (DesktopScreen.Export, "Export"),
        ];
        for (int i = 0; i < items.Length; i++)
        {
            var (screen, label) = items[i];
            bool on = LayoutScreen == screen;
            var btn = new Button
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0, 2, 0, 0),
                BorderBrush = Brush(on ? p.Gold : p.Chrome), Cursor = Cursors.Hand,
                Padding = new Thickness(4, 4, 4, 4), MinHeight = 32,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Foreground = Brush(on ? p.GoldText : p.Text),
                Content = new TextBlock { Text = label, TextTrimming = TextTrimming.None, TextAlignment = TextAlignment.Center, Foreground = Brush(on ? p.GoldText : p.Text) },
                FontSize = 11, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
            };
            AutomationProperties.SetName(btn, label + " page");
            var go = screen;
            btn.Click += (_, _) => ShowDesktopScreen(go);
            Grid.SetColumn(btn, i);
            row.Children.Add(btn);
        }
        return row;
    }

    UIElement SideNav(DesktopPalette p, bool rail)
    {
        var col = new DockPanel { Margin = new Thickness(rail ? 6 : 10, 8, rail ? 6 : 10, 8) };
        var settings = NavBtn(p, "Settings", rail, LayoutScreen == DesktopScreen.Home && SettingsView.Visibility == Visibility.Visible, () => ShowSideView("Settings"));
        DockPanel.SetDock(settings, Dock.Bottom);
        col.Children.Add(settings);
        var stack = new StackPanel();
        (DesktopScreen? Screen, string Label, Action Go)[] items =
        [
            (DesktopScreen.Home, "Home", () => ShowDesktopScreen(DesktopScreen.Home)),
            (DesktopScreen.AutoClip, "Auto Clip", () => ShowDesktopScreen(DesktopScreen.AutoClip)),
            (DesktopScreen.Edit, "Edit", () => ShowDesktopScreen(DesktopScreen.Edit)),
            (DesktopScreen.Captions, "Captions", () => ShowDesktopScreen(DesktopScreen.Captions)),
            (DesktopScreen.Export, "Export", () => ShowDesktopScreen(DesktopScreen.Export)),
            (null, "Calendar", OpenPostCalendar),
        ];
        foreach (var (screen, label, go) in items)
            stack.Children.Add(NavBtn(p, label, rail, screen != null && LayoutScreen == screen, go));
        stack.Children.Add(NavBtn(p, "Effects", rail, EffectsGalleryOpen, () => OpenEffectsGallery()));
        if (!rail)
        {
            stack.Children.Add(new TextBlock { Text = "Library", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text2), Margin = new Thickness(10, 16, 0, 6) });
            foreach (var m in ed.Media.Take(6))
            {
                var name = m.Name;
                stack.Children.Add(NavBtn(p, name, false, false, () => { ShowDesktopScreen(DesktopScreen.Edit); ShowSideView("Project"); }));
            }
        }
        col.Children.Add(stack);
        return col;
    }

    static string RailLabel(string label) => label switch
    {
        "Home" => "H",
        "Auto Clip" => "Clip",
        "Edit" => "Edit",
        "Captions" => "Cap",
        "Export" => "Exp",
        "Calendar" => "Cal",
        "Settings" => "Set",
        _ => label.Length <= 4 ? label : label[..3],
    };

    Button NavBtn(DesktopPalette p, string label, bool rail, bool on, Action go)
    {
        var btn = new Button
        {
            Height = 32, Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand,
            HorizontalContentAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            Padding = new Thickness(rail ? 0 : 10, 0, rail ? 0 : 10, 0),
            Background = on ? Brush(p.Gold, 0.14) : Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brush(on ? p.GoldText : p.Text),
            FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
            Content = new TextBlock { Text = rail ? RailLabel(label) : label, Foreground = Brush(on ? p.GoldText : p.Text), TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center }, FontSize = 13,
        };
        AutomationProperties.SetName(btn, label);
        btn.Click += (_, _) => go();
        return btn;
    }

    void ApplyEditArrangement()
    {
        RestoreEditorChrome(keepTimeline: true);
        if (DesktopLayout == DesktopLayoutKind.GuidedScript)
        {
            ShowSideView("Transcript", animate: false);
            SetInspector(false, animate: false);
            SideCol.Width = new GridLength(Math.Max(420, ActualWidth * 0.46));
            PanelRow.MinHeight = LayoutCompact ? 88 : 120;
            PanelRow.Height = new GridLength(LayoutCompact ? 100 : 140);
            if (LayoutCompact) SetSideBar(true, animate: false);
        }
        else if (DesktopLayout == DesktopLayoutKind.StudioPages)
        {
            ShowSideView("Project", animate: false);
            SetInspector(!LayoutCompact, animate: false);
            if (LayoutCompact) SetSideBar(false, animate: false);
            PanelRow.MinHeight = LayoutCompact ? 100 : 160;
            PanelRow.Height = new GridLength(LayoutCompact ? 140 : Math.Max(220, timelineBeforeLayout));
        }
        else
        {
            ShowSideView("Project", animate: false);
            SetInspector(!LayoutCompact, animate: false);
            if (LayoutCompact) SetSideBar(false, animate: false);
            PanelRow.MinHeight = LayoutCompact ? 100 : 160;
            PanelRow.Height = new GridLength(LayoutCompact ? 150 : 236);
        }
        UpdateLayout();
        FitColumns();
        if (DesktopLayout == DesktopLayoutKind.GuidedScript)
            SideCol.Width = new GridLength(Math.Max(420, ActualWidth * 0.46));
        ApplyEditFidelity();
        if (IsLoaded) FitPanelTools();
        FitTransport();
    }

    void RestoreEditorChrome(bool keepTimeline)
    {
        if (!keepTimeline)
        {
            PanelRow.MinHeight = 160;
            PanelRow.Height = new GridLength(Math.Max(160, timelineBeforeLayout));
        }
        if (scenesBar != null) scenesBar.Visibility = Visibility.Collapsed;
        if (EditorTools != null) EditorTools.Visibility = Visibility.Visible;
        if (TlBar != null) TlBar.Visibility = Visibility.Visible;
        HideScriptChrome();
        if (sideBeforeLayout) SetSideBar(true, animate: false);
        if (inspBeforeLayout) SetInspector(true, animate: false);
    }

    void ApplyMenuCompact()
    {
        if (MenuBar == null) return;
        foreach (var b in MenuBar.Children.OfType<Button>())
            b.Visibility = LayoutCompact ? Visibility.Collapsed : Visibility.Visible;
    }

    void ApplyLayoutPalette()
    {
        if (Application.Current == null) return;
        var theme = ThemeManager.Current.Name;
        bool brand = theme is "Black & Gold" or "Light Theme";
        if (!brand) return;
        var mode = ThemeManager.Current.Dark ? DesktopThemeMode.Dark : DesktopThemeMode.Light;
        if (theme == "Light Theme") mode = DesktopThemeMode.Light;
        var p = CurrentPalette(mode);
        var res = Application.Current.Resources;
        void Set(string key, string hex) { res["C." + key] = ParseColor(hex); res["B." + key] = Brush(hex); }
        Set("Win.Bg", p.Bg); Set("Fg", p.Text); Set("Fg.Dim", p.Text2);
        Set("Accent", p.Gold); Set("Accent.Fg", p.OnGold); Set("Accent2", p.GoldText);
        Set("TitleBar.Bg", p.Chrome); Set("TitleBar.Fg", p.Text);
        Set("Divider", p.Border); Set("Input.Bg", p.Raised); Set("Input.Border", p.Border);
        Set("Surf.Win", p.Bg); Set("Surf.Title", p.Chrome); Set("Surf.Side", p.Surface);
        Set("Surf.Editor", p.Bg); Set("Surf.Panel", p.Surface); Set("Surf.Insp", p.Surface);
        Set("Button.Bg", p.Raised); Set("Button.Fg", p.Text); Set("Button.Border", p.Border);
        Set("StatusBar.Bg", p.Chrome); Set("StatusBar.Fg", p.Text); Set("TitleBar.Bg", p.Chrome);
        Set("Surf.Status", p.Chrome); Set("StatusBar.Hover", ThemeManager.Current.Dark ? "#33FFFFFF" : "#1A1C170E");
        bool light = mode == DesktopThemeMode.Light;
        Set("Tl.Bg", light ? p.Surface : "#080808");
        Set("Tl.LaneV", light ? p.Raised : "#101820");
        Set("Tl.LaneA", light ? "#E7F2EA" : "#101810");
        Set("Tl.Ruler", light ? p.Chrome : "#101010");
        Set("Tl.Header", light ? p.Surface : "#0A0A0A");
        Set("Tl.RulerText", p.Text2); Set("Tl.HeaderText", p.Text);
        Set("Panel.Bg", p.Surface); Set("SideBar.Bg", p.Surface); Set("Editor.Bg", p.Bg);
        ApplyLayoutChrome();
    }

    DesktopPalette CurrentPalette(DesktopThemeMode? mode = null)
    {
        var m = mode ?? (ThemeManager.Current.Dark ? DesktopThemeMode.Dark : DesktopThemeMode.Light);
        if (ThemeManager.Current.Name == "Light Theme") m = DesktopThemeMode.Light;
        return DesktopTokens.PaletteOf(DesktopLayout, m);
    }

    UIElement BuildHomePage()
    {
        var p = CurrentPalette();
        return DesktopLayout switch
        {
            DesktopLayoutKind.StudioPages => HomeStudio(p),
            DesktopLayoutKind.ClipFirstDesk => HomeClip(p),
            _ => HomeGuided(p),
        };
    }

    UIElement HomeGuided(DesktopPalette p)
    {
        var col = new StackPanel { Width = LayoutCompact ? 560 : 700, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, LayoutCompact ? 8 : 18, 0, 0) };
        col.Children.Add(TitleText(p, "What are we making today?", LayoutCompact ? 24 : 30));
        col.Children.Add(DimText(p, "Drop in Sunday's sermon. V-Edit writes the transcript, then you edit it like a document.", 14));
        col.Children.Add(DropZone(p, LayoutCompact ? 110 : 150, "Drop a sermon video here"));
        var cards = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        cards.ColumnDefinitions.Add(new ColumnDefinition()); cards.ColumnDefinitions.Add(new ColumnDefinition()); cards.ColumnDefinitions.Add(new ColumnDefinition());
        cards.Children.Add(HomeCard(p, "Make Shorts from a sermon", "Recommended · about 4 steps", true, () => ShowDesktopScreen(DesktopScreen.AutoClip), 0));
        cards.Children.Add(HomeCard(p, "Edit the full sermon", "Trim, titles, music", false, () => ShowDesktopScreen(DesktopScreen.Edit), 1));
        cards.Children.Add(HomeCard(p, "Just add captions", "Six animated styles", false, () => ShowDesktopScreen(DesktopScreen.Captions), 2));
        col.Children.Add(cards);
        if (!LayoutCompact) col.Children.Add(RecentList(p));
        return Scroll(p, col);
    }

    UIElement HomeStudio(DesktopPalette p)
    {
        var grid = new Grid { Margin = new Thickness(1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LayoutCompact ? 200 : 280) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var start = new StackPanel { Margin = new Thickness(20) };
        start.Children.Add(TitleText(p, "Start", 20, display: false));
        start.Children.Add(LayoutBtn(p, "New project", true, NewSequence));
        start.Children.Add(LayoutBtn(p, "Import a sermon…", false, () => Import_Click(this, new RoutedEventArgs())));
        start.Children.Add(LayoutBtn(p, "Open project…", false, () => Open_Click(this, new RoutedEventArgs())));
        start.Children.Add(DimText(p, "Tip: drop a video anywhere on this page to start a project.", 11));
        var left = Pane(p, start);
        Grid.SetColumn(left, 0);
        var rightBody = new StackPanel { Margin = new Thickness(20) };
        rightBody.Children.Add(TitleText(p, "Recent projects", 15, display: false));
        rightBody.Children.Add(RecentGrid(p));
        rightBody.Children.Add(TitleText(p, "Start from a template", 15, display: false));
        rightBody.Children.Add(TemplateGrid(p));
        var right = Pane(p, rightBody);
        Grid.SetColumn(right, 1);
        grid.Children.Add(left); grid.Children.Add(right);
        grid.Background = Brush(p.Bg);
        return grid;
    }

    UIElement HomeClip(DesktopPalette p)
    {
        var root = new DockPanel { Margin = new Thickness(8), Background = Brush(p.Bg) };
        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        top.ColumnDefinitions.Add(new ColumnDefinition());
        if (!LayoutCompact) top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        var hero = new StackPanel { Margin = new Thickness(20) };
        hero.Children.Add(TitleText(p, "Turn Sunday's sermon into Shorts", LayoutCompact ? 20 : 28, display: false));
        hero.Children.Add(DimText(p, "Drop a video. V-Edit finds the best moments, captions them and ranks them by score.", 13));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        actions.Children.Add(LayoutBtn(p, "Find clips", true, () => ShowDesktopScreen(DesktopScreen.AutoClip)));
        actions.Children.Add(LayoutBtn(p, "Edit a full video", false, () => ShowDesktopScreen(DesktopScreen.Edit)));
        hero.Children.Add(actions);
        var heroPane = Pane(p, hero);
        top.Children.Add(heroPane);
        if (!LayoutCompact)
        {
            var week = Pane(p, DimText(p, "This week · posting calendar", 13));
            Grid.SetColumn(week, 1);
            week.Margin = new Thickness(8, 0, 0, 0);
            top.Children.Add(week);
        }
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(Pane(p, RecentGrid(p)));
        return root;
    }

    UIElement BuildAutoClipPage()
    {
        var p = CurrentPalette();
        return BuildAutoClipGallery(p);
    }

    UIElement BuildCaptionsPage()
    {
        var p = CurrentPalette();
        ShowSideView("Captions", animate: false);
        var root = new DockPanel { Margin = new Thickness(DesktopTokens.PagePadOf(DesktopLayout)), Background = Brush(p.Bg) };
        if (DesktopLayout != DesktopLayoutKind.GuidedScript && !LayoutCompact)
        {
            var words = WordStrip(p);
            DockPanel.SetDock(words, Dock.Bottom);
            root.Children.Add(words);
        }
        var grid = new Grid();
        if (DesktopLayout == DesktopLayoutKind.GuidedScript)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LayoutCompact ? 170 : 240) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (!LayoutCompact) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            grid.Children.Add(Pane(p, CaptionLooks(p, "Pick a look")));
            var mid = Pane(p, PreviewHint(p, "Preview · 9:16")); Grid.SetColumn(mid, 1); mid.Margin = new Thickness(16, 0, 0, 0); grid.Children.Add(mid);
            if (!LayoutCompact)
            {
                var right = Pane(p, CaptionAdjust(p)); Grid.SetColumn(right, 2); right.Margin = new Thickness(16, 0, 0, 0); grid.Children.Add(right);
            }
        }
        else
        {
            if (DesktopLayout == DesktopLayoutKind.StudioPages)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LayoutCompact ? 180 : 330) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (!LayoutCompact) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            int previewCol = 0;
            if (DesktopLayout == DesktopLayoutKind.StudioPages)
            {
                grid.Children.Add(Pane(p, CaptionTranscript(p)));
                previewCol = 1;
            }
            var preview = Pane(p, PreviewHint(p, "Preview · 9:16"));
            Grid.SetColumn(preview, previewCol);
            grid.Children.Add(preview);
            if (!LayoutCompact)
            {
                var style = CaptionLooks(p, "Caption style");
                style.Children.Add(CaptionRows(p));
                style.Children.Add(LayoutBtn(p, "Generate captions", true, () => ShowSideView("Captions")));
                var right = Pane(p, style);
                Grid.SetColumn(right, grid.ColumnDefinitions.Count - 1);
                grid.Children.Add(right);
            }
        }
        root.Children.Add(grid);
        return root;
    }

    StackPanel CaptionLooks(DesktopPalette p, string title)
    {
        var looks = new StackPanel { Margin = new Thickness(10) };
        looks.Children.Add(TitleText(p, title, 13, display: false));
        int i = 0;
        foreach (var preset in ViralCaptions.Presets)
        {
            bool on = i == 0;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var sample = new Border
            {
                Width = 84, Height = 44, Background = Brushes.Black,
                Child = new TextBlock { Text = "BE STILL", Foreground = Brush(on ? p.Gold : "#FFFFFF"), FontWeight = FontWeights.Bold, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            DockPanel.SetDock(sample, Dock.Left);
            row.Children.Add(sample);
            row.Children.Add(new TextBlock { Text = preset.Name, Foreground = Brush(p.Text), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            looks.Children.Add(new Border
            {
                Child = row, CornerRadius = new CornerRadius(DesktopTokens.RadiiOf(DesktopLayout).Card),
                BorderBrush = Brush(on ? p.Gold : p.Border), BorderThickness = new Thickness(on ? 2 : 1), Background = Brush(p.Surface),
            });
            i++;
        }
        return looks;
    }

    StackPanel CaptionAdjust(DesktopPalette p)
    {
        var adj = new StackPanel { Margin = new Thickness(14) };
        adj.Children.Add(TitleText(p, "Adjust", 13, display: false));
        adj.Children.Add(DimText(p, "Text size", 12));
        adj.Children.Add(new Border { Height = 4, Background = Brush(p.Border), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 12), Child = new Border { Width = 140, Height = 4, Background = Brush(p.Gold), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) } });
        adj.Children.Add(DimText(p, "Position", 12));
        var pos = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        pos.Children.Add(Chip(p, "Top", false)); pos.Children.Add(Chip(p, "Middle", false)); pos.Children.Add(Chip(p, "Bottom", true));
        adj.Children.Add(pos);
        adj.Children.Add(DimText(p, "Highlight color", 12));
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var hex in new[] { "#FFD25A", "#FFFFFF", "#FF6FB5", "#7FD1FF" })
            colors.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Brush(hex), BorderBrush = Brush(hex == "#FFD25A" ? p.Text : p.Border), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 8, 0) });
        adj.Children.Add(colors);
        adj.Children.Add(DimText(p, "Words on screen", 12));
        var words = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var n in new[] { "1", "2", "3", "4" }) words.Children.Add(Chip(p, n, n == "3"));
        adj.Children.Add(words);
        adj.Children.Add(DimText(p, "Remove filler words", 12));
        adj.Children.Add(LayoutBtn(p, "Generate captions", true, () => ShowSideView("Captions")));
        adj.Children.Add(LayoutBtn(p, "Clean up speech", false, OpenSpeechCleanup));
        return adj;
    }

    StackPanel CaptionTranscript(DesktopPalette p)
    {
        var col = new StackPanel { Margin = new Thickness(10) };
        col.Children.Add(TitleText(p, "Transcript", 13, display: false));
        foreach (var line in new[] { "12:31  When the storm doesn't stop, um, you start to wonder…", "12:44  But Mark tells us Jesus was right there.", "12:52  Peace isn't the absence of wind.", "13:05  Quiet! Be still!" })
            col.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Foreground = Brush(p.Text), FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
        return col;
    }

    StackPanel ExportRows(DesktopPalette p, bool clipFirst)
    {
        var rows = clipFirst
            ? new[] { ("Captions", "Burn in · Karaoke gold"), ("Audio", "Clean up speech · −14 LUFS"), ("Save to", "Videos › V-Edit") }
            : new[] { ("Format", "H.264 MP4"), ("Resolution", "1080 × 1920"), ("Frame rate", "29.97 fps"), ("Bitrate", "12 Mbps VBR"), ("Audio", "AAC 320 kbps · −14 LUFS"), ("Captions", "Burn in · Karaoke gold"), ("Range", "6 selected Shorts"), ("Save to", "Videos › V-Edit") };
        var col = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
        foreach (var (k, v) in rows)
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            row.Children.Add(new TextBlock { Text = k, Width = 120, Foreground = Brush(p.Text2), FontSize = 12 });
            row.Children.Add(new TextBlock { Text = v, Foreground = Brush(p.Text), FontSize = 12 });
            col.Children.Add(row);
        }
        return col;
    }

    StackPanel CaptionRows(DesktopPalette p)
    {
        var col = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        foreach (var (k, v) in new[] { ("Font", "VEdit Sans Bold"), ("Size", "64 px"), ("Position", "Lower third"), ("Words per line", "3"), ("Highlight", "#FFD25A") })
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new TextBlock { Text = k, Width = 110, Foreground = Brush(p.Text2), FontSize = 12 });
            row.Children.Add(new TextBlock { Text = v, Foreground = Brush(p.Text), FontSize = 12 });
            col.Children.Add(row);
        }
        return col;
    }

    Border WordStrip(DesktopPalette p)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
        string[] words = ["When", "the", "storm", "doesn't", "stop", "you", "start", "to", "wonder"];
        for (int i = 0; i < words.Length; i++)
        {
            bool on = i == 2;
            row.Children.Add(new Border
            {
                Background = Brush(on ? p.Gold : p.Raised), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(8, 4, 8, 4),
                Child = new TextBlock { Text = words[i], Foreground = Brush(on ? p.OnGold : p.Text), FontSize = 12 },
            });
        }
        var pane = Pane(p, row);
        pane.Margin = new Thickness(0, 8, 0, 0);
        AutomationProperties.SetName(pane, "Caption words");
        return pane;
    }

    UIElement BuildCalendarPage()
    {
        var p = CurrentPalette();
        var now = DateTime.Now;
        var col = new StackPanel { Margin = new Thickness(20), Width = LayoutCompact ? 640 : 860, HorizontalAlignment = HorizontalAlignment.Center };
        col.Children.Add(TitleText(p, now.ToString("MMMM yyyy"), 22));
        col.Children.Add(DimText(p, "YouTube and Facebook can schedule. Other platforms post when they upload.", 13));
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 12) };
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition());
        int n = 0;
        foreach (var day in PostCalendar.MonthCells(now.Year, now.Month))
        {
            var cell = new Border
            {
                Margin = new Thickness(3),
                Padding = new Thickness(8),
                MinHeight = 52,
                Background = Brush(p.Surface),
                BorderBrush = Brush(day.Date == now.Date ? p.Gold : p.Border),
                BorderThickness = new Thickness(day.Date == now.Date ? 2 : 1),
                CornerRadius = new CornerRadius(8),
                Child = new TextBlock { Text = day.Day.ToString(), Foreground = Brush(day.Month == now.Month ? p.Text : p.Text2), FontSize = 12 },
            };
            Grid.SetColumn(cell, n % 7);
            Grid.SetRow(cell, n / 7);
            grid.Children.Add(cell);
            n++;
        }
        col.Children.Add(grid);
        col.Children.Add(LayoutBtn(p, "Open posting calendar", true, OpenPostCalendar));
        return Scroll(p, col);
    }

    UIElement BuildExportPage()
    {
        var p = CurrentPalette();
        if (DesktopLayout == DesktopLayoutKind.GuidedScript)
        {
            var col = new StackPanel { Width = LayoutCompact ? 600 : 760, HorizontalAlignment = HorizontalAlignment.Center };
            col.Children.Add(TitleText(p, "Where is this going?", LayoutCompact ? 22 : 28));
            var dest = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            dest.ColumnDefinitions.Add(new ColumnDefinition()); dest.ColumnDefinitions.Add(new ColumnDefinition());
            dest.RowDefinitions.Add(new RowDefinition()); dest.RowDefinitions.Add(new RowDefinition());
            dest.Children.Add(DestCard(p, "YouTube video", "16:9 · 1080p", false, 0, 0));
            dest.Children.Add(DestCard(p, "Shorts, Reels, TikTok", "9:16 · 1080 × 1920", true, 1, 0));
            dest.Children.Add(DestCard(p, "Square post", "1:1 · 1080 × 1080", false, 0, 1));
            dest.Children.Add(DestCard(p, "Audio only", "Podcast MP3", false, 1, 1));
            col.Children.Add(dest);
            var bar = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var export = LayoutBtn(p, "Export Shorts", true, () => Export_Click(this, new RoutedEventArgs()));
            DockPanel.SetDock(export, Dock.Right);
            bar.Children.Add(export);
            bar.Children.Add(DimText(p, "Saves to Videos › V-Edit. Queue and publish stay available.", 13));
            col.Children.Add(Pane(p, bar));
            if (!LayoutCompact)
            {
                var queue = new StackPanel { Margin = new Thickness(10) };
                queue.Children.Add(TitleText(p, "Exporting", 13, display: false));
                foreach (var (name, pct, state) in new[] { ("When the storm doesn't stop · 9:16", 100, "Done"), ("Peace isn't the absence of wind · 9:16", 64, "64% · about 1 min left"), ("Grace in the Storm · full 16:9", 0, "Waiting") })
                {
                    queue.Children.Add(new TextBlock { Text = name, Foreground = Brush(p.Text), FontSize = 12 });
                    queue.Children.Add(new Border { Height = 4, Background = Brush(p.Border), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 2), Child = new Border { Width = Math.Max(8, pct * 4), Height = 4, Background = Brush(pct == 100 ? p.Success : p.Gold), HorizontalAlignment = HorizontalAlignment.Left } });
                    queue.Children.Add(new TextBlock { Text = state, Foreground = Brush(p.Text2), FontSize = 11, Margin = new Thickness(0, 0, 0, 8) });
                }
                queue.Children.Add(LayoutBtn(p, "Open export queue", false, () => ShowSideView("Queue")));
                queue.Children.Add(LayoutBtn(p, "Posting calendar", false, OpenPostCalendar));
                col.Children.Add(Pane(p, queue));
            }
            col.Children.Add(FeatureLinks(p));
            return Scroll(p, col);
        }

        var grid = new Grid { Margin = new Thickness(8), Background = Brush(p.Bg) };
        if (DesktopLayout == DesktopLayoutKind.StudioPages)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        if (!LayoutCompact) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        if (DesktopLayout == DesktopLayoutKind.StudioPages)
        {
            var presets = new StackPanel { Margin = new Thickness(6) };
            presets.Children.Add(TitleText(p, "Presets", 13, display: false));
            foreach (var n in new[] { "YouTube 1080p", "Shorts and Reels 9:16", "Square 1:1", "Podcast audio", "ProRes master", "Custom…" })
            {
                bool on = n.Contains("Shorts");
                presets.Children.Add(new Border
                {
                    Background = Brush(on ? p.Gold : p.Surface, on ? 0.14 : 1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 2),
                    Child = new TextBlock { Text = n, Foreground = Brush(on ? p.GoldText : p.Text), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 12 },
                });
            }
            grid.Children.Add(Pane(p, presets));
        }
        var settings = new StackPanel { Margin = new Thickness(12) };
        if (DesktopLayout == DesktopLayoutKind.ClipFirstDesk)
        {
            settings.Children.Add(TitleText(p, "Destinations", 15, display: false));
            var dest = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            dest.ColumnDefinitions.Add(new ColumnDefinition()); dest.ColumnDefinitions.Add(new ColumnDefinition());
            dest.RowDefinitions.Add(new RowDefinition()); dest.RowDefinitions.Add(new RowDefinition());
            dest.Children.Add(DestCard(p, "Shorts and Reels", "9:16 · 1080 × 1920 · 3 clips", true, 0, 0));
            dest.Children.Add(DestCard(p, "YouTube", "16:9 · 1080p · full sermon", true, 1, 0));
            dest.Children.Add(DestCard(p, "Square post", "1:1", false, 0, 1));
            dest.Children.Add(DestCard(p, "Podcast audio", "MP3 · −16 LUFS", false, 1, 1));
            settings.Children.Add(dest);
            settings.Children.Add(ExportRows(p, clipFirst: true));
        }
        else
        {
            settings.Children.Add(TitleText(p, "Export settings", 15, display: false));
            settings.Children.Add(ExportRows(p, clipFirst: false));
        }
        settings.Children.Add(LayoutBtn(p, "Export now", true, () => Export_Click(this, new RoutedEventArgs())));
        settings.Children.Add(LayoutBtn(p, "Add to queue", false, () => ShowSideView("Queue")));
        settings.Children.Add(LayoutBtn(p, "Publish…", false, () => OpenPublish(null)));
        var mid = Pane(p, settings);
        Grid.SetColumn(mid, DesktopLayout == DesktopLayoutKind.StudioPages ? 1 : 0);
        grid.Children.Add(mid);
        if (!LayoutCompact)
        {
            var q = new StackPanel { Margin = new Thickness(10) };
            q.Children.Add(TitleText(p, DesktopLayout == DesktopLayoutKind.ClipFirstDesk ? "Queue · 3" : "Queue · 3", 13, display: false));
            foreach (var (name, pct, state) in new[] { ("When the storm doesn't stop · 9:16", 100, "Done"), ("Peace isn't the absence of wind · 9:16", 64, "64% · about 1 min left"), ("Grace in the Storm · full 16:9", 0, "Waiting") })
            {
                q.Children.Add(new TextBlock { Text = name, Foreground = Brush(p.Text), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
                q.Children.Add(new Border { Height = 4, Background = Brush(p.Border), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 2), Child = new Border { Width = Math.Max(4, pct * 2.4), Height = 4, Background = Brush(pct == 100 ? p.Success : p.Gold), HorizontalAlignment = HorizontalAlignment.Left } });
                q.Children.Add(new TextBlock { Text = state, Foreground = Brush(p.Text2), FontSize = 11, Margin = new Thickness(0, 0, 0, 10) });
            }
            q.Children.Add(LayoutBtn(p, "Show queue", false, () => ShowSideView("Queue")));
            q.Children.Add(LayoutBtn(p, "Schedule a post", false, OpenPostCalendar));
            if (DesktopLayout == DesktopLayoutKind.ClipFirstDesk)
                q.Children.Add(DimText(p, "Post \"When the storm doesn't stop\" on Sun Jan 3, 9:00 AM ET", 12));
            var right = Pane(p, q); Grid.SetColumn(right, grid.ColumnDefinitions.Count - 1); grid.Children.Add(right);
        }
        return grid;
    }

    UIElement FeatureLinks(DesktopPalette p)
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        wrap.Children.Add(LayoutBtn(p, "Effects", false, () => OpenEffectsGallery()));
        wrap.Children.Add(LayoutBtn(p, "Auto reframe", false, () => { ShowDesktopScreen(DesktopScreen.Edit); SetTask("Auto reframe is on the Program monitor.", 2000); }));
        wrap.Children.Add(LayoutBtn(p, "Updates", false, () => _ = UpdateCheck.CheckFromMenuAsync(this)));
        wrap.Children.Add(LayoutBtn(p, "Settings", false, () => ShowSideView("Settings")));
        return wrap;
    }

    internal void BuildLayoutSettings()
    {
        if (SettingsView?.Children.OfType<ScrollViewer>().FirstOrDefault()?.Content is not StackPanel stack) return;
        var existing = stack.Children.OfType<FrameworkElement>().FirstOrDefault(e => Equals(e.Tag, "layout-cards"));
        if (existing != null) stack.Children.Remove(existing);
        var box = new StackPanel { Tag = "layout-cards", Margin = new Thickness(0, 0, 0, 12) };
        box.Children.Add(new TextBlock { Text = "Layout", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
        var hint = new TextBlock { Text = "Guided Script is the default. Studio Pages and Clip First Desk stay free. Change this anytime.", TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        box.Children.Add(hint);
        foreach (DesktopLayoutKind kind in new[] { DesktopLayoutKind.GuidedScript, DesktopLayoutKind.StudioPages, DesktopLayoutKind.ClipFirstDesk })
        {
            var pick = kind;
            var btn = new Button
            {
                Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10, 8, 10, 8),
                HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand,
                Content = DesktopTokens.LayoutLetter(kind) + " · " + DesktopTokens.LayoutName(kind) + (kind == DesktopTokens.DefaultLayout ? "  · Recommended" : "") + "\n" + DesktopTokens.LayoutPitch(kind),
            };
            if (kind == DesktopLayout) { btn.SetResourceReference(Control.BorderBrushProperty, "B.Accent"); btn.BorderThickness = new Thickness(2); }
            AutomationProperties.SetName(btn, "Layout " + DesktopTokens.LayoutName(kind));
            btn.Click += (_, _) => SetDesktopLayout(pick);
            box.Children.Add(btn);
        }
        int at = 0;
        for (int i = 0; i < stack.Children.Count; i++)
            if (stack.Children[i] is TextBlock tb && tb.Text == "Color Theme") { at = i; break; }
        stack.Children.Insert(at, box);
    }

    internal void ShowLayoutPicker(Action? then = null)
    {
        if (layoutPicker != null) { RootGrid.Children.Remove(layoutPicker); layoutPicker = null; }
        var p = CurrentPalette();
        var card = new Border
        {
            Width = 860, Padding = new Thickness(28), CornerRadius = new CornerRadius(16),
            Background = Brush(p.Surface), BorderBrush = Brush(p.Border), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var stack = new StackPanel();
        stack.Children.Add(TitleText(p, "Choose your layout", 22));
        stack.Children.Add(DimText(p, "This is the first step. Guided Script is recommended. You can switch later in Settings. Every layout is free.", 13));
        var row = new Grid { Margin = new Thickness(0, 16, 0, 16) };
        row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition());
        DesktopLayoutKind chosen = DesktopLayout;
        var cards = new List<Border>();
        void Paint()
        {
            for (int i = 0; i < cards.Count; i++)
            {
                var kind = (DesktopLayoutKind)i;
                // cards stored in Studio, Guided, Clip order matching enum
                bool on = kind == chosen;
                cards[i].BorderBrush = Brush(on ? p.Gold : p.Border);
                cards[i].BorderThickness = new Thickness(on ? 2 : 1);
            }
        }
        foreach (DesktopLayoutKind kind in Enum.GetValues<DesktopLayoutKind>())
        {
            var pick = kind;
            var preview = LayoutPreview(p, kind);
            var body = new StackPanel { Margin = new Thickness(10) };
            body.Children.Add(preview);
            body.Children.Add(new TextBlock { Text = DesktopTokens.LayoutLetter(kind) + " · " + DesktopTokens.LayoutName(kind), FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), Margin = new Thickness(0, 8, 0, 2) });
            if (kind == DesktopTokens.DefaultLayout)
                body.Children.Add(new TextBlock { Text = "Recommended", Foreground = Brush(p.GoldText), FontSize = 11, FontWeight = FontWeights.SemiBold });
            body.Children.Add(new TextBlock { Text = DesktopTokens.LayoutPitch(kind), TextWrapping = TextWrapping.Wrap, Foreground = Brush(p.Text2), FontSize = 11.5 });
            var border = new Border { Child = body, Margin = new Thickness(6), CornerRadius = new CornerRadius(14), Background = Brush(p.Raised), Cursor = Cursors.Hand, MinHeight = 230 };
            AutomationProperties.SetName(border, "Choose " + DesktopTokens.LayoutName(kind));
            border.MouseLeftButtonUp += (_, _) => { chosen = pick; SetDesktopLayout(pick); Paint(); };
            cards.Add(border);
            Grid.SetColumn(border, (int)kind);
            row.Children.Add(border);
        }
        Paint();
        stack.Children.Add(row);
        var nav = new DockPanel();
        var skip = LayoutBtn(p, "Skip", false, () => { CloseLayoutPicker(); then?.Invoke(); });
        var next = LayoutBtn(p, "Continue", true, () => { SetDesktopLayout(chosen); CloseLayoutPicker(); then?.Invoke(); });
        DockPanel.SetDock(next, Dock.Right);
        nav.Children.Add(next); nav.Children.Add(skip);
        stack.Children.Add(nav);
        card.Child = stack;
        layoutPicker = new Border { Background = new SolidColorBrush(Color.FromArgb(180, 8, 8, 8)), Child = card };
        Grid.SetRowSpan(layoutPicker, 99);
        Panel.SetZIndex(layoutPicker, 30000);
        RootGrid.Children.Add(layoutPicker);
        AutomationProperties.SetName(layoutPicker, "Choose your layout");
        layoutPicker.Focus();
    }

    internal void CloseLayoutPicker()
    {
        if (layoutPicker == null) return;
        RootGrid.Children.Remove(layoutPicker);
        layoutPicker = null;
    }

    internal bool HandleLayoutKey(Key key, ModifierKeys mods)
    {
        if (layoutPicker is { IsVisible: true })
        {
            if (key == Key.Escape) { CloseLayoutPicker(); return true; }
            if (key == Key.Enter) { CloseLayoutPicker(); return true; }
        }
        if (mods == ModifierKeys.Control && key is >= Key.D1 and <= Key.D6)
        {
            int n = key - Key.D1;
            if (DesktopLayout == DesktopLayoutKind.ClipFirstDesk)
            {
                if (n == 5) { OpenPostCalendar(); return true; }
                if (n <= 4) { ShowDesktopScreen(DesktopTokens.ScreenOfPage(n)); return true; }
            }
            else if (n <= 4)
            {
                ShowDesktopScreen(DesktopLayout == DesktopLayoutKind.GuidedScript ? DesktopTokens.ScreenOfStep(n) : DesktopTokens.ScreenOfPage(n));
                return true;
            }
        }
        if (DesktopLayout == DesktopLayoutKind.GuidedScript && mods == ModifierKeys.Control && key == Key.Enter)
        {
            ShowDesktopScreen(DesktopTokens.ScreenOfStep(Math.Min(4, DesktopTokens.StepOf(LayoutScreen) + 1)));
            return true;
        }
        if (DesktopLayout == DesktopLayoutKind.ClipFirstDesk && mods == ModifierKeys.Control && key == Key.B)
        {
            LayoutCompact = !LayoutCompact;
            ApplyLayoutChrome();
            return true;
        }
        return false;
    }

    internal void LayoutShotAll(string dir)
    {
        Directory.CreateDirectory(dir);
        layoutShotMode = true;
        Width = 1280; Height = 800;
        foreach (var theme in new[] { "Black & Gold", "Light Theme" })
        foreach (DesktopLayoutKind kind in Enum.GetValues<DesktopLayoutKind>())
        foreach (DesktopScreen screen in Enum.GetValues<DesktopScreen>())
        {
            string name = $"{DesktopTokens.LayoutLetter(kind)}-{screen}-{theme.Replace(" ", "").Replace("&", "")}.png";
            LayoutShot(System.IO.Path.Combine(dir, name), kind, screen, theme);
        }
        SetDesktopLayout(DesktopLayoutKind.GuidedScript, persist: false);
        ShowDesktopScreen(DesktopScreen.Home, animate: false);
        ShowLayoutPicker();
        UpdateLayout();
        ShotWindow(this, System.IO.Path.Combine(dir, "tutorial-layout-picker.png"));
        CloseLayoutPicker();
        Close();
        Application.Current?.Shutdown();
    }

    internal void LayoutShot(string path, DesktopLayoutKind kind, DesktopScreen screen, string theme)
    {
        layoutShotMode = true;
        ThemeManager.Apply(theme);
        SetDesktopLayout(kind, persist: false);
        ShowDesktopScreen(screen, animate: false);
        Width = 1280; Height = 800;
        UpdateLayout();
        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        ShotWindow(this, path);
    }

    static void ShotWindow(Window win, string path)
    {
        win.UpdateLayout();
        int w = Math.Max(1, (int)Math.Ceiling(win.ActualWidth));
        int h = Math.Max(1, (int)Math.Ceiling(win.ActualHeight));
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(win);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    void PulseLayoutPage()
    {
        if (layoutPage == null || ReduceMotion()) return;
        var fade = new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(DesktopLayout == DesktopLayoutKind.GuidedScript ? 240 : 150));
        layoutPage.BeginAnimation(OpacityProperty, fade);
    }

    static bool ReduceMotion() => !SystemParameters.ClientAreaAnimation;

    string ProjectTitleLine() => (string.IsNullOrWhiteSpace(Title) ? "V-Edit" : Title) + " · " + StatusSeqText.Text;

    // ----- small visual helpers -----
    static SolidColorBrush Brush(string hex, double opacity = 1)
    {
        var c = ParseColor(hex);
        var b = new SolidColorBrush(c) { Opacity = opacity };
        b.Freeze();
        return b;
    }
    static Color ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromRgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
    }

    Button LayoutBtn(DesktopPalette p, string label, bool primary, Action click)
    {
        var btn = new Button
        {
            Content = label, Height = 28, MinHeight = DesktopTokens.MinHitOf(DesktopLayout) > 28 ? 32 : 28,
            Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(4, 0, 0, 0),
            FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand,
            Background = Brush(primary ? p.Gold : p.Raised), Foreground = Brush(primary ? p.OnGold : p.Text),
            BorderBrush = Brush(primary ? p.Gold : p.Border), BorderThickness = new Thickness(1),
        };
        btn.Click += (_, _) => click();
        AutomationProperties.SetName(btn, label);
        return btn;
    }

    Border Chip(DesktopPalette p, string label, bool on) => new()
    {
        Child = new TextBlock { Text = label, FontSize = 11.5, Foreground = Brush(on ? p.GoldText : p.Text), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(10, 4, 10, 4) },
        CornerRadius = new CornerRadius(999), BorderBrush = Brush(on ? p.Gold : p.Border), BorderThickness = new Thickness(1),
        Background = Brush(on ? p.Gold : p.Surface, on ? 0.14 : 1), Margin = new Thickness(0, 0, 6, 6),
    };

    Border Pane(DesktopPalette p, UIElement child) => new()
    {
        Child = child, Background = Brush(p.Surface), BorderBrush = Brush(p.Border),
        BorderThickness = new Thickness(DesktopLayout == DesktopLayoutKind.StudioPages ? 0 : 1),
        CornerRadius = new CornerRadius(DesktopTokens.RadiiOf(DesktopLayout).Panel), Margin = new Thickness(1),
    };

    TextBlock TitleText(DesktopPalette p, string text, double size, bool display = true) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text),
        FontFamily = display && DesktopLayout == DesktopLayoutKind.GuidedScript ? new FontFamily("pack://application:,,,/Assets/Fonts/VEditDisplay-SemiBold.ttf#V-Edit Display") : new FontFamily(DesktopTokens.FontOf(DesktopLayout)),
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
    };

    TextBlock DimText(DesktopPalette p, string text, double size) => new()
    {
        Text = text, FontSize = size, Foreground = Brush(p.Text2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
    };

    Border DropZone(DesktopPalette p, double h, string line)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = line, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = "or choose a file…  Ctrl+I", FontSize = 11.5, Foreground = Brush(p.Text2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        var drop = new Border
        {
            Height = h, BorderBrush = Brush(p.Gold), BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(DesktopTokens.RadiiOf(DesktopLayout).Card),
            Background = Brush(p.Gold, 0.05), Child = stack, Cursor = Cursors.Hand, Margin = new Thickness(0, 8, 0, 8),
        };
        AutomationProperties.SetName(drop, line);
        drop.MouseLeftButtonUp += (_, _) => Import_Click(this, new RoutedEventArgs());
        drop.AllowDrop = true;
        drop.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        drop.Drop += (_, e) =>
        {
            Bin_Drop(this, e);
            e.Handled = true;
        };
        return drop;
    }

    Border HomeCard(DesktopPalette p, string title, string sub, bool rec, Action click, int col)
    {
        var stack = new StackPanel { Margin = new Thickness(14) };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = Brush(p.Text2), Margin = new Thickness(0, 2, 0, 0) });
        var card = new Border
        {
            Child = stack, Margin = new Thickness(6), CornerRadius = new CornerRadius(14),
            Background = Brush(p.Surface), BorderBrush = Brush(rec ? p.Gold : p.Border), BorderThickness = new Thickness(rec ? 2 : 1),
            Cursor = Cursors.Hand, MinHeight = 88,
        };
        card.MouseLeftButtonUp += (_, _) => click();
        AutomationProperties.SetName(card, title);
        Grid.SetColumn(card, col);
        return card;
    }

    UIElement RecentList(DesktopPalette p)
    {
        var stack = new StackPanel();
        var items = ed.Media.Take(3).ToList();
        if (items.Count == 0)
            stack.Children.Add(DimText(p, "Recent projects appear here after you import a sermon.", 12));
        foreach (var m in items)
        {
            var row = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
            row.Children.Add(new TextBlock { Text = m.Name, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text) });
            var hit = new Border { Child = row, Cursor = Cursors.Hand, BorderBrush = Brush(p.Border), BorderThickness = new Thickness(0, 1, 0, 0) };
            hit.MouseLeftButtonUp += (_, _) => ShowDesktopScreen(DesktopScreen.Edit);
            stack.Children.Add(hit);
        }
        return Pane(p, stack);
    }

    UIElement RecentGrid(DesktopPalette p)
    {
        var grid = new Grid { Margin = new Thickness(8) };
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        var items = ed.Media.Take(4).ToList();
        if (items.Count == 0)
            return DimText(p, "No recent projects yet. Import a sermon to start.", 12);
        for (int i = 0; i < items.Count; i++)
        {
            var m = items[i];
            var card = new StackPanel { Margin = new Thickness(6) };
            card.Children.Add(new Border { Height = 72, Background = Brush(p.Raised), CornerRadius = new CornerRadius(DesktopTokens.RadiiOf(DesktopLayout).Card) });
            card.Children.Add(new TextBlock { Text = m.Name, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text), Margin = new Thickness(0, 6, 0, 0) });
            var hit = new Border { Child = card, Cursor = Cursors.Hand };
            hit.MouseLeftButtonUp += (_, _) => ShowDesktopScreen(DesktopScreen.Edit);
            Grid.SetColumn(hit, i);
            grid.Children.Add(hit);
        }
        return grid;
    }

    UIElement TemplateGrid(DesktopPalette p)
    {
        var grid = new Grid();
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        (string A, string B, Action Go)[] t =
        [
            ("Sermon to Shorts", "Auto Clip, captions, 9:16", () => ShowDesktopScreen(DesktopScreen.AutoClip)),
            ("Weekly recap", "16:9, music bed, titles", () => ShowDesktopScreen(DesktopScreen.Edit)),
            ("Event invite", "30 s, square or 9:16", () => ShowDesktopScreen(DesktopScreen.Edit)),
            ("Testimony", "Interview, lower thirds", () => ShowDesktopScreen(DesktopScreen.Captions)),
        ];
        for (int i = 0; i < t.Length; i++)
        {
            var item = t[i];
            var card = HomeCard(p, item.A, item.B, false, item.Go, i);
            grid.Children.Add(card);
        }
        return grid;
    }

    Border DestCard(DesktopPalette p, string title, string sub, bool on, int col, int row)
    {
        var stack = new StackPanel { Margin = new Thickness(14) };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush(p.Text) });
        stack.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = Brush(p.Text2) });
        var card = new Border
        {
            Child = stack, Margin = new Thickness(6), CornerRadius = new CornerRadius(14),
            Background = Brush(p.Surface), BorderBrush = Brush(on ? p.Gold : p.Border), BorderThickness = new Thickness(on ? 2 : 1),
            Cursor = Cursors.Hand, MinHeight = 64,
        };
        card.MouseLeftButtonUp += (_, _) => Export_Click(this, new RoutedEventArgs());
        Grid.SetColumn(card, col); Grid.SetRow(card, row);
        AutomationProperties.SetName(card, title);
        return card;
    }

    UIElement PreviewHint(DesktopPalette p, string label)
    {
        var box = new Grid { Background = Brushes.Black, MinHeight = 220 };
        box.Children.Add(new TextBlock { Text = label, Foreground = Brush("#D9D2C0"), Margin = new Thickness(10, 8, 0, 0), FontSize = 10 });
        box.Children.Add(new TextBlock { Text = "BE STILL", Foreground = Brush(p.GoldText), FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 28) });
        return box;
    }

    UIElement Segmented(DesktopPalette p, string[] opts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < opts.Length; i++)
        {
            int idx = i;
            var btn = LayoutBtn(p, opts[i], false, () =>
            {
                if (LayoutScreen == DesktopScreen.Edit && opts[idx] == "Transcript") ShowSideView("Transcript");
                if (LayoutScreen == DesktopScreen.Edit && opts[idx] == "Source") ShowSideView("Source");
                if (LayoutScreen == DesktopScreen.Export && opts[idx] == "Schedule") OpenPostCalendar();
            });
            row.Children.Add(btn);
        }
        return row;
    }

    ScrollViewer Scroll(DesktopPalette p, UIElement child) => new()
    {
        Content = child, Background = Brush(p.Bg), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(DesktopTokens.PagePadOf(DesktopLayout)),
    };
}
