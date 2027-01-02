using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CutPro;

namespace CutPro.Desktop;

public partial class MainWindow : Window
{
    readonly DesktopShell shell = new();
    readonly DesktopSettings settings;
    readonly bool macChrome;
    readonly bool screenshotMode;
    readonly DesktopOpenQueue openQueue = new();
    readonly bool openCheck;
    readonly bool homeCheck;
    readonly string? openCheckResult;
    readonly string? openCheckShot;
    bool windowReady;
    bool sidebarCollapsed;
    readonly EditSession edit;
    readonly PlaybackEngine playback;
    DesktopMediaInfo? imported;
    bool probing;
    bool sampleMode;
    int importGen;
    Task? importTask;
    bool downloadingModel;
    double downloadProgress;
    string? modelSizeLabel;
    IReadOnlyList<AutoClipCandidate> foundClips = [];
    IReadOnlyList<CaptionCue> captionCues = [];
    IReadOnlyList<CleanupCut> cleanupCuts = [];
    string featureNote = "";
    string updateNote = "";
    DesktopRelease? pendingRelease;
    int calendarYear = 2027;
    int calendarMonth = 1;
    bool reframeVertical;
    UiKit ui = null!;

    public MainWindow() : this(DesktopSettings.Load(), forceMac: null, screenshot: false) { }

    public MainWindow(DesktopSettings settings, bool? forceMac, bool screenshot)
    {
        InitializeComponent();
        this.settings = settings;
        screenshotMode = screenshot;
        sampleMode = screenshot;
        edit = screenshot ? EditSession.Sample() : new EditSession();
        playback = new PlaybackEngine(edit);
        playback.Tick += () => Dispatcher.UIThread.Post(() =>
        {
            if (playback.Playing) edit.Seek(playback.Time);
        });
        Closed += (_, _) => playback.Dispose();
        macChrome = forceMac ?? OperatingSystem.IsMacOS();
        if (macChrome)
        {
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = 52;
            WindowDecorations = WindowDecorations.Full;
        }
        shell.Load(settings.Layout, settings.LayoutChosen || screenshot, startOnEdit: false);
        if (Environment.GetCommandLineArgs().Any(a => a is "--open-check" or "--home-check"))
            shell.SelectLayout(DesktopLayoutKind.GuidedScript);
        shell.SetTheme(settings.Theme);
        if (settings.Mode.Equals("Light", StringComparison.OrdinalIgnoreCase))
            shell.SetMode(DesktopThemeMode.Light);
        shell.Changed += Rebuild;
        SizeChanged += (_, e) => shell.SetSize(e.NewSize.Width, e.NewSize.Height);
        KeyDown += OnKey;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
        openCheck = Environment.GetCommandLineArgs().Contains("--open-check");
        homeCheck = Environment.GetCommandLineArgs().Contains("--home-check");
        openCheckResult = Environment.GetEnvironmentVariable("VEDIT_OPEN_RESULT");
        openCheckShot = Environment.GetEnvironmentVariable("VEDIT_OPEN_SHOT");
        Opened += async (_, _) =>
        {
            if (screenshotMode) return;
            windowReady = true;
            if (homeCheck)
            {
                await FinishHomeCheck();
                return;
            }
            if (openCheck)
            {
                FlushOpenFiles();
                if (importTask != null) await importTask;
                else await FinishOpenCheck(missing: true);
                return;
            }
            if (!FfmpegLocator.Find().Ok)
                ShowMissingFfmpeg(() => { if (!settings.LayoutChosen) ShowTutorial(); FlushOpenFiles(); });
            else if (!settings.LayoutChosen)
            {
                ShowTutorial();
                FlushOpenFiles();
            }
            else FlushOpenFiles();
        };
        Rebuild();
    }

    public void ReceiveOpenFile(string path)
    {
        if (!DesktopOpenQueue.IsMedia(path)) return;
        openQueue.Offer(path);
        if (windowReady) FlushOpenFiles();
    }

    void FlushOpenFiles()
    {
        foreach (var path in openQueue.TakeReady())
            importTask = ImportMediaAsync(path);
    }

    public void ImportMedia(string path) => importTask = ImportMediaAsync(path);

    async Task ImportMediaAsync(string path)
    {
        if (!File.Exists(path)) return;
        int gen = ++importGen;
        probing = true;
        sampleMode = false;
        imported = new DesktopMediaInfo(path, Path.GetFileName(path), 0, 0, 0, null);
        captionCues = [];
        shell.Show(DesktopScreen.Home);
        featureNote = "Reading " + Path.GetFileName(path) + "…";
        Rebuild();
        DesktopMediaInfo info;
        try
        {
            info = await Task.Run(() => DesktopMedia.Probe(path));
        }
        catch (Exception ex)
        {
            if (gen != importGen) return;
            probing = false;
            featureNote = "Could not read " + Path.GetFileName(path) + ": " + ex.Message;
            Rebuild();
            if (openCheck) await FinishOpenCheck(missing: true);
            return;
        }
        if (gen != importGen) return;
        edit.ImportMedia(path, info.Duration);
        imported = info;
        probing = false;
        DesktopRecents.Remember(info);
        featureNote = DesktopWhisper.Present
            ? "Writing the transcript…"
            : "Download the transcription model to write the transcript.";
        Rebuild();
        if (DesktopWhisper.Present)
            _ = StartTranscriptionAsync(path, gen);
        if (openCheck) await FinishOpenCheck(missing: false);
    }

    async Task StartTranscriptionAsync(string path, int gen)
    {
        if (!DesktopWhisper.Present)
        {
            if (gen != importGen) return;
            featureNote = "Download the transcription model to write the transcript.";
            await Dispatcher.UIThread.InvokeAsync(Rebuild);
            return;
        }
        featureNote = "Writing the transcript…";
        await Dispatcher.UIThread.InvokeAsync(Rebuild);
        try
        {
            var cues = await Task.Run(() => DesktopWhisper.Transcribe(path));
            if (gen != importGen) return;
            captionCues = cues;
            featureNote = cues.Count == 0
                ? "Whisper found no speech."
                : $"Transcript has {cues.Count} lines.";
        }
        catch (Exception ex)
        {
            if (gen != importGen) return;
            featureNote = "Transcription failed: " + ex.Message;
        }
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!openCheck && shell.Layout == DesktopLayoutKind.GuidedScript)
                shell.Show(DesktopScreen.Edit);
            else
                Rebuild();
        });
    }

    async Task FinishOpenCheck(bool missing)
    {
        await Task.Delay(250);
        UpdateLayout();
        SaveShot(openCheckShot);
        if (openCheckResult != null)
            File.WriteAllText(openCheckResult, missing ? "missing\n" : DescribeWindow());
        ShutdownCheck();
    }

    async Task FinishHomeCheck()
    {
        await Task.Delay(250);
        UpdateLayout();
        SaveShot(openCheckShot);
        if (openCheckResult != null)
            File.WriteAllText(openCheckResult, DescribeWindow());
        ShutdownCheck();
    }

    void ShutdownCheck()
    {
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Close();
    }

    void SaveShot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            int w = Math.Max(2, (int)Math.Ceiling(Bounds.Width));
            int h = Math.Max(2, (int)Math.Ceiling(Bounds.Height));
            var bmp = new RenderTargetBitmap(new PixelSize(w, h));
            bmp.Render(this);
            bmp.Save(path, PngBitmapEncoderOptions.Default);
        }
        catch { }
    }

    string DescribeWindow()
    {
        var clip = edit.Clips.FirstOrDefault(c => c.Track == 0);
        var texts = this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();
        string joined = string.Join('\n', texts);
        string[] samples = ["Grace in the Storm", "Youth Night recap", "Easter invite", "Baptism Sunday"];
        bool sampleHit = samples.Any(s => joined.Contains(s, StringComparison.OrdinalIgnoreCase));
        int customLights = this.GetVisualDescendants().OfType<Border>().Count(IsCustomTrafficLight);
        int sets = (customLights > 0 ? 1 : 0) + (WindowDecorations == WindowDecorations.None ? 0 : 1);
        int colors = imported?.ThumbnailPath != null ? DesktopMedia.CountColors(imported.ThumbnailPath) : 0;
        string thumbKind = imported?.ThumbnailPath != null && File.Exists(imported.ThumbnailPath) && colors >= 24 ? "frame" : "placeholder";
        return string.Join('\n',
        [
            "clip=" + (clip?.Path ?? ""),
            "screen=" + shell.Screen,
            "layout=" + shell.Layout,
            "file=" + (imported?.Name ?? ""),
            "duration=" + (imported == null ? "" : imported.DurationLabel),
            "resolution=" + (imported == null ? "" : imported.ResolutionLabel),
            "thumbnail=" + (imported?.ThumbnailPath ?? ""),
            "thumbnailKind=" + thumbKind,
            "thumbnailColors=" + colors,
            "status=" + featureNote,
            "ready=" + (imported != null && !probing ? "Next" : ""),
            "samples=" + (sampleHit ? "present" : "none"),
            "customTrafficLights=" + customLights,
            "windowControls=" + sets,
            "extendClientArea=" + (ExtendClientAreaToDecorationsHint ? "true" : "false"),
            "visible=" + joined.Replace('\n', '|'),
            "",
        ]);
    }

    static bool IsCustomTrafficLight(Border border) =>
        Math.Abs(border.Width - 12) < 0.1 && Math.Abs(border.Height - 12) < 0.1 && border.CornerRadius.TopLeft >= 5;

    bool ImportReady => imported != null && !probing && imported.ThumbnailPath != null;

    async Task ChooseImportFile()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a sermon",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Video") { Patterns = ["*.mp4", "*.mov", "*.m4v", "*.mkv", "*.avi", "*.webm"] },
            ],
        });
        var path = files.Count > 0 ? DesktopOpenQueue.LocalPath(files[0]) : null;
        if (path != null) ImportMedia(path);
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer?.TryGetFiles();
        if (files == null) return;
        foreach (var file in files)
        {
            var path = DesktopOpenQueue.LocalPath(file);
            if (path != null) ReceiveOpenFile(path);
        }
        e.Handled = true;
    }

    public void ApplyShot(DesktopLayoutKind layout, DesktopScreen screen, DesktopThemeMode mode, bool mac, double w, double h)
    {
        Width = w;
        Height = h;
        shell.SelectLayout(layout);
        shell.SetMode(mode);
        shell.Show(screen);
        shell.SetSize(w, h);
        Rebuild();
    }

    void Persist()
    {
        settings.Layout = shell.StoreLetter;
        settings.LayoutChosen = shell.LayoutChosen;
        settings.Theme = shell.ThemeName;
        settings.Mode = shell.Mode == DesktopThemeMode.Light ? "Light" : "Dark";
        settings.Save();
    }

    void Rebuild()
    {
        ui = new UiKit(shell, macChrome);
        Background = ui.Bg;
        Title = TitleFor();
        FontFamily = ui.UiFont;
        var root = new DockPanel { LastChildFill = true };
        root.Children.Add(BuildChrome());
        if (shell.Layout == DesktopLayoutKind.StudioPages)
        {
            var pageBar = BuildPageBar();
            DockPanel.SetDock(pageBar, Dock.Bottom);
            root.Children.Add(pageBar);
        }
        var body = new DockPanel { LastChildFill = true };
        if (shell.Layout == DesktopLayoutKind.ClipFirstDesk)
        {
            var side = BuildSideNav();
            DockPanel.SetDock(side, Dock.Left);
            body.Children.Add(side);
        }
        body.Children.Add(BuildScreen());
        root.Children.Add(body);
        Root.Children.Clear();
        Root.Children.Add(root);
    }

    string TitleFor()
    {
        string project = ProjectTitle();
        string core = shell.Screen switch
        {
            DesktopScreen.Edit => project,
            DesktopScreen.AutoClip => project + " · Auto Clip",
            DesktopScreen.Captions => project + " · Captions",
            DesktopScreen.Export => project + " · Export",
            DesktopScreen.Calendar => "Posting calendar",
            _ => imported != null && !probing ? Path.GetFileNameWithoutExtension(imported.Name) + " · V-Edit" : "V-Edit",
        };
        if (core.EndsWith(" · V-Edit", StringComparison.Ordinal) || core == "V-Edit") return core;
        return macChrome ? core : core + " — V-Edit";
    }

    string ProjectTitle()
    {
        if (sampleMode) return "Sample project";
        if (imported != null) return Path.GetFileNameWithoutExtension(imported.Name);
        return "V-Edit";
    }

    Control BuildChrome()
    {
        var wrap = new StackPanel();
        DockPanel.SetDock(wrap, Dock.Top);
        wrap.Children.Add(macChrome ? BuildMacToolbar() : BuildWinTitle());
        wrap.Children.Add(BuildToolbar());
        return wrap;
    }

    Control BuildWinTitle()
    {
        var row = new DockPanel { Height = 32, LastChildFill = true, Background = ui.Chrome };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = ui.Gold, Child = ui.T("V", 11, ui.OnGold, FontWeight.ExtraBold) });
        brand.Children.Add(ui.T(TitleFor(), 12));
        DockPanel.SetDock(brand, Dock.Left);
        var menus = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        if (shell.Compact) menus.Children.Add(ui.T("···", 16, ui.Text2));
        else foreach (var m in new[] { "File", "Edit", "Clip", "Timeline", "View", "Window", "Help" })
            menus.Children.Add(new Border { Padding = new Thickness(8, 3), Child = ui.T(m, 12) });
        row.Children.Add(brand);
        row.Children.Add(menus);
        return row;
    }

    Control BuildMacToolbar()
    {
        var row = new DockPanel { Height = 52, LastChildFill = true, Background = ui.Chrome };
        // Native traffic lights sit in the extended title bar. Keep header content clear of them.
        var pad = new Border { Width = 78, Height = 52 };
        DockPanel.SetDock(pad, Dock.Left);
        var title = ui.T(TitleFor(), 13, ui.Text, FontWeight.Bold);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(4, 0);
        title.MaxWidth = 180;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(title, Dock.Left);
        row.Children.Add(pad);
        row.Children.Add(title);
        var tools = BuildToolbarInner();
        WindowDecorationProperties.SetElementRole(tools, WindowDecorationsElementRole.User);
        row.Children.Add(tools);
        var bar = new Border { BorderBrush = ui.Border, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        return bar;
    }

    Control BuildToolbar()
    {
        if (macChrome) return new Border { Height = 0 };
        return new Border
        {
            Height = 44,
            Background = ui.Chrome,
            BorderBrush = ui.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 0),
            Child = BuildToolbarInner(),
        };
    }

    Control BuildToolbarInner()
    {
        var row = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
        if (shell.Layout == DesktopLayoutKind.GuidedScript)
        {
            string nextLabel = shell.Screen == DesktopScreen.Export ? "Export" : "Next";
            var next = ui.Btn(nextLabel, true);
            next.Click += (_, _) => { if (shell.Screen == DesktopScreen.Export) shell.Show(DesktopScreen.Export); else shell.Next(); };
            DockPanel.SetDock(next, Dock.Right);
            var back = ui.Btn("Back");
            back.Click += (_, _) => shell.Back();
            back.IsVisible = !shell.Compact;
            DockPanel.SetDock(back, Dock.Right);
            back.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(next);
            row.Children.Add(back);
            row.Children.Add(BuildStepBar());
        }
        else if (shell.Layout == DesktopLayoutKind.StudioPages)
        {
            var exp = ui.Btn("Export", true);
            exp.Click += (_, _) => shell.Show(DesktopScreen.Export);
            DockPanel.SetDock(exp, Dock.Right);
            row.Children.Add(exp);
            var search = SearchBox();
            DockPanel.SetDock(search, Dock.Right);
            search.Margin = new Thickness(0, 0, 10, 0);
            if (!shell.Compact) row.Children.Add(search);
            var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(ui.T("↶", 16, ui.Text2));
            left.Children.Add(ui.T("↷", 16, ui.Text2));
            if (!shell.Compact) left.Children.Add(ui.T(MediaSummary(), 12, ui.Text2));
            row.Children.Add(left);
        }
        else
        {
            var exp = ui.Btn(shell.Screen == DesktopScreen.AutoClip ? "Export 3" : "Export", true);
            exp.Click += (_, _) => shell.Show(DesktopScreen.Export);
            DockPanel.SetDock(exp, Dock.Right);
            row.Children.Add(exp);
            var search = SearchBox();
            DockPanel.SetDock(search, Dock.Right);
            search.Margin = new Thickness(0, 0, 10, 0);
            if (!shell.Compact) row.Children.Add(search);
        }
        return row;
    }

    Control SearchBox() => new Border
    {
        Width = 260,
        Height = 28,
        CornerRadius = new CornerRadius(ui.R.Control),
        Background = ui.Raised,
        BorderBrush = ui.Border,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(8, 0),
        Child = ui.T(macChrome ? "Search or run a command    ⇧⌘P" : "Search or run a command    Ctrl+Shift+P", 12, ui.Text2),
        VerticalAlignment = VerticalAlignment.Center,
    };

    Control BuildStepBar()
    {
        int active = DesktopTokens.StepOf(shell.Screen);
        bool compactSteps = shell.Compact;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 5; i++)
        {
            bool done = i < active, on = i <= active;
            var n = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = on ? ui.Gold : Brushes.Transparent,
                BorderBrush = on ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(1.5),
                Child = ui.T(done ? "✓" : (i + 1).ToString(), 11, on ? ui.OnGold : ui.Text2, FontWeight.Bold),
            };
            ((TextBlock)n.Child!).HorizontalAlignment = HorizontalAlignment.Center;
            ((TextBlock)n.Child!).VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(n);
            if (!compactSteps || i == active)
                row.Children.Add(ui.T(DesktopTokens.StepNames[i], 13, i == active ? ui.Text : ui.Text2, i == active ? FontWeight.Bold : FontWeight.Medium));
            if (i < 4) row.Children.Add(new Border { Width = compactSteps ? 10 : 22, Height = 1.5, Background = i < active ? ui.Gold : ui.Border, VerticalAlignment = VerticalAlignment.Center });
        }
        return row;
    }

    Control BuildPageBar()
    {
        var items = new (DesktopScreen s, string label)[]
        {
            (DesktopScreen.Home, "Home"), (DesktopScreen.AutoClip, "Auto Clip"), (DesktopScreen.Edit, "Edit"),
            (DesktopScreen.Captions, "Captions"), (DesktopScreen.Export, "Export"),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = shell.Compact ? 8 : 30 };
        foreach (var (s, label) in items)
        {
            bool on = shell.Screen == s;
            var cell = new Border
            {
                BorderBrush = on ? ui.Gold : Brushes.Transparent,
                BorderThickness = new Thickness(0, 2, 0, 0),
                Padding = new Thickness(12, 6),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = ui.T(shell.Compact ? label[..1] : label, 11, on ? ui.GoldText : ui.Text2, on ? FontWeight.SemiBold : FontWeight.Normal),
            };
            var screen = s;
            cell.PointerPressed += (_, _) => shell.Show(screen);
            row.Children.Add(cell);
        }
        return new Border { Height = shell.Compact ? 34 : 48, Background = ui.Chrome, Child = row };
    }

    Control BuildSideNav()
    {
        bool rail = sidebarCollapsed || shell.Compact || shell.Screen is DesktopScreen.Edit or DesktopScreen.Captions;
        var col = new StackPanel { Spacing = 2, Margin = new Thickness(rail ? 6 : 10, 8) };
        foreach (var item in shell.NavItems)
        {
            bool on = item.Screen == shell.Screen;
            var row = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(rail ? 0 : 10, 0),
                Background = on ? ui.B(ui.Mode == DesktopThemeMode.Dark ? "#24FFD25A" : "#38E0B43A") : Brushes.Transparent,
                Child = ui.T(rail ? item.Label[..1] : item.Label, 13, on ? ui.GoldText : ui.Text, on ? FontWeight.SemiBold : FontWeight.Normal),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            var screen = item.Screen;
            row.PointerPressed += (_, _) => { if (screen is { } s) shell.Show(s); };
            col.Children.Add(row);
        }
        if (!rail)
        {
            col.Children.Add(ui.T("Library", 11, ui.Text2, FontWeight.SemiBold));
            foreach (var p in DesktopRecents.Load().Take(6))
                col.Children.Add(ui.T(p.Name, 12.5));
        }
        if (!macChrome)
        {
            var gear = ui.T(rail ? "⚙" : "Settings", 13);
            gear.PointerPressed += (_, _) => ShowSettings();
            col.Children.Add(gear);
        }
        return new Border
        {
            Width = rail ? 52 : 210,
            Background = ui.Chrome,
            BorderBrush = ui.Border,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = col,
        };
    }

    Control BuildScreen() => shell.Layout switch
    {
        DesktopLayoutKind.StudioPages => BuildA(),
        DesktopLayoutKind.ClipFirstDesk => BuildC(),
        _ => BuildB(),
    };

    Control BuildB()
    {
        var page = new DockPanel { LastChildFill = true, Margin = new Thickness(shell.Compact ? 12 : 20) };
        if (shell.Screen == DesktopScreen.Home) return BuildBHome();
        if (shell.Screen == DesktopScreen.Edit) return BuildBEdit();
        if (shell.Screen == DesktopScreen.AutoClip) return BuildBClip();
        if (shell.Screen == DesktopScreen.Captions) return BuildBCap();
        if (shell.Screen == DesktopScreen.Calendar) return BuildCalendar();
        return BuildBExp();
    }

    Control BuildBHome()
    {
        var col = new StackPanel { Width = shell.Compact ? 560 : 700, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        col.Children.Add(ui.T("What are we making today?", shell.Compact ? 24 : 30, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(ui.T("Drop in Sunday's sermon. V-Edit writes the transcript, then you edit it like a document.", 14, ui.Text2));
        if (probing || imported != null)
            col.Children.Add(ImportCard());
        else
            col.Children.Add(DropZone("Drop a sermon video here", shell.Compact ? 110 : 150));
        if (featureNote.Length > 0)
            col.Children.Add(ui.T(featureNote, 13, ui.GoldText, FontWeight.SemiBold));
        var cards = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Margin = new Thickness(0, 4) };
        int i = 0;
        foreach (var card in DesktopShell.GuidedHomeCards)
        {
            var box = new Border
            {
                Margin = new Thickness(6),
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(14),
                Background = ui.Surface,
                BorderBrush = card.Recommended ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(card.Recommended ? 2 : 1),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        ui.T(card.Title, 13.5, ui.Text, FontWeight.SemiBold),
                        ui.T(card.Detail, 11.5, ui.Text2),
                    },
                },
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            var target = card.Target;
            box.PointerPressed += (_, _) => shell.Show(target);
            Grid.SetColumn(box, i++);
            cards.Children.Add(box);
        }
        if (ImportReady && !DesktopWhisper.Present)
            col.Children.Add(DownloadModelButton());
        col.Children.Add(cards);
        if (!shell.Compact)
            col.Children.Add(RecentPane(compactThumbs: true));
        return new ScrollViewer { Content = col, Background = ui.Bg };
    }

    Control ImportCard()
    {
        var row = new DockPanel { Margin = new Thickness(4) };
        Control thumb;
        if (!probing && imported?.ThumbnailPath is string png && File.Exists(png))
            thumb = LetterboxedThumb(png, imported.Width, imported.Height, 220, 160);
        else
        {
            thumb = new Border
            {
                Width = 220,
                Height = 160,
                CornerRadius = new CornerRadius(8),
                Background = ui.Raised,
                Child = ui.T(probing ? "Reading…" : "No frame yet", 13, ui.Text2),
            };
            ((TextBlock)((Border)thumb).Child!).HorizontalAlignment = HorizontalAlignment.Center;
            ((TextBlock)((Border)thumb).Child!).VerticalAlignment = VerticalAlignment.Center;
        }
        DockPanel.SetDock(thumb, Dock.Left);
        thumb.Margin = new Thickness(0, 0, 16, 0);
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        string name = imported?.Name ?? "Video";
        text.Children.Add(ui.T(name, 16, ui.Text, FontWeight.SemiBold));
        if (probing)
            text.Children.Add(ui.T("Reading duration and resolution…", 13, ui.Text2));
        else if (imported != null)
        {
            text.Children.Add(ui.T(imported.DurationLabel + " · " + imported.ResolutionLabel, 13, ui.Text2));
        }
        row.Children.Add(thumb);
        row.Children.Add(text);
        return ui.Pane(row);
    }

    Control RecentPane(bool compactThumbs)
    {
        var recents = DesktopRecents.Load();
        var rec = new StackPanel();
        rec.Children.Add(ui.T("Recent projects", 13, ui.Text, FontWeight.SemiBold));
        if (recents.Count == 0)
        {
            rec.Children.Add(ui.T("No recent projects yet. Import a video to start.", 12.5, ui.Text2));
        }
        else
        {
            foreach (var item in recents.Take(compactThumbs ? 4 : 8))
            {
                var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Cursor = new Cursor(StandardCursorType.Hand) };
                Control th = RecentThumb(item, compactThumbs ? 72 : 160, compactThumbs ? 72 : 90);
                DockPanel.SetDock(th, Dock.Left);
                th.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(th);
                row.Children.Add(new StackPanel { Children = { ui.T(item.Name, 13, ui.Text, FontWeight.SemiBold), ui.T(DesktopRecents.Meta(item), 11.5, ui.Text2) } });
                string path = item.Path;
                row.PointerPressed += (_, _) => ImportMedia(path);
                rec.Children.Add(row);
            }
        }
        return ui.Pane(rec);
    }

    Control RecentThumb(DesktopRecent item, double w, double h)
    {
        if (item.ThumbnailPath != null && File.Exists(item.ThumbnailPath))
            return LetterboxedThumb(item.ThumbnailPath, item.Width, item.Height, w, h);
        return new Border { Width = w, Height = h, CornerRadius = new CornerRadius(6), Background = ui.Raised };
    }

    Control LetterboxedThumb(string png, int displayW, int displayH, double boxW, double boxH)
    {
        var image = new Image
        {
            Source = new Bitmap(png),
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return new Border
        {
            Width = boxW,
            Height = boxH,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Background = Brushes.Black,
            Child = image,
        };
    }

    Control DownloadModelButton()
    {
        string size = modelSizeLabel ?? DesktopWhisper.ModelSizeLabel;
        var col = new StackPanel { Spacing = 6 };
        var btn = ui.Btn(downloadingModel
            ? $"Downloading transcription model… {downloadProgress:P0}"
            : "Download transcription model (" + size + ")", true);
        btn.IsEnabled = !downloadingModel;
        btn.Click += async (_, _) => await DownloadModelAndContinue();
        col.Children.Add(btn);
        if (downloadingModel)
        {
            col.Children.Add(new ProgressBar
            {
                Minimum = 0,
                Maximum = 1,
                Value = downloadProgress,
                Height = 8,
            });
        }
        if (modelSizeLabel == null)
        {
            modelSizeLabel = DesktopWhisper.ModelSizeLabel;
            _ = RefreshModelSizeAsync();
        }
        return col;
    }

    async Task RefreshModelSizeAsync()
    {
        try
        {
            long total = 0;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            foreach (var file in DesktopWhisper.Files)
            {
                using var req = new HttpRequestMessage(HttpMethod.Head, file.url);
                using var resp = await http.SendAsync(req);
                if (resp.Content.Headers.ContentLength is long n && n > 0) total += n;
            }
            if (total > 0)
                modelSizeLabel = Math.Max(1, (int)Math.Round(total / 1024.0 / 1024.0)) + " MB";
        }
        catch { modelSizeLabel = DesktopWhisper.ModelSizeLabel; }
        await Dispatcher.UIThread.InvokeAsync(Rebuild);
    }

    async Task DownloadModelAndContinue()
    {
        if (downloadingModel || imported == null) return;
        downloadingModel = true;
        downloadProgress = 0;
        featureNote = "Downloading the transcription model…";
        Rebuild();
        try
        {
            var progress = new Progress<double>(p =>
            {
                downloadProgress = p;
                featureNote = $"Downloading the transcription model… {p:P0}";
                Rebuild();
            });
            await DesktopWhisper.EnsureAsync(progress, CancellationToken.None);
            downloadingModel = false;
            downloadProgress = 1;
            await StartTranscriptionAsync(imported.Path, importGen);
        }
        catch (Exception ex)
        {
            downloadingModel = false;
            featureNote = "Could not download the transcription model: " + ex.Message;
            Rebuild();
        }
    }

    string MediaSummary()
    {
        if (imported != null && !probing)
            return imported.Name + " · " + imported.ResolutionLabel;
        if (sampleMode) return "Sample project";
        return "No video imported";
    }

    Control DropZone(string line, double h)
    {
        var zone = new Border
        {
            Height = h,
            BorderBrush = ui.Gold,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(ui.R.Card),
            Background = ui.B(ui.Mode == DesktopThemeMode.Dark ? "#0DF0D05A" : "#0FC9A227"),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 6,
                Children =
                {
                    ui.T(line, 14, ui.Text, FontWeight.SemiBold),
                    ui.T(macChrome ? "or choose a file…  ⌘I" : "or choose a file…  Ctrl+I", 11.5, ui.Text2),
                },
            },
        };
        zone.PointerPressed += async (_, _) => await ChooseImportFile();
        return zone;
    }

    Control Transcript(bool big)
    {
        var col = new StackPanel { Spacing = big ? 14 : 8, Margin = new Thickness(big ? 22 : 10, big ? 14 : 10) };
        if (!sampleMode)
        {
            if (captionCues.Count == 0)
            {
                col.Children.Add(ui.T(imported == null
                    ? "Import a video to write the transcript."
                    : featureNote.Length > 0 ? featureNote : "The transcript will appear here.", 14, ui.Text2));
                return col;
            }
            foreach (var cue in captionCues)
            {
                var row = new DockPanel();
                var time = ui.T(Timecode(cue.Start), 10.5, ui.Text2, FontWeight.Normal, ui.MonoFont);
                time.Margin = new Thickness(0, 3, 10, 0);
                DockPanel.SetDock(time, Dock.Left);
                row.Children.Add(time);
                row.Children.Add(ui.T(cue.Text, big ? 16 : 12, ui.Text));
                col.Children.Add(row);
            }
            return col;
        }
        if (big) col.Children.Add(ui.T("SAMPLE", 11, ui.Text2, FontWeight.SemiBold));
        foreach (var ln in SampleData.Lines)
        {
            var row = new DockPanel();
            var time = ui.T(ln.T, 10.5, ui.Text2, FontWeight.Normal, ui.MonoFont);
            time.Margin = new Thickness(0, 3, 10, 0);
            DockPanel.SetDock(time, Dock.Left);
            var wrap = new WrapPanel();
            foreach (var raw in ln.Words)
            {
                bool filler = raw.StartsWith('~'), sel = raw.StartsWith('*');
                string word = filler || sel ? raw[1..] : raw;
                var tb = ui.T(word + " ", big ? 16 : 12, filler ? ui.Text2 : ui.Text);
                if (filler) tb.TextDecorations = TextDecorations.Strikethrough;
                if (sel) tb.Background = ui.B(ui.Mode == DesktopThemeMode.Dark ? "#33F0D05A" : "#38C9A227");
                wrap.Children.Add(tb);
            }
            row.Children.Add(time);
            row.Children.Add(wrap);
            col.Children.Add(row);
        }
        return col;
    }

    Control BuildBEdit()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions(shell.Compact ? "*" : "*,Auto"), Margin = new Thickness(16) };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("1.3*,*") };
        var scriptBody = new DockPanel();
        var hd = ui.Hd("Script · " + ProjectTitle(), ui.T(sampleMode ? "2 filler words · Remove all" : "", 12, ui.GoldText, FontWeight.SemiBold));
        DockPanel.SetDock(hd, Dock.Top);
        scriptBody.Children.Add(hd);
        scriptBody.Children.Add(new ScrollViewer { Content = Transcript(true) });
        var script = ui.Pane(scriptBody);
        Grid.SetColumn(script, 0);
        var vp = new DockPanel();
        var tr = TransportBar();
        DockPanel.SetDock(tr, Dock.Bottom);
        vp.Children.Add(tr);
        vp.Children.Add(Monitor(0, true, false));
        var viewer = ui.Pane(vp);
        var right = new DockPanel { Margin = new Thickness(16, 0, 0, 0) };
        if (!shell.Compact)
        {
            var scenes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10) };
            int[] ks = [0, 1, 0, 2, 3];
            for (int i = 0; i < ks.Length; i++)
            {
                var th = ui.Thumb(ks[i], 70, 40, 8);
                if (i == 2) { th.BorderBrush = ui.Gold; th.BorderThickness = new Thickness(2); }
                scenes.Children.Add(th);
            }
            var sceneDock = new DockPanel();
            var sceneHd = ui.Hd("Scenes");
            DockPanel.SetDock(sceneHd, Dock.Top);
            sceneDock.Children.Add(sceneHd);
            sceneDock.Children.Add(scenes);
            var scenePane = ui.Pane(sceneDock);
            DockPanel.SetDock(scenePane, Dock.Bottom);
            scenePane.Margin = new Thickness(0, 16, 0, 0);
            right.Children.Add(scenePane);
        }
        right.Children.Add(viewer);
        Grid.SetColumn(right, 1);
        top.Children.Add(script);
        top.Children.Add(right);
        grid.Children.Add(top);
        if (!shell.Compact)
        {
            var tl = ui.Pane(SlimTimeline(), height: 84);
            Grid.SetRow(tl, 1);
            tl.Margin = new Thickness(0, 16, 0, 0);
            grid.Children.Add(tl);
        }
        return grid;
    }

    Control SlimTimeline()
    {
        var body = new DockPanel();
        var hd = ui.Hd("Timeline", ui.T("Show full timeline", 12, ui.Text2));
        DockPanel.SetDock(hd, Dock.Top);
        body.Children.Add(hd);
        body.Children.Add(new TimelineControl(edit, ui, slim: true) { Height = 36, Margin = new Thickness(6) });
        return body;
    }

    Control Monitor(int scene, bool cap, bool vertical)
    {
        var fallback = ui.Viewer(scene, cap, vertical);
        return new ProgramMonitor(edit, playback, fallback);
    }

    Control TransportBar()
    {
        var row = ui.Transport();
        if (row is Border { Child: DockPanel dock })
        {
            var clock = dock.Children.OfType<TextBlock>().FirstOrDefault(t => t.Text?.StartsWith("00:") == true);
            if (clock != null) clock.Text = Timecode(edit.Time);
            var play = dock.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<Border>().FirstOrDefault();
            if (play != null)
            {
                play.PointerPressed += (_, _) =>
                {
                    playback.Toggle();
                    if (!playback.Playing) edit.Seek(edit.Time);
                };
            }
        }
        return row;
    }

    static string Timecode(double t)
    {
        int frames = Math.Max(0, (int)Math.Round(t * 30));
        int ff = frames % 30;
        int s = frames / 30;
        return $"{s / 3600:00}:{(s / 60) % 60:00}:{s % 60:00}:{ff:00}";
    }

    void ExportTimeline()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vedit-export");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, reframeVertical ? ProjectTitle() + " 9x16.mp4" : ProjectTitle() + ".mp4");
        var captions = captionCues.Count > 0 ? captionCues : sampleMode ? DesktopFeatures.CuesFromWords(DesktopFeatures.SampleWords()) : [];
        var result = reframeVertical ? DesktopExport.RunVertical(edit, path, 0.5, captions) : DesktopExport.Run(edit, path);
        featureNote = result.Ok ? "Exported " + result.Path : "Export failed: " + result.Detail;
        Rebuild();
    }

    async Task GenerateCaptionsAsync()
    {
        featureNote = "Generating captions…";
        Rebuild();
        try
        {
            var media = edit.Clips.FirstOrDefault(c => c.Track == 0 && c.Path.Length > 0 && File.Exists(c.Path))?.Path;
            List<CaptionCue> cues = [];
            if (DesktopWhisper.Present && media != null)
                cues = await Task.Run(() => DesktopWhisper.Transcribe(media));
            if (cues.Count == 0 && sampleMode)
            {
                cues = DesktopFeatures.CuesFromWords(DesktopFeatures.SampleWords());
                featureNote = DesktopWhisper.Present
                    ? $"Whisper returned no speech. Showing {cues.Count} caption lines from the sample transcript."
                    : $"Whisper model is not downloaded. Showing {cues.Count} caption lines from the sample transcript.";
            }
            else if (cues.Count == 0)
            {
                featureNote = DesktopWhisper.Present
                    ? "Whisper returned no speech."
                    : "Whisper model is not downloaded. Download it in Settings to write captions.";
            }
            else featureNote = $"Whisper wrote {cues.Count} caption lines.";
            captionCues = cues;
        }
        catch (Exception ex)
        {
            if (sampleMode) captionCues = DesktopFeatures.CuesFromWords(DesktopFeatures.SampleWords());
            featureNote = "Captioning failed: " + ex.Message;
        }
        Rebuild();
    }

    void ExportCaptions()
    {
        var cues = captionCues.Count > 0 ? captionCues : sampleMode ? DesktopFeatures.CuesFromWords(DesktopFeatures.SampleWords()) : [];
        var path = Path.Combine(Path.GetTempPath(), "vedit-captions.srt");
        File.WriteAllText(path, CaptionIo.ToSrt(cues));
        featureNote = "Saved captions to " + path;
        Rebuild();
    }

    void ApplyCleanup()
    {
        cleanupCuts = DesktopFeatures.PlanCleanup();
        bool ok = edit.RippleRemoveRanges(cleanupCuts.Select(c => (c.Start, c.End)));
        featureNote = ok ? $"Removed {cleanupCuts.Count} filler and pause cuts." : "No speech cuts to apply.";
        Rebuild();
    }

    Control BuildCalendar()
    {
        var posts = DesktopFeatures.SamplePosts(calendarYear, calendarMonth);
        var col = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        var head = new DockPanel();
        var next = ui.Btn("Next month");
        next.Click += (_, _) =>
        {
            var d = new DateTime(calendarYear, calendarMonth, 1).AddMonths(1);
            calendarYear = d.Year;
            calendarMonth = d.Month;
            Rebuild();
        };
        var prev = ui.Btn("Previous month");
        prev.Click += (_, _) =>
        {
            var d = new DateTime(calendarYear, calendarMonth, 1).AddMonths(-1);
            calendarYear = d.Year;
            calendarMonth = d.Month;
            Rebuild();
        };
        DockPanel.SetDock(next, Dock.Right);
        DockPanel.SetDock(prev, Dock.Right);
        head.Children.Add(next);
        head.Children.Add(prev);
        head.Children.Add(ui.T(new DateTime(calendarYear, calendarMonth, 1).ToString("MMMM yyyy"), 22, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(head);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*") };
        for (int r = 0; r < 6; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var cells = PostCalendar.MonthCells(calendarYear, calendarMonth);
        for (int i = 0; i < cells.Count; i++)
        {
            var day = cells[i];
            bool inMonth = day.Month == calendarMonth;
            var dayPosts = PostCalendar.OnDay(posts, day);
            var cell = new Border
            {
                MinHeight = shell.Compact ? 48 : 72,
                Margin = new Thickness(3),
                Padding = new Thickness(6),
                CornerRadius = new CornerRadius(8),
                Background = ui.Surface,
                BorderBrush = dayPosts.Count > 0 ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(dayPosts.Count > 0 ? 2 : 1),
                Child = new StackPanel
                {
                    Children =
                    {
                        ui.T(day.Day.ToString(), 12, inMonth ? ui.Text : ui.Text2, FontWeight.SemiBold),
                        ui.T(dayPosts.Count == 0 ? "" : dayPosts[0].Title, 10.5, ui.GoldText),
                    },
                },
            };
            Grid.SetColumn(cell, i % 7);
            Grid.SetRow(cell, i / 7);
            grid.Children.Add(cell);
        }
        col.Children.Add(grid);
        foreach (var post in posts)
            col.Children.Add(ui.T($"{post.When:MMM d, h:mm tt} · {post.PlatformName} · {post.Title} · {post.Status}", 12.5, ui.Text2));
        return new ScrollViewer { Content = col, Background = ui.Bg };
    }

    void TryAttachPreviewMedia()
    {
        try
        {
            var ff = FfmpegLocator.Find().Ffmpeg;
            if (ff == null) return;
            var dir = Path.Combine(Path.GetTempPath(), "vedit-preview");
            Directory.CreateDirectory(dir);
            var mp4 = Path.Combine(dir, "grace.mp4");
            if (!File.Exists(mp4) || new FileInfo(mp4).Length < 100)
            {
                var psi = new System.Diagnostics.ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=0x3D5A8A:s=640x360:d=2:r=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2", "-shortest", "-pix_fmt", "yuv420p", mp4 })
                    psi.ArgumentList.Add(a);
                using var p = System.Diagnostics.Process.Start(psi);
                p?.StandardError.ReadToEnd();
                p?.WaitForExit(20000);
            }
            if (!File.Exists(mp4)) return;
            foreach (var clip in edit.Clips)
            {
                clip.Path = mp4;
                clip.MediaDuration = 2;
            }
        }
        catch { /* preview stays on the placeholder */ }
    }

    Control BuildBClip()
    {
        var col = new StackPanel { Spacing = 10, Margin = new Thickness(20) };
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var find = ui.Btn("Find clips", true);
        find.Click += (_, _) =>
        {
            foundClips = DesktopExport.PlanSample();
            featureNote = foundClips.Count == 0 ? "No clips found." : $"Found {foundClips.Count} Shorts.";
            Rebuild();
        };
        DockPanel.SetDock(find, Dock.Right);
        bar.Children.Add(find);
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        chips.Children.Add(ui.T("Find", 15));
        chips.Children.Add(ui.Chip("30–60 second", true));
        chips.Children.Add(ui.T("clips about", 15));
        chips.Children.Add(ui.Chip("peace in hard times", true));
        chips.Children.Add(ui.T("with", 15));
        chips.Children.Add(ui.Chip("Karaoke gold", true));
        chips.Children.Add(ui.T("captions", 15));
        bar.Children.Add(chips);
        col.Children.Add(ui.Pane(bar));
        if (featureNote.Length > 0) col.Children.Add(ui.T(featureNote, 12, ui.GoldText));
        int n = shell.Compact ? 2 : 4;
        if (foundClips.Count > 0) n = Math.Min(n, foundClips.Count);
        else if (!sampleMode)
        {
            col.Children.Add(ui.T(imported == null ? "Import a video, then find clips." : "Find clips in the imported video.", 13, ui.Text2));
            return new ScrollViewer { Content = col, Background = ui.Bg };
        }
        for (int i = 0; i < n; i++)
        {
            var x = foundClips.Count > 0
                ? (Title: foundClips[i].Title, Cap: foundClips[i].Caption, Score: foundClips[i].Score, Hook: foundClips[i].Score, Flow: foundClips[i].Score, Value: foundClips[i].Score, Dur: $"{foundClips[i].End - foundClips[i].Start:0}s", Scene: i, At: Timecode(foundClips[i].Start))
                : SampleData.Clips[i];
            var row = new DockPanel { Margin = new Thickness(12) };
            var thumb = ui.Thumb(x.Scene, 54, 96, 8);
            DockPanel.SetDock(thumb, Dock.Left);
            thumb.Margin = new Thickness(0, 0, 14, 0);
            var actions = new StackPanel { Spacing = 6 };
            DockPanel.SetDock(actions, Dock.Right);
            actions.Children.Add(ui.Btn("Preview"));
            actions.Children.Add(ui.Btn("Add to my Shorts", true));
            var ring = ui.T(x.Score.ToString(), 16, ui.GoldText, FontWeight.Bold);
            DockPanel.SetDock(ring, Dock.Right);
            ring.Margin = new Thickness(12, 0);
            ring.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(thumb);
            row.Children.Add(actions);
            row.Children.Add(ring);
            row.Children.Add(new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    ui.T(x.Title, 14, ui.Text, FontWeight.SemiBold),
                    ui.T("\"Peace isn't the absence of wind. Peace is the presence of the One who speaks to it…\"", 12.5, ui.Text2),
                    ui.T($"{x.Dur} · starts at {x.At}", 11.5, ui.Text2),
                },
            });
            col.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = ui.Surface,
                BorderBrush = i == 0 ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(i == 0 ? 2 : 1),
                Child = row,
            });
        }
        return new ScrollViewer { Content = col, Background = ui.Bg };
    }

    Control BuildBCap()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "170,*" : "240,*,270"), Margin = new Thickness(16) };
        var left = ui.Pane(LooksPane());
        Grid.SetColumn(left, 0);
        var mid = ui.Pane(ui.Viewer(2, true, true));
        Grid.SetColumn(mid, 1);
        mid.Margin = new Thickness(16, 0);
        grid.Children.Add(left);
        grid.Children.Add(mid);
        if (!shell.Compact)
        {
            var adj = new StackPanel { Spacing = 16, Margin = new Thickness(14) };
            adj.Children.Add(ui.T("Text size", 12.5));
            adj.Children.Add(new Border { Height = 4, Background = ui.Border, Child = new Border { Width = 140, Height = 4, Background = ui.Gold, HorizontalAlignment = HorizontalAlignment.Left } });
            adj.Children.Add(ui.T("Position", 12.5));
            var pos = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            pos.Children.Add(ui.Chip("Top")); pos.Children.Add(ui.Chip("Middle")); pos.Children.Add(ui.Chip("Bottom", true));
            adj.Children.Add(pos);
            adj.Children.Add(ui.T("Words on screen", 12.5));
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var n in new[] { "1", "2", "3", "4" }) words.Children.Add(ui.Chip(n, n == "3"));
            adj.Children.Add(words);
            adj.Children.Add(ui.T("Remove filler words", 12.5));
            var gen = ui.Btn("Generate captions", true);
            gen.Click += (_, _) => _ = GenerateCaptionsAsync();
            adj.Children.Add(gen);
            var clean = ui.Btn("Clean up speech");
            clean.Click += (_, _) => ApplyCleanup();
            adj.Children.Add(clean);
            var srt = ui.Btn("Export SRT");
            srt.Click += (_, _) => ExportCaptions();
            adj.Children.Add(srt);
            foreach (var cue in captionCues.Take(4))
                adj.Children.Add(ui.T($"{cue.Start:0.0}s  {cue.Text}", 11.5, ui.Text2));
            foreach (var cut in cleanupCuts.Take(3))
                adj.Children.Add(ui.T(cut.Reason, 11.5, ui.Text2));
            if (featureNote.Length > 0) adj.Children.Add(ui.T(featureNote, 12, ui.GoldText));
            var right = ui.Pane(Headed("Adjust", adj));
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
        }
        return grid;
    }

    Control Headed(string title, Control body)
    {
        var dock = new DockPanel();
        var hd = ui.Hd(title);
        DockPanel.SetDock(hd, Dock.Top);
        dock.Children.Add(hd);
        dock.Children.Add(body);
        return dock;
    }

    Control LooksPane()
    {
        var looks = new StackPanel { Spacing = 8, Margin = new Thickness(10) };
        for (int i = 0; i < SampleData.Presets.Length; i++)
        {
            var row = new DockPanel();
            var prev = new Border { Width = 84, Height = 44, Background = ui.B("#14120E"), Child = ui.T("BE STILL", 11, i == 0 ? ui.B("#FFD25A") : Brushes.White, FontWeight.ExtraBold) };
            DockPanel.SetDock(prev, Dock.Left);
            row.Children.Add(prev);
            var name = ui.T(SampleData.Presets[i], 12);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(10, 0);
            row.Children.Add(name);
            looks.Children.Add(new Border { CornerRadius = new CornerRadius(12), BorderBrush = i == 0 ? ui.Gold : ui.Border, BorderThickness = new Thickness(i == 0 ? 2 : 1), Child = row });
        }
        return Headed("Pick a look", looks);
    }

    Control BuildBExp()
    {
        var col = new StackPanel { Width = shell.Compact ? 600 : 760, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        col.Children.Add(ui.T("Where is this going?", shell.Compact ? 22 : 28, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        int i = 0;
        foreach (var d in DesktopShell.ExportDestinations)
        {
            var box = new Border
            {
                Margin = new Thickness(6),
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(14),
                Background = ui.Surface,
                BorderBrush = d.Selected ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(d.Selected ? 2 : 1),
                Child = new StackPanel { Children = { ui.T(d.Title, 14, ui.Text, FontWeight.SemiBold), ui.T(d.Detail, 12, ui.Text2) } },
            };
            Grid.SetColumn(box, i % 2);
            Grid.SetRow(box, i / 2);
            grid.Children.Add(box);
            i++;
        }
        col.Children.Add(grid);
        var foot = new DockPanel();
        var exp = ui.Btn(reframeVertical ? "Export 9:16" : "Export 4 Shorts", true);
        exp.Click += (_, _) => ExportTimeline();
        var reframe = ui.Btn(reframeVertical ? "Reframe 9:16 · on" : "Reframe 9:16");
        reframe.Click += (_, _) => { reframeVertical = !reframeVertical; featureNote = reframeVertical ? "Shorts export follows the face in a 9:16 crop." : ""; Rebuild(); };
        DockPanel.SetDock(exp, Dock.Right);
        DockPanel.SetDock(reframe, Dock.Right);
        reframe.Margin = new Thickness(0, 0, 8, 0);
        foot.Children.Add(exp);
        foot.Children.Add(reframe);
        foot.Children.Add(ui.T(macChrome ? "4 Shorts · about 180 MB · saves to Movies › V-Edit" : "4 Shorts · about 180 MB · saves to Videos › V-Edit", 13));
        col.Children.Add(ui.Pane(new Border { Padding = new Thickness(16, 12), Child = foot }));
        if (featureNote.Length > 0) col.Children.Add(ui.T(featureNote, 12, ui.GoldText));
        if (!shell.Compact) col.Children.Add(QueuePane());
        return new ScrollViewer { Content = col, Background = ui.Bg };
    }

    Control QueuePane()
    {
        var col = new StackPanel { Spacing = 12, Margin = new Thickness(10) };
        foreach (var q in SampleData.Queue)
        {
            col.Children.Add(ui.T(q.Name, 11.5));
            col.Children.Add(new Border { Height = 4, Background = ui.Border, Child = new Border { Width = Math.Max(4, q.Pct * 2), Height = 4, Background = q.Pct == 100 ? ui.B(ui.P.Success) : ui.Gold, HorizontalAlignment = HorizontalAlignment.Left } });
            col.Children.Add(ui.T(q.Status, 10.5, ui.Text2));
        }
        return ui.Pane(Headed("Exporting", col));
    }

    Control BuildA()
    {
        if (shell.Screen == DesktopScreen.Home) return BuildAHome();
        if (shell.Screen == DesktopScreen.Edit) return BuildAEdit();
        if (shell.Screen == DesktopScreen.AutoClip) return BuildAClip();
        if (shell.Screen == DesktopScreen.Captions) return BuildACap();
        if (shell.Screen == DesktopScreen.Calendar) return BuildCalendar();
        return BuildAExp();
    }

    Control BuildAHome()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "200,*" : "280,*") };
        var start = new StackPanel { Spacing = 8, Margin = new Thickness(20) };
        start.Children.Add(ui.T("Start", 20, ui.Text, FontWeight.SemiBold));
        start.Children.Add(ui.Btn("New project", true));
        var import = ui.Btn("Import a sermon…");
        import.Click += async (_, _) => await ChooseImportFile();
        start.Children.Add(import);
        start.Children.Add(ui.Btn("Open project…"));
        start.Children.Add(ui.T("Tip: drop a video anywhere on this page to start a project.", 11, ui.Text2));
        var left = ui.Pane(start);
        Grid.SetColumn(left, 0);
        var rightCol = new StackPanel { Margin = new Thickness(20) };
        if (featureNote.Length > 0) rightCol.Children.Add(ui.T(featureNote, 12, ui.GoldText));
        if (probing || imported != null) rightCol.Children.Add(ImportCard());
        if (ImportReady && !DesktopWhisper.Present)
            rightCol.Children.Add(DownloadModelButton());
        rightCol.Children.Add(RecentPane(compactThumbs: false));
        rightCol.Children.Add(ui.T("Start from a template", 15, ui.Text, FontWeight.SemiBold));
        var temps = new WrapPanel();
        foreach (var t in new[] { ("Sermon to Shorts", "Auto Clip, captions, 9:16"), ("Weekly recap", "16:9, music bed, titles"), ("Event invite", "30 s, square or 9:16"), ("Testimony", "Interview, lower thirds") })
        {
            temps.Children.Add(new Border
            {
                Width = 160,
                Margin = new Thickness(0, 12, 14, 0),
                Padding = new Thickness(12),
                Background = ui.Raised,
                BorderBrush = ui.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(ui.R.Card),
                Child = new StackPanel { Children = { ui.T(t.Item1, 12.5, ui.Text, FontWeight.SemiBold), ui.T(t.Item2, 11, ui.Text2) } },
            });
        }
        rightCol.Children.Add(temps);
        var right = ui.Pane(rightCol);
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    Control BuildAEdit()
    {
        var root = new Grid { RowDefinitions = new RowDefinitions($"*,{(shell.Compact ? 140 : 250)}") };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "36,*" : "236,*,*,270") };
        if (shell.Compact)
        {
            var rail = new StackPanel { Spacing = 14, Margin = new Thickness(0, 12, 0, 0) };
            rail.Children.Add(ui.T("▣", 16, ui.GoldText));
            top.Children.Add(rail);
            var prog = ui.Pane(ProgramPane());
            Grid.SetColumn(prog, 1);
            top.Children.Add(prog);
        }
        else
        {
            var media = ui.Pane(MediaBin());
            var source = ui.Pane(SourcePane());
            var program = ui.Pane(ProgramPane());
            var insp = ui.Pane(Inspector());
            Grid.SetColumn(source, 1);
            Grid.SetColumn(program, 2);
            Grid.SetColumn(insp, 3);
            top.Children.Add(media);
            top.Children.Add(source);
            top.Children.Add(program);
            top.Children.Add(insp);
        }
        var tl = ui.Pane(FullTimeline(false));
        Grid.SetRow(tl, 1);
        root.Children.Add(top);
        root.Children.Add(tl);
        return root;
    }

    Control MediaBin()
    {
        var col = new StackPanel();
        var hd = ui.Hd("Media");
        col.Children.Add(hd);
        if (sampleMode)
        {
            int i = 0;
            foreach (var m in SampleData.Media)
            {
                var row = new DockPanel { Margin = new Thickness(6, 2), Background = i == 1 ? ui.B("#1FF0D05A") : Brushes.Transparent };
                var th = ui.Thumb(m.Scene, 48, 27, 3);
                DockPanel.SetDock(th, Dock.Left);
                th.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(th);
                row.Children.Add(new StackPanel { Children = { ui.T(m.Name, 11.5), ui.T(m.Dur, 10, ui.Text2) } });
                col.Children.Add(row);
                i++;
            }
        }
        else if (imported != null)
        {
            var row = new DockPanel { Margin = new Thickness(6, 2) };
            var th = RecentThumb(new DesktopRecent { ThumbnailPath = imported.ThumbnailPath }, 48, 27);
            DockPanel.SetDock(th, Dock.Left);
            th.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(th);
            row.Children.Add(new StackPanel { Children = { ui.T(imported.Name, 11.5), ui.T(imported.DurationLabel, 10, ui.Text2) } });
            col.Children.Add(row);
        }
        else col.Children.Add(ui.T("No media yet.", 12, ui.Text2));
        return col;
    }

    Control SourcePane()
    {
        var d = new DockPanel();
        var hd = ui.Hd(sampleMode ? "Source · Sample" : "Source · " + ProjectTitle());
        DockPanel.SetDock(hd, Dock.Top);
        var tr = TransportBar();
        DockPanel.SetDock(tr, Dock.Bottom);
        d.Children.Add(hd);
        d.Children.Add(tr);
        d.Children.Add(Monitor(1, false, false));
        return d;
    }

    Control ProgramPane()
    {
        var d = new DockPanel();
        var hd = ui.Hd("Program · " + ProjectTitle());
        DockPanel.SetDock(hd, Dock.Top);
        var tr = TransportBar();
        DockPanel.SetDock(tr, Dock.Bottom);
        d.Children.Add(hd);
        d.Children.Add(tr);
        d.Children.Add(Monitor(0, true, false));
        return d;
    }

    Control Inspector()
    {
        var col = new StackPanel();
        col.Children.Add(ui.Hd("Effect Controls"));
        col.Children.Add(ui.T("B-roll sanctuary.mp4", 11, ui.Text2));
        foreach (var (l, v) in new[] { ("Position", "960, 540"), ("Scale", "112%"), ("Rotation", "0°"), ("Opacity", "100%"), ("Follow", "Face"), ("Volume", "−3.0 dB") })
        {
            var row = new DockPanel { Margin = new Thickness(10, 5) };
            var lab = ui.T(l, 11.5, ui.Text2);
            lab.Width = 86;
            DockPanel.SetDock(lab, Dock.Left);
            var val = ui.T(v, 11.5);
            DockPanel.SetDock(val, Dock.Right);
            row.Children.Add(lab);
            row.Children.Add(val);
            col.Children.Add(row);
        }
        return col;
    }

    Control FullTimeline(bool magnetic)
    {
        return new TimelineControl(edit, ui, slim: false);
    }

    Control BuildAClip()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("270,*") };
        var setup = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        setup.Children.Add(ui.T("LENGTH", 10.5, ui.Text2));
        var len = new WrapPanel();
        foreach (var c in new[] { "Auto", "Under 30 s", "30–60 s", "60–90 s" }) len.Children.Add(ui.Chip(c, c == "30–60 s"));
        setup.Children.Add(len);
        setup.Children.Add(ui.T("GENRE", 10.5, ui.Text2));
        var gen = new WrapPanel();
        foreach (var c in new[] { "Sermon", "Podcast", "Interview" }) gen.Children.Add(ui.Chip(c, c == "Sermon"));
        setup.Children.Add(gen);
        setup.Children.Add(ui.Btn("Find clips", true));
        setup.Children.Add(ui.T("Done: 12 clips in 3 min 10 s", 11, ui.Text2));
        var left = ui.Pane(Headed("Auto Clip setup", setup));
        var gallery = new WrapPanel { Margin = new Thickness(16) };
        for (int i = 0; i < SampleData.Clips.Length; i++)
            gallery.Children.Add(ClipCard(SampleData.Clips[i], 150, i == 0));
        var right = ui.Pane(Headed("12 clips · sorted by score", gallery));
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    Control ClipCard((string Title, string Cap, int Score, int Hook, int Flow, int Value, string Dur, int Scene, string At) x, double w, bool sel)
    {
        var h = Math.Round(w * 16 / 9);
        var thumb = ui.Thumb(x.Scene, w, h, ui.R.Card);
        if (sel) { thumb.BorderBrush = ui.Gold; thumb.BorderThickness = new Thickness(2); }
        return new StackPanel
        {
            Width = w,
            Margin = new Thickness(0, 0, 18, 18),
            Children =
            {
                thumb,
                ui.T(x.Title, 11.5, ui.Text, FontWeight.SemiBold),
                ui.T($"Hook {x.Hook} · Flow {x.Flow} · Value {x.Value}", 10, ui.Text2),
            },
        };
    }

    Control BuildACap()
    {
        var root = new Grid { RowDefinitions = new RowDefinitions("*,64") };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("330,*,300") };
        var tr = ui.Pane(Headed("Transcript", Transcript(false)));
        var prev = ui.Pane(ui.Viewer(2, true, true));
        var styleCol = new StackPanel();
        var genCap = ui.Btn("Generate captions", true);
        genCap.Click += (_, _) => _ = GenerateCaptionsAsync();
        var cleanCap = ui.Btn("Clean up speech");
        cleanCap.Click += (_, _) => ApplyCleanup();
        styleCol.Children.Add(genCap);
        styleCol.Children.Add(cleanCap);
        if (featureNote.Length > 0) styleCol.Children.Add(ui.T(featureNote, 12, ui.GoldText));
        styleCol.Children.Add(LooksPane());
        var style = ui.Pane(styleCol);
        Grid.SetColumn(prev, 1);
        Grid.SetColumn(style, 2);
        top.Children.Add(tr);
        top.Children.Add(prev);
        top.Children.Add(style);
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(10, 18) };
        int i = 0;
        foreach (var w in "When the storm doesn't stop you start to wonder if He's even in the boat".Split(' '))
        {
            words.Children.Add(new Border
            {
                Padding = new Thickness(7, 4),
                CornerRadius = new CornerRadius(3),
                Background = i == 2 ? ui.Gold : ui.Raised,
                Child = ui.T(w, 11, i == 2 ? ui.OnGold : ui.Text),
            });
            i++;
        }
        var strip = ui.Pane(words);
        Grid.SetRow(strip, 1);
        root.Children.Add(top);
        root.Children.Add(strip);
        return root;
    }

    Control BuildAExp()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("250,*,320") };
        var presets = new StackPanel { Margin = new Thickness(6) };
        int i = 0;
        foreach (var n in new[] { "YouTube 1080p", "Shorts and Reels 9:16", "Square 1:1", "Podcast audio", "ProRes master", "Custom…" })
        {
            presets.Children.Add(new Border
            {
                Padding = new Thickness(10, 8),
                CornerRadius = new CornerRadius(4),
                Background = i == 1 ? ui.B("#1FF0D05A") : Brushes.Transparent,
                Child = ui.T(n, 12, i == 1 ? ui.GoldText : ui.Text, i == 1 ? FontWeight.SemiBold : FontWeight.Normal),
            });
            i++;
        }
        var left = ui.Pane(Headed("Presets", presets));
        var midCol = new StackPanel();
        foreach (var (l, v) in new[] { ("Format", "H.264 MP4"), ("Resolution", "1080 × 1920"), ("Frame rate", "29.97 fps"), ("Bitrate", "12 Mbps VBR"), ("Audio", "AAC 320 kbps · −14 LUFS"), ("Captions", "Burn in · Karaoke gold"), ("Range", "6 selected Shorts"), ("Save to", macChrome ? "~/Movies/V-Edit" : "C:\\Users\\RyanN\\Videos\\V-Edit") })
        {
            var row = new DockPanel { Margin = new Thickness(10, 6) };
            var lab = ui.T(l, 12, ui.Text2); lab.Width = 120; DockPanel.SetDock(lab, Dock.Left);
            row.Children.Add(lab);
            row.Children.Add(ui.T(v, 12));
            midCol.Children.Add(row);
        }
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12) };
        btns.Children.Add(ui.Btn("Add to queue"));
        var exportNow = ui.Btn("Export now", true);
        exportNow.Click += (_, _) => ExportTimeline();
        btns.Children.Add(exportNow);
        var reframeNow = ui.Btn(reframeVertical ? "Reframe 9:16 · on" : "Reframe 9:16");
        reframeNow.Click += (_, _) => { reframeVertical = !reframeVertical; Rebuild(); };
        btns.Children.Add(reframeNow);
        if (featureNote.Length > 0) midCol.Children.Add(ui.T(featureNote, 12, ui.GoldText));
        midCol.Children.Add(btns);
        var mid = ui.Pane(Headed("Export settings", midCol));
        var right = QueuePane();
        Grid.SetColumn(mid, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(mid);
        grid.Children.Add(right);
        return grid;
    }

    Control BuildC()
    {
        if (shell.Screen == DesktopScreen.Home) return BuildCHome();
        if (shell.Screen == DesktopScreen.Edit) return BuildAEdit();
        if (shell.Screen == DesktopScreen.AutoClip) return BuildCClip();
        if (shell.Screen == DesktopScreen.Captions) return BuildACap();
        if (shell.Screen == DesktopScreen.Calendar) return BuildCalendar();
        return BuildCExp();
    }

    Control BuildCHome()
    {
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(8) };
        var hero = new DockPanel();
        if (!shell.Compact && imported == null && !probing)
        {
            var drop = DropZone("Drop a sermon here", 130);
            drop.Width = 300;
            DockPanel.SetDock(drop, Dock.Right);
            hero.Children.Add(drop);
        }
        var copy = new StackPanel { Spacing = 8 };
        copy.Children.Add(ui.T("Turn Sunday's sermon into Shorts", shell.Compact ? 20 : 28, ui.Text, FontWeight.Bold));
        copy.Children.Add(ui.T("Drop a video. V-Edit finds the best moments, captions them and ranks them by score.", 13, ui.Text2));
        var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var find = ui.Btn("Find clips", true);
        find.Click += (_, _) => shell.Show(DesktopScreen.AutoClip);
        acts.Children.Add(find);
        acts.Children.Add(ui.Btn("Edit a full video"));
        copy.Children.Add(acts);
        hero.Children.Add(copy);
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "*" : "*,340") };
        var heroPane = ui.Pane(new Border { Padding = new Thickness(20), Child = hero });
        top.Children.Add(heroPane);
        if (!shell.Compact)
        {
            var week = ui.Pane(Week());
            Grid.SetColumn(week, 1);
            week.Margin = new Thickness(8, 0, 0, 0);
            top.Children.Add(week);
        }
        if ((probing || imported != null) && !shell.Compact)
        {
            var importedPane = ImportCard();
            DockPanel.SetDock(importedPane, Dock.Right);
            hero.Children.Insert(0, importedPane);
        }
        var recent = RecentPane(compactThumbs: false);
        Grid.SetRow(recent, 1);
        recent.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(top);
        root.Children.Add(recent);
        return root;
    }

    Control Week()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*"), Margin = new Thickness(10) };
        string[] days = ["Thu 31", "Fri 1", "Sat 2", "Sun 3", "Mon 4", "Tue 5", "Wed 6"];
        var posts = new Dictionary<int, string> { [1] = "Storm clip", [3] = "Peace clip", [5] = "Mark 4:39" };
        for (int i = 0; i < 7; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(2),
                Padding = new Thickness(5),
                MinHeight = 58,
                CornerRadius = new CornerRadius(6),
                BorderBrush = i == 0 ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Children =
                    {
                        ui.T(days[i], 10, i == 0 ? ui.GoldText : ui.Text2, FontWeight.SemiBold),
                    },
                },
            };
            if (posts.TryGetValue(i, out var p))
                ((StackPanel)cell.Child!).Children.Add(new Border { Margin = new Thickness(0, 6, 0, 0), Background = ui.Gold, CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 2), Child = ui.T(p, 9.5, ui.OnGold) });
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return Headed("This week", grid);
    }

    Control BuildCClip()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "*" : "*,310"), Margin = new Thickness(8) };
        var left = new DockPanel();
        var chips = new WrapPanel { Margin = new Thickness(8) };
        foreach (var c in new[] { "30–60 s", "Sermon", "About: peace in hard times", "Karaoke gold", "Whole video" })
            chips.Children.Add(ui.Chip(c, c != "Whole video"));
        var chipPane = ui.Pane(chips);
        DockPanel.SetDock(chipPane, Dock.Top);
        left.Children.Add(chipPane);
        var gallery = new WrapPanel { Margin = new Thickness(14) };
        for (int i = 0; i < SampleData.Clips.Length; i++)
            gallery.Children.Add(ClipCard(SampleData.Clips[i], shell.Compact ? 120 : 140, i == 0));
        left.Children.Add(ui.Pane(gallery));
        grid.Children.Add(left);
        if (!shell.Compact)
        {
            var x = SampleData.Clips[0];
            var detail = new StackPanel { Spacing = 10, Margin = new Thickness(12) };
            detail.Children.Add(ui.Viewer(0, true, true));
            detail.Children.Add(ui.T(x.Title, 14, ui.Text, FontWeight.SemiBold));
            detail.Children.Add(ui.T($"Hook {x.Hook}  Flow {x.Flow}  Value {x.Value}", 12, ui.Text2));
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            acts.Children.Add(ui.Btn("Open in Edit"));
            acts.Children.Add(ui.Btn("Export", true));
            detail.Children.Add(acts);
            var right = ui.Pane(Headed("Clip 1 of 12", detail));
            Grid.SetColumn(right, 1);
            right.Margin = new Thickness(8, 0, 0, 0);
            grid.Children.Add(right);
        }
        return grid;
    }

    Control BuildCExp()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(shell.Compact ? "*" : "*,340"), Margin = new Thickness(8) };
        var dest = new WrapPanel { Margin = new Thickness(12) };
        foreach (var (a, b, on) in new[] { ("Shorts and Reels", "9:16 · 1080 × 1920 · 3 clips", true), ("YouTube", "16:9 · 1080p · full sermon", true), ("Square post", "1:1", false), ("Podcast audio", "MP3 · −16 LUFS", false) })
        {
            dest.Children.Add(new Border
            {
                Width = 240,
                Margin = new Thickness(5),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(10),
                Background = ui.Raised,
                BorderBrush = on ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(on ? 2 : 1),
                Child = new StackPanel { Children = { ui.T(a, 13, ui.Text, FontWeight.SemiBold), ui.T(b, 11.5, ui.Text2) } },
            });
        }
        grid.Children.Add(ui.Pane(Headed("Destinations", dest)));
        if (!shell.Compact)
        {
            var side = new StackPanel { Spacing = 8 };
            side.Children.Add(QueuePane());
            side.Children.Add(ui.Pane(ui.T("Post \"When the storm doesn't stop\" on Sun Jan 3, 9:00 AM ET", 12.5)));
            Grid.SetColumn(side, 1);
            side.Margin = new Thickness(8, 0, 0, 0);
            // wrap schedule text with gold on date - keep simple
            grid.Children.Add(side);
        }
        return grid;
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        bool cmd = macChrome ? e.KeyModifiers.HasFlag(KeyModifiers.Meta) : e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Space)
        {
            playback.Toggle();
            e.Handled = true;
            return;
        }
        if (cmd && e.Key == Key.Z)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) edit.Redo();
            else edit.Undo();
            e.Handled = true;
            return;
        }
        if (cmd && e.Key == Key.I)
        {
            _ = ChooseImportFile();
            e.Handled = true;
            return;
        }
        if (cmd && (e.Key == Key.Enter || e.Key == Key.Return) && shell.Layout == DesktopLayoutKind.GuidedScript)
        {
            if (shell.Screen != DesktopScreen.Export) shell.Next();
            e.Handled = true;
            return;
        }
        if (cmd && e.Key == Key.B && shell.Layout == DesktopLayoutKind.ClipFirstDesk)
        {
            sidebarCollapsed = !sidebarCollapsed;
            Rebuild();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && edit.SelectedId is { } id)
        {
            edit.RippleDelete(id);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.S && shell.Screen == DesktopScreen.Edit)
        {
            edit.Split(edit.Time);
            e.Handled = true;
            return;
        }
        if (!cmd) return;
        int n = e.Key switch
        {
            Key.D1 => 1, Key.D2 => 2, Key.D3 => 3, Key.D4 => 4, Key.D5 => 5, Key.D6 => 6, _ => 0,
        };
        if (n == 0) return;
        if (shell.Layout == DesktopLayoutKind.GuidedScript) shell.Show(DesktopTokens.ScreenOfStep(n - 1));
        else if (shell.Layout == DesktopLayoutKind.StudioPages)
            shell.Show(n switch { 2 => DesktopScreen.AutoClip, 3 => DesktopScreen.Edit, 4 => DesktopScreen.Captions, 5 => DesktopScreen.Export, _ => DesktopScreen.Home });
        else if (n == 6)
            shell.Show(DesktopScreen.Calendar);
        else if (n <= 5)
            shell.Show(n switch { 2 => DesktopScreen.AutoClip, 3 => DesktopScreen.Edit, 4 => DesktopScreen.Captions, 5 => DesktopScreen.Export, _ => DesktopScreen.Home });
        e.Handled = true;
    }

    void ShowTutorial()
    {
        var win = new Window
        {
            Title = "Choose a layout",
            Width = 760,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ui.Bg,
        };
        var col = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        col.Children.Add(ui.T("How do you want to edit?", 22, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(ui.T("You can change this later in Settings. Guided Script is recommended.", 13, ui.Text2));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        DesktopLayoutKind pick = DesktopLayoutKind.GuidedScript;
        foreach (var layout in new[] { DesktopLayoutKind.GuidedScript, DesktopLayoutKind.StudioPages, DesktopLayoutKind.ClipFirstDesk })
        {
            var card = new Border
            {
                Width = 220,
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(14),
                BorderBrush = layout == pick ? ui.Gold : ui.Border,
                BorderThickness = new Thickness(layout == pick ? 2 : 1),
                Background = ui.Surface,
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        ui.T(DesktopTokens.LayoutLetter(layout) + " · " + DesktopTokens.LayoutName(layout), 14, ui.Text, FontWeight.SemiBold),
                        ui.T(DesktopTokens.LayoutPitch(layout), 12, ui.Text2),
                    },
                },
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            var chosen = layout;
            card.PointerPressed += (_, _) =>
            {
                pick = chosen;
                shell.SelectLayout(chosen);
            };
            row.Children.Add(card);
        }
        col.Children.Add(row);
        var go = ui.Btn("Continue", true);
        go.Click += (_, _) =>
        {
            shell.SelectLayout(pick);
            win.Close();
            ShowLayoutTutorial(pick);
        };
        col.Children.Add(go);
        win.Content = col;
        openQueue.Block();
        win.ShowDialog(this);
        openQueue.Unblock();
    }

    void ShowLayoutTutorial(DesktopLayoutKind layout)
    {
        var win = new Window
        {
            Title = DesktopShell.TutorialTitle(layout),
            Width = 560,
            Height = 280,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ui.Bg,
        };
        var col = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        col.Children.Add(ui.T(DesktopShell.TutorialTitle(layout), 22, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(ui.T(DesktopShell.TutorialBody(layout), 14, ui.Text2));
        var done = ui.Btn("Start editing", true);
        done.Click += (_, _) =>
        {
            settings.TutorialDone = true;
            Persist();
            win.Close();
        };
        col.Children.Add(done);
        win.Content = col;
        openQueue.Block();
        win.ShowDialog(this);
        openQueue.Unblock();
    }

    public void ShowSettingsFromMenu() => ShowSettings();

    public void ShowAbout()
    {
        var win = new Window
        {
            Title = "About " + AppInfo.Name,
            Width = 420,
            Height = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ui.Bg,
        };
        var col = new StackPanel { Margin = new Thickness(24), Spacing = 10 };
        col.Children.Add(ui.T(AppInfo.Name, 22, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(ui.T("Version " + AppInfo.Version, 14, ui.Text2));
        col.Children.Add(ui.T("This Mac app includes FFmpeg 9.1 under the LGPL 2.1. Source and the license offer are at https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz. The license text ships in the app bundle.", 13, ui.Text2));
        var source = ui.Btn("FFmpeg source", false);
        source.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz") { UseShellExecute = true });
            }
            catch { }
        };
        col.Children.Add(source);
        var close = ui.Btn("OK", true);
        close.Click += (_, _) => win.Close();
        col.Children.Add(close);
        win.Content = col;
        win.ShowDialog(this);
    }

    void ShowMissingFfmpeg(Action? then = null)
    {
        var win = new Window
        {
            Title = "ffmpeg required",
            Width = 520,
            Height = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ui.Bg,
        };
        var col = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        col.Children.Add(ui.T("ffmpeg is missing", 22, ui.Text, FontWeight.SemiBold, ui.DisplayFont));
        col.Children.Add(ui.T(FfmpegLocator.MissingToolsMessage(), 13, ui.Text2));
        var close = ui.Btn("OK", true);
        close.Click += (_, _) => win.Close();
        col.Children.Add(close);
        win.Content = col;
        win.Closed += (_, _) => then?.Invoke();
        openQueue.Block();
        win.ShowDialog(this);
        openQueue.Unblock();
    }

    void ShowSettings()
    {
        var win = new Window { Title = "Settings", Width = 520, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = ui.Bg };
        var col = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        col.Children.Add(ui.T("Settings", 20, ui.Text, FontWeight.SemiBold));
        col.Children.Add(ui.T("Layout", 13, ui.Text2));
        foreach (var layout in Enum.GetValues<DesktopLayoutKind>())
        {
            var b = ui.Btn(DesktopTokens.LayoutName(layout), shell.Layout == layout);
            var chosen = layout;
            b.Click += (_, _) => { shell.SelectLayout(chosen); Persist(); win.Close(); };
            col.Children.Add(b);
        }
        col.Children.Add(ui.T("Theme", 13, ui.Text2));
        foreach (var theme in new[] { "Black & Gold", "Dark Theme", "Light Theme", "Colorful Theme", "Frosted Glass", "Stone", "Metals", "Nature" })
        {
            var b = ui.Btn(theme, shell.ThemeName == theme);
            var name = theme;
            b.Click += (_, _) => { shell.SetTheme(name); Persist(); Rebuild(); };
            col.Children.Add(b);
        }
        var mode = ui.Btn(shell.Mode == DesktopThemeMode.Dark ? "Switch to Light" : "Switch to Dark");
        mode.Click += (_, _) => { shell.SetMode(shell.Mode == DesktopThemeMode.Dark ? DesktopThemeMode.Light : DesktopThemeMode.Dark); Persist(); };
        col.Children.Add(mode);
        col.Children.Add(ui.T("Updates", 13, ui.Text2));
        var check = ui.Btn("Check for updates", true);
        check.Click += async (_, _) =>
        {
            updateNote = "Checking for updates…";
            try
            {
                pendingRelease = await DesktopUpdate.FetchAsync();
                if (pendingRelease == null) updateNote = "Could not read the published release.";
                else if (!DesktopUpdate.IsNewer(pendingRelease.Version, AppInfo.Version))
                    updateNote = $"{AppInfo.Name} {AppInfo.Version} is up to date.";
                else
                    updateNote = $"{AppInfo.Name} {pendingRelease.Version} is available. {pendingRelease.Notes}";
            }
            catch (Exception ex) { updateNote = "Update check failed: " + ex.Message; }
            win.Close();
            ShowSettings();
        };
        col.Children.Add(check);
        var apply = ui.Btn("Update now");
        apply.Click += async (_, _) =>
        {
            if (pendingRelease == null || !DesktopUpdate.IsNewer(pendingRelease.Version, AppInfo.Version))
            {
                updateNote = "Check for updates first.";
            }
            else if (!DesktopUpdate.CanApply(pendingRelease))
            {
                updateNote = "This release has no in-app package for this computer. The current install was not changed.";
            }
            else
            {
                updateNote = "Downloading the update…";
                var got = await DesktopUpdate.DownloadAsync(pendingRelease);
                if (!got.Ok) updateNote = got.Detail;
                else if (OperatingSystem.IsWindows())
                {
                    var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? "";
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(got.Path, DesktopUpdate.InstallerArguments(dir)) { UseShellExecute = true });
                    updateNote = "The installer is running. V-Edit will close so the update can finish.";
                }
                else updateNote = DesktopVelopack.Apply(got.Path);
            }
            win.Close();
            ShowSettings();
        };
        col.Children.Add(apply);
        if (updateNote.Length > 0) col.Children.Add(ui.T(updateNote, 12, ui.GoldText));
        var whisper = ui.Btn(DesktopWhisper.Present ? "Whisper model is ready" : "Download Whisper model");
        whisper.Click += async (_, _) =>
        {
            updateNote = "Downloading the Whisper model…";
            try
            {
                await DesktopWhisper.EnsureAsync(null, CancellationToken.None);
                updateNote = "Whisper model is ready. Generate captions on the Captions page.";
            }
            catch (Exception ex) { updateNote = "Whisper download failed: " + ex.Message; }
            win.Close();
            ShowSettings();
        };
        col.Children.Add(whisper);
        win.Content = new ScrollViewer { Content = col };
        win.ShowDialog(this);
    }
}
