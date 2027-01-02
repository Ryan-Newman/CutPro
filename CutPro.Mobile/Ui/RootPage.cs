using CutPro;

namespace CutPro.Mobile;

/// <summary>Shell for the three redesign directions. Screens live in RootPage.Screens.cs and update in place when the screen stays the same.</summary>
public sealed partial class RootPage : ContentPage
{
    public static AppViewModel Vm { get; private set; } = null!;
    readonly Grid root = new();
    readonly ContentView body = new();
    readonly ContentView tabs = new();
    readonly ContentView sheet = new();
    readonly PreviewHost preview = new();
    readonly TouchTimeline timeline = new();
    readonly EditorSession session = new();
    bool built;
    AppScreen shown = (AppScreen)(-1);
    MobileLayoutKind shownLayout;
    ThemeMode shownMode;
    Label? feedTitle;
    Label? feedMeta;

    public RootPage()
    {
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);
        UiGuard.Present = ex => _ = ShowFriendlyError(ex);
        Vm = new AppViewModel(ThemeService.Store);
        Vm.Changed += OnVmChanged;
        ThemeService.Store.Changed += OnVmChanged;
        preview.TimeChanged += t =>
        {
            if (!Vm.Playing) return;
            Vm.Time = t;
        };
        timeline.Selected += id => UiGuard.Run(() => { Vm.SelectedClipId = id; Rebuild(); });
        timeline.Seeked += t => UiGuard.Run(() => { Vm.Time = t; preview.Bind(Vm.Project, Vm.Time, Vm.Playing); });
        timeline.Edited += () => UiGuard.Run(Rebuild);
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.Add(body, 0, 0);
        root.Add(tabs, 0, 1);
        var overlay = new Grid();
        overlay.Add(root);
        overlay.Add(sheet);
        Content = overlay;
        Loaded += async (_, _) =>
        {
            if (built) return;
            built = true;
            try
            {
            try { await SampleMedia.EnsureAsync(); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "sample-media-error.txt"), ex.ToString()); }
            await FrameLibrary.PeaksAsync();
            if (ShotRunner.Smoke || ShotRunner.ImportSmoke)
            {
                await ShotRunner.EnsureRealClipAsync();
                if (ShotRunner.ImportSmoke) ShotRunner.WriteBlankLibrary();
                else ShotRunner.WriteEmptyLibrary();
                session.LoadLibrary();
                Vm.Library.Clear();
                Vm.Library.AddRange(session.Library);
                if (session.Library.Count > 0) Vm.Project = session.Project;
                ShotRunner.Attach(this);
            }
            else
            {
                session.LoadLibrary();
                if (ShotRunner.Active) { Vm.SeedSampleLibrary(); ShotRunner.Attach(this); }
                else if (session.Library.Count > 0)
                {
                    Vm.Library.Clear();
                    Vm.Library.AddRange(session.Library);
                    Vm.Project = session.Project;
                }
                else
                {
                    Vm.Library.Clear();
                    Vm.Project = new MobileProject { Name = "Untitled" };
                }
            }
            foreach (var project in Vm.Library) AttachSample(project);
            AttachSample(Vm.Project);
            foreach (var project in Vm.Library.Append(Vm.Project).Distinct())
            {
                foreach (var media in project.Media.Where(m => m.Kind == MobileMediaKind.Video && File.Exists(m.Path) && !SampleMedia.IsSample(m.Path)))
                    await PlatformMedia.EnsureFramesAsync(media, Path.Combine(FileSystem.AppDataDirectory, "CutPro", "thumbs"));
            }
            await FrameLibrary.PeaksForAsync(Vm.Project);
            Rebuild();
            await ShotRunner.RunIfRequested(this);
            await ExportCheck.RunIfRequested();
            }
            catch (Exception ex)
            {
                UiGuard.Report(ex);
                ShowBuildError();
            }
        };
    }

    void OnVmChanged()
    {
        UiGuard.Run(() =>
        {
            if (built && Vm.Screen == shown && Vm.Layout == shownLayout && Vm.Mode == shownMode && Vm.Screen == AppScreen.Results && feedTitle != null)
            {
                RefreshFeed();
                return;
            }
            Rebuild();
        });
    }

    public void Rebuild()
    {
        try { RebuildCore(); }
        catch (Exception ex)
        {
            UiGuard.Report(ex);
            ShowBuildError();
        }
    }

    void RebuildCore()
    {
        ThemeService.Apply();
        var pal = ThemeService.Pal;
        BackgroundColor = ThemeService.C(pal.Bg);
        shown = Vm.Screen;
        shownLayout = Vm.Layout;
        shownMode = Vm.Mode;
        bool emptyClipsTab = Vm.Screen == AppScreen.Results && Vm.CurrentShort() == null && !Vm.ClipsPushed;
        bool hideTabs = Vm.Screen is AppScreen.Editor or AppScreen.Timeline or AppScreen.Picker
            or AppScreen.ClipSetup or AppScreen.Processing or AppScreen.Captions or AppScreen.Export
            || Vm.Screen == AppScreen.Results && !emptyClipsTab
            || !Vm.Store.FirstRunDone && !ShotRunner.Active;
        tabs.IsVisible = !hideTabs && !Vm.SheetOpen;
        tabs.Content = BuildTabs();
        Detach(preview);
        Detach(timeline);
        if (!Vm.Store.FirstRunDone && !ShotRunner.Active)
            body.Content = BuildOnboarding();
        else
            body.Content = Vm.Screen switch
            {
                AppScreen.Picker => BuildImport(),
                AppScreen.Editor => BuildEditor(),
                AppScreen.Timeline => BuildTimelineEditor(),
                AppScreen.Captions => BuildEditor(),
                AppScreen.ClipSetup => BuildImport(),
                AppScreen.Processing => BuildProcessing(),
                AppScreen.Results => BuildResults(),
                AppScreen.Export => BuildEditor(),
                AppScreen.Settings => BuildSettings(),
                AppScreen.Calendar => BuildCalendar(),
                AppScreen.Projects => BuildProjects(),
                AppScreen.Search => BuildSearch(),
                _ => BuildHome(),
            };
        sheet.IsVisible = Vm.SheetOpen;
        sheet.Content = Vm.SheetOpen ? BuildSheet() : null;
        SemanticProperties.SetDescription(this, $"V-Edit {DesignTokens.LayoutName(Vm.Layout)}");
        if (!ThemeService.ReduceMotion && body.Content != null)
            _ = body.Content.FadeTo(1, ThemeService.MotionMs(DesignTokens.Motion(Vm.Layout)[0].Name));
    }

    void RefreshFeed()
    {
        var s = Vm.CurrentShort();
        if (s == null || feedTitle == null) return;
        feedTitle.Text = s.Title;
        if (feedMeta != null) feedMeta.Text = $"{Fmt(s.Duration)} · from {Timecode(s.Start)}";
    }

    static void Detach(View view)
    {
        switch (view.Parent)
        {
            case Layout layout:
                layout.Remove(view);
                break;
            case ContentView host when host.Content == view:
                host.Content = null;
                break;
            case Border border when border.Content == view:
                border.Content = null;
                break;
        }
    }

    View BuildTabs()
    {
        var pal = ThemeService.Pal;
        if (Vm.Layout == MobileLayoutKind.GoldGlass)
            return GlassTabs();
        var names = Vm.Tabs;
        var g = new Grid { BackgroundColor = ThemeService.C(Vm.Layout == MobileLayoutKind.ClipFeed ? pal.Bg : pal.Surface), Padding = new Thickness(6, 8, 6, 16) };
        for (int i = 0; i < names.Length; i++) g.ColumnDefinitions.Add(Star());
        if (Vm.Layout == MobileLayoutKind.StudioBar)
        {
            g.ColumnDefinitions.Insert(2, Star());
        }
        int col = 0;
        for (int i = 0; i < names.Length; i++)
        {
            if (Vm.Layout == MobileLayoutKind.StudioBar && i == 2)
            {
                g.Add(GoldBtn("+", () => Vm.Go(AppScreen.Picker)), col, 0);
                col++;
            }
            string label = names[i];
            bool on = TabActive(label);
            var item = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, MinimumHeightRequest = 44 };
            item.Add(Icon(TabIcon(label), on ? pal.GoldText : pal.Text2, 19));
            item.Add(Lbl(label, 11, on ? 700 : 500, on ? pal.GoldText : pal.Text2));
            BindTap(item, () => { Haptics.Play(HapticKind.Selection); OnTab(label); });
            SemanticProperties.SetDescription(item, label);
            g.Add(item, col, 0);
            col++;
        }
        return g;
    }

    View GlassTabs()
    {
        var pal = ThemeService.Pal;
        var row = new Grid { Padding = new Thickness(14, 0, 14, 18), ColumnDefinitions = { Star(), AutoCol() }, ColumnSpacing = 8 };
        var bar = new Border
        {
            BackgroundColor = ThemeService.Store.ReduceTransparency ? ThemeService.C(pal.Surface) : Color.FromRgba(26, 23, 19, 200),
            Stroke = ThemeService.C(pal.Border),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
            Padding = 6,
        };
        var icons = new Grid();
        string[] names = Vm.Tabs;
        for (int i = 0; i < names.Length; i++) icons.ColumnDefinitions.Add(Star());
        for (int i = 0; i < names.Length; i++)
        {
            string label = names[i];
            bool on = TabActive(label);
            var hit = new Border
            {
                WidthRequest = 44, HeightRequest = 44,
                BackgroundColor = on ? ThemeService.C(pal.Gold).WithAlpha(0.2f) : Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
                Content = Icon(TabIcon(label), on ? pal.GoldText : pal.Text, 19),
            };
            ((View)hit.Content).HorizontalOptions = LayoutOptions.Center;
            ((View)hit.Content).VerticalOptions = LayoutOptions.Center;
            BindTap(hit, () => { Haptics.Play(HapticKind.Selection); OnTab(label); });
            SemanticProperties.SetDescription(hit, label);
            icons.Add(hit, i, 0);
        }
        bar.Content = icons;
        row.Add(bar, 0, 0);
        var plus = new Border
        {
            WidthRequest = 46, HeightRequest = 46,
            BackgroundColor = ThemeService.C(pal.Gold),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 23 },
            Content = Icon("plus", pal.OnGold, 22),
        };
        ((View)plus.Content).HorizontalOptions = LayoutOptions.Center;
        ((View)plus.Content).VerticalOptions = LayoutOptions.Center;
        BindTap(plus, () => _ = ImportFromLibrary());
        SemanticProperties.SetDescription(plus, "New project");
        row.Add(plus, 1, 0);
        return row;
    }

    void OnTab(string label)
    {
        if (label is "Create" or "Home" or "Projects") Vm.Go(label == "Projects" ? AppScreen.Projects : AppScreen.Home);
        else if (label is "Clips") { Vm.ClipsPushed = false; Vm.ShowGrid = Vm.Layout != MobileLayoutKind.ClipFeed; Vm.Go(AppScreen.Results); }
        else if (label is "Calendar") Vm.Go(AppScreen.Calendar);
        else if (label is "Templates") Vm.Go(AppScreen.Picker);
        else Vm.Go(AppScreen.Settings);
    }

    bool TabActive(string label) => label switch
    {
        "Create" or "Home" => Vm.Screen == AppScreen.Home,
        "Projects" => Vm.Screen is AppScreen.Home or AppScreen.Projects,
        "Clips" => Vm.Screen == AppScreen.Results,
        "Calendar" => Vm.Screen == AppScreen.Calendar,
        "Templates" => Vm.Screen == AppScreen.Picker,
        "Me" => Vm.Screen == AppScreen.Settings,
        _ => false,
    };

    static string TabIcon(string label) => label switch
    {
        "Create" => "spark",
        "Home" => "home",
        "Projects" => "home",
        "Clips" => "film",
        "Calendar" => "cal",
        "Templates" => "layers",
        _ => "user",
    };

    public Task ImportFromLibrary() => ImportVideoAsync(files: false);
    public Task ImportFromFiles() => ImportVideoAsync(files: true);

    public async Task ImportVideoAsync(bool files, string? injected = null)
    {
        try
        {
            string? picked = injected ?? (files ? await VideoImport.PickFileAsync() : await VideoImport.PickLibraryAsync());
            if (string.IsNullOrWhiteSpace(picked) || !File.Exists(picked)) return;
            ShowImportProgress(0);
            string name = Path.GetFileNameWithoutExtension(picked);
            if (string.IsNullOrWhiteSpace(name) || name.Length > 40) name = "Untitled";
            session.BeginProject(name);
            var progress = new Progress<double>(ShowImportProgress);
            await session.ImportAsync(picked, progress);
            await FrameLibrary.PeaksForAsync(session.Project);
            session.Save();
            Vm.Library.Clear();
            Vm.Library.AddRange(session.Library);
            Vm.Project = session.Project;
            Vm.Go(AppScreen.ClipSetup);
        }
        catch (Exception ex) { await ShowError("Import", ex); }
        finally { HideImportProgress(); }
    }

    void ShowImportProgress(double fraction)
    {
        var pal = ThemeService.Pal;
        var bar = new ProgressBar { Progress = fraction, ProgressColor = ThemeService.C(pal.Gold), WidthRequest = 220 };
        sheet.IsVisible = true;
        sheet.Content = new Grid
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 140),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 10,
                    Padding = 20,
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        Lbl("Copying video", 17, 750, pal.Text),
                        bar,
                        Lbl($"{fraction * 100:0}%", 13, 500, pal.Text2),
                    }
                }
            }
        };
    }

    void HideImportProgress()
    {
        if (Vm.SheetOpen) return;
        sheet.IsVisible = false;
        sheet.Content = null;
    }

    async Task ImportRoll() => await ImportFromLibrary();

    async Task ImportFiles() => await ImportFromFiles();

    async Task GenerateCaptions()
    {
        try
        {
            session.Project = Vm.Project;
            await session.TranscribeAsync(null);
            Vm.Project = session.Project;
            Haptics.Play(HapticKind.Success);
            Rebuild();
        }
        catch (Exception ex)
        {
            Haptics.Play(HapticKind.Error);
            await ShowError("Captions", ex);
        }
    }

    async Task RunAutoClip()
    {
        Vm.Go(AppScreen.Processing);
        Vm.ClipProgress.Fraction = 0.1;
        Vm.ClipProgress.Found.Clear();
        Rebuild();
        try
        {
            session.Project = Vm.Project;
            if (!string.IsNullOrWhiteSpace(Vm.ClipPrompt))
                Vm.ClipRequest.Prompt = Vm.ClipPrompt;
            if (Vm.Project.Words.Count == 0)
            {
                try { await session.TranscribeAsync(new Progress<double>(p => { Vm.ClipProgress.Fraction = 0.1 + p * 0.4; })); }
                catch { AppViewModel.SeedTranscript(Vm.Project); }
            }
            Vm.ClipProgress.Fraction = 0.62;
            var words = MobileAutoClip.WordsOf(Vm.Project);
            var planned = MobileAutoClip.Plan(words, Math.Max(Vm.Project.Duration, 60), Vm.ClipRequest);
            foreach (var s in planned)
            {
                Vm.ClipProgress.Found.Add(s);
                Rebuild();
                await Task.Delay(ThemeService.ReduceMotion ? 1 : 60);
            }
            Vm.Project.Shorts = planned;
            if (Vm.ClipRequest.FaceReframe) await session.AutoReframeAsync();
            Vm.ClipProgress.Fraction = 1;
            if (Vm.NotifyWhenDone)
                await Notify.ReadyAsync("Your Shorts are ready", planned.Count + " clips scored on this phone.");
            Haptics.Play(HapticKind.Success);
            Vm.Store.FirstRunDone = true;
            Vm.Go(AppScreen.Results);
        }
        catch (Exception ex)
        {
            Haptics.Play(HapticKind.Error);
            await ShowError("Auto Clip", ex);
            Vm.Go(AppScreen.Home);
        }
    }

    async Task ExportNow()
    {
        try
        {
            session.Project = Vm.Project;
            Vm.Project.Fps = Vm.ExportFps;
            Vm.LastExport = await session.ExportAsync(null);
            if (Vm.SaveToPhotos) await PlatformExport.SaveToLibraryAsync(Vm.LastExport);
            Haptics.Play(HapticKind.Success);
            await DisplayAlert("Export", BurnLine() + ". Saved on this device. No watermark.", "OK");
        }
        catch (Exception ex)
        {
            Haptics.Play(HapticKind.Error);
            await ShowError("Export", ex);
        }
    }

    string BurnLine() => Vm.Project.BurnCaptions ? "Captions and titles burned in" : "Captions left off this export";

    async Task PostNow()
    {
        try
        {
            session.Project = Vm.Project;
            Vm.LastExport ??= await session.ExportAsync(null);
            var caption = string.IsNullOrWhiteSpace(Vm.PostCaption)
                ? (Vm.CurrentShort()?.Title ?? Vm.Project.Name) + " #sermon #faith"
                : Vm.PostCaption;
            var targets = new List<string>();
            if (Vm.PostYouTube) targets.Add("youtube");
            if (Vm.PostTikTok) targets.Add("tiktok");
            if (Vm.PostInstagram) targets.Add("instagram");
            if (Vm.PostFacebook) targets.Add("facebook");
            if (targets.Count == 0)
            {
                await Share.Default.RequestAsync(new ShareFileRequest { Title = "Share V-Edit video", File = new ShareFile(Vm.LastExport) });
                return;
            }
            var links = new List<string>();
            foreach (var id in targets)
            {
                var account = MobileAccounts.Get(id);
                if (!account.Connected)
                {
                    Haptics.Play(HapticKind.Warning);
                    await DisplayAlert("Post", "Connect " + MobilePublish.PlatformName(id) + " in Me before posting.", "OK");
                    return;
                }
                links.Add(await MobilePublish.UploadAsync(account, Vm.LastExport, caption, Vm.CurrentShort()?.Title ?? Vm.Project.Name, null, CancellationToken.None));
            }
            Haptics.Play(HapticKind.Success);
            await DisplayAlert("Posted", string.Join("\n", links), "OK");
        }
        catch (Exception ex)
        {
            Haptics.Play(HapticKind.Error);
            await ShowError("Post", ex);
        }
    }

    async Task ShowFriendlyError(Exception ex)
    {
        try { await DisplayAlert("Something went wrong", "That tap didn't finish. You can keep using V-Edit.", "OK"); }
        catch { }
        _ = ex;
    }

    void ShowBuildError()
    {
        var pal = ThemeService.Pal;
        var stack = new VerticalStackLayout
        {
            Padding = 24,
            Spacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                Lbl("Something went wrong", 22, 800, pal.Text),
                Lbl("This screen didn't open. Go back and try again.", 15, 400, pal.Text2),
                GoldBtn("Back to home", () => Vm.Go(AppScreen.Home)),
            }
        };
        body.Content = stack;
        tabs.IsVisible = true;
    }

    void BindTap(View view, Action action)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => UiGuard.Run(action);
        view.GestureRecognizers.Add(tap);
    }

    async Task ShowError(string title, Exception ex)
    {
        string plain = ex is InvalidOperationException or FileNotFoundException
            ? ex.Message
            : "That didn't finish. Check the video and try again.";
        bool retry = await DisplayAlert(title, plain, "Try again", "Close");
        if (retry && title == "Export") await ExportNow();
        else if (retry && title == "Post") await PostNow();
        else if (retry && title == "Auto Clip") await RunAutoClip();
    }

    async Task Reframe()
    {
        session.Project = Vm.Project;
        await session.AutoReframeAsync();
        Rebuild();
    }

    async Task CleanSpeech()
    {
        var words = Vm.Project.Words.Select(w => new CleanWord(w.Text, w.Start, w.End)).ToList();
        var cuts = SpeechCleanup.Plan(words, 0.6, 0.08, false);
        Vm.Edit(p =>
        {
            foreach (var c in cuts.OrderByDescending(x => x.Start))
                MobileTranscript.CutRange(p, c.Start, c.End);
        });
        await Task.CompletedTask;
    }

    void Split()
    {
        Vm.Edit(p => MobileTimeline.Split(p, Vm.Time));
        Haptics.Play(HapticKind.Split);
    }

    void DeleteSel()
    {
        if (Vm.SelectedClipId == null) return;
        Vm.Edit(p => MobileTimeline.Remove(p, Vm.SelectedClipId));
    }

    void OpenShort(MobileShort s)
    {
        Vm.Time = 0;
        Vm.TimelineMode = false;
        Vm.Go(AppScreen.Editor);
    }

    VerticalStackLayout Col(Palette pal) => new()
    {
        Spacing = DesignTokens.Spacing(Vm.Layout)[Math.Min(1, DesignTokens.Spacing(Vm.Layout).Count - 1)],
        Padding = DesignTokens.ScreenMargin(Vm.Layout),
        BackgroundColor = ThemeService.C(pal.Bg),
    };

    static ScrollView Scroll(View v) => new() { Content = v, Padding = new Thickness(0, 0, 0, 12) };
    static ColumnDefinition Star() => new(GridLength.Star);
    static ColumnDefinition AutoCol() => new(GridLength.Auto);
    static RowDefinition Auto() => new(GridLength.Auto);
    static RowDefinition StarRow() => new(GridLength.Star);

    Label Lbl(string text, double size, int weight, string hex)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = weight >= 700 ? FontAttributes.Bold : FontAttributes.None,
            TextColor = ThemeService.C(hex),
            LineBreakMode = LineBreakMode.WordWrap,
        };
        string font = ThemeService.Font(weight);
        if (!string.IsNullOrEmpty(font)) label.FontFamily = font;
        return label;
    }

    View Wordmark() => new Label
    {
        Text = "V-Edit",
        FontFamily = DesignTokens.WordmarkFont,
        FontSize = DesignTokens.TypeSize(MobileLayoutKind.ClipFeed, "Wordmark"),
        TextColor = ThemeService.C(ThemeService.Pal.GoldText),
        FontAttributes = FontAttributes.Bold,
    };

    View TopBar(View left, View? title = null, View? right = null)
    {
        var g = new Grid { ColumnDefinitions = { AutoCol(), Star(), AutoCol() }, Padding = new Thickness(0, 4, 0, 8) };
        g.Add(left, 0);
        if (title != null) { title.HorizontalOptions = LayoutOptions.Center; g.Add(title, 1); }
        if (right != null) { right.HorizontalOptions = LayoutOptions.End; g.Add(right, 2); }
        return g;
    }

    View GoldBtn(string text, Action click) => Btn(text, true, click);
    View GoldBtn(string text, Func<Task> click) => Btn(text, true, click);
    View GhostBtn(string text, Action click) => Btn(text, false, click);
    View GhostBtn(string text, Func<Task> click) => Btn(text, false, click);

    View Btn(string text, bool gold, Delegate click)
    {
        var pal = ThemeService.Pal;
        double radius = DesignTokens.RadiusControl(Vm.Layout);
        var b = new Button
        {
            Text = text,
            BackgroundColor = ThemeService.C(gold ? pal.Gold : pal.Raised),
            TextColor = ThemeService.C(gold ? pal.OnGold : pal.Text),
            BorderColor = ThemeService.C(gold ? pal.Gold : pal.Border),
            BorderWidth = gold ? 0 : 1,
            CornerRadius = (int)Math.Min(radius, 28),
            HeightRequest = Math.Max(44, DesignTokens.PrimaryButtonHeight(Vm.Layout)),
            FontSize = 15,
            MinimumHeightRequest = DeviceInfo.Platform == DevicePlatform.Android ? 48 : 44,
        };
        string font = ThemeService.Font(700);
        if (!string.IsNullOrEmpty(font)) b.FontFamily = font;
        b.Clicked += async (_, _) =>
        {
            await UiGuard.RunAsync(async () =>
            {
                if (click is Func<Task> f) await f();
                else if (click is Action a) a();
            });
        };
        SemanticProperties.SetDescription(b, text);
        return b;
    }

    View GoldPill(string text, Action click)
    {
        var pal = ThemeService.Pal;
        var b = new Button { Text = text, BackgroundColor = ThemeService.C(pal.Gold), TextColor = ThemeService.C(pal.OnGold), CornerRadius = 16, HeightRequest = 44, MinimumWidthRequest = 72, FontSize = 13, FontAttributes = FontAttributes.Bold, Padding = new Thickness(12, 0) };
        b.Clicked += (_, _) => UiGuard.Run(click);
        return b;
    }

    View IconBtn(string name, Action click, string? hex = null)
    {
        var v = Icon(name, hex ?? ThemeService.Pal.Text, 18);
        BindTap(v, click);
        SemanticProperties.SetDescription(v, name);
        v.MinimumWidthRequest = 44; v.MinimumHeightRequest = 44;
        return v;
    }

    View Icon(string name, string hex, double size) => new StrokeIcon(name, ThemeService.C(hex), size, fill: name == "heart" && hex == DesignTokens.VideoGold);

    View Link(string text, Action click)
    {
        var l = Lbl(text, 13, 600, ThemeService.Pal.GoldText);
        BindTap(l, click);
        l.MinimumHeightRequest = 44;
        SemanticProperties.SetDescription(l, text);
        return l;
    }

    View RowBetween(View a, View b)
    {
        var g = new Grid { ColumnDefinitions = { Star(), AutoCol() } };
        g.Add(a, 0); g.Add(b, 1); return g;
    }

    View Chips(string[] items, int on, Action<int>? pick = null, bool onVideo = false)
    {
        var pal = ThemeService.Pal;
        var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            bool sel = i == on;
            var chip = new Border
            {
                Padding = new Thickness(10, 8),
                Margin = 3,
                MinimumHeightRequest = 44,
                BackgroundColor = onVideo ? Color.FromRgba(255, 255, 255, 41) : ThemeService.C(sel ? pal.Gold : pal.Raised),
                Stroke = onVideo ? Colors.Transparent : ThemeService.C(sel ? pal.Gold : pal.Border),
                StrokeThickness = onVideo ? 0 : 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusControl(Vm.Layout) },
                Content = Lbl(items[i], 13, 600, onVideo ? DesignTokens.VideoWhite : sel ? pal.OnGold : pal.Text),
            };
            if (pick != null)
            {
                BindTap(chip, () => { pick(k); Haptics.Play(HapticKind.Selection); });
            }
            SemanticProperties.SetDescription(chip, items[i] + (sel ? ", selected" : ""));
            row.Add(chip);
        }
        return row;
    }

    View Seg(string[] items, int on, Action<int>? pick = null)
    {
        var pal = ThemeService.Pal;
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Raised), Padding = 3 };
        for (int i = 0; i < items.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            var cell = new Border
            {
                BackgroundColor = i == on ? ThemeService.C(pal.Gold) : Colors.Transparent,
                Padding = 8,
                MinimumHeightRequest = 44,
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)Math.Min(DesignTokens.RadiusControl(Vm.Layout), 16) },
                Content = Lbl(items[i], 13, 700, i == on ? pal.OnGold : pal.Text),
            };
            ((Label)cell.Content).HorizontalTextAlignment = TextAlignment.Center;
            if (pick != null)
            {
                BindTap(cell, () => { pick(k); Haptics.Play(HapticKind.Selection); Rebuild(); });
            }
            g.Add(cell, i);
        }
        return g;
    }

    View Thumb(int k, double w, double h, string? path = null)
    {
        bool sample = FrameLibrary.UsesSampleArt(Vm.Project);
        var source = FrameLibrary.Poster(k, path, allowSample: sample);
        View face;
        if (source != null)
        {
            face = new Image
            {
                Source = source,
                Aspect = Aspect.AspectFill,
                BackgroundColor = ThemeService.C(ThemeService.Pal.Raised),
            };
        }
        else
        {
            face = new Grid
            {
                BackgroundColor = ThemeService.C(ThemeService.Pal.Raised),
                Children = { Icon("film", ThemeService.Pal.Text2, 22) },
            };
            ((View)((Grid)face).Children[0]).HorizontalOptions = LayoutOptions.Center;
            ((View)((Grid)face).Children[0]).VerticalOptions = LayoutOptions.Center;
        }
        var box = new Border
        {
            StrokeThickness = 0,
            Padding = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusClip(Vm.Layout) },
            Content = face,
        };
        if (w > 0) box.WidthRequest = w;
        if (h > 0) box.HeightRequest = h;
        return box;
    }

    View Filmstrip(int frames = 7)
    {
        var row = new Grid { HeightRequest = DesignTokens.TrackHeight(Vm.Layout), ColumnSpacing = 1 };
        for (int i = 0; i < frames; i++)
        {
            row.ColumnDefinitions.Add(Star());
            var source = FrameLibrary.FilmFrame(Vm.Project, i, frames);
            View cell = source != null
                ? new Image { Source = source, Aspect = Aspect.AspectFill, HeightRequest = DesignTokens.TrackHeight(Vm.Layout) }
                : new Grid { BackgroundColor = ThemeService.C(ThemeService.Pal.Raised), Children = { Icon("film", ThemeService.Pal.Text2, 14) } };
            row.Add(cell, i, 0);
        }
        return row;
    }

    View Ring(double frac, double size, string? label = null, bool onVideo = false)
    {
        var pal = ThemeService.Pal;
        var color = onVideo ? ThemeService.C(DesignTokens.VideoGold) : ThemeService.C(pal.Gold);
        var track = onVideo ? Color.FromRgba(255, 255, 255, 71) : ThemeService.C(pal.Border);
        var text = onVideo ? Colors.White : ThemeService.C(pal.Text);
        double stroke = Vm.Layout == MobileLayoutKind.GoldGlass && size >= 80 ? 7 : Vm.Layout == MobileLayoutKind.StudioBar ? 3 : 4;
        return new ScoreRing(frac, size, label ?? $"{frac * 100:0}", color, track, text, (float)stroke);
    }

    static bool Compact
    {
        get
        {
            try { return DeviceDisplay.MainDisplayInfo.Height / Math.Max(1, DeviceDisplay.MainDisplayInfo.Density) < 740; }
            catch { return false; }
        }
    }

    static void AttachSample(MobileProject project)
    {
        foreach (var media in project.Media)
        {
            // Only the seeded demo library has an empty path. A user import keeps its own file.
            if (string.IsNullOrWhiteSpace(media.Path))
                media.Path = SampleMedia.VideoPath;
        }
    }

    View ToggleRow(string label, bool on, Action<bool> set)
    {
        var pal = ThemeService.Pal;
        var sw = new Switch { IsToggled = on, OnColor = ThemeService.C(pal.Gold) };
        sw.Toggled += (_, e) => UiGuard.Run(() => set(e.Value));
        var row = RowBetween(Lbl(label, 15, 400, pal.Text), sw);
        row.MinimumHeightRequest = 44;
        return row;
    }

    View Handle() => new BoxView { WidthRequest = 36, HeightRequest = 4, CornerRadius = 2, Color = ThemeService.C(ThemeService.Pal.Border), HorizontalOptions = LayoutOptions.Center };

    View ChoiceCard(string title, string desc, string icon, bool primary, Action click)
    {
        var pal = ThemeService.Pal;
        var b = new Border
        {
            Padding = 12,
            BackgroundColor = ThemeService.C(primary ? pal.Gold : pal.Surface),
            Stroke = ThemeService.C(primary ? pal.Gold : pal.Border),
            StrokeThickness = primary ? 2 : 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusCard(Vm.Layout) },
            Content = new VerticalStackLayout
            {
                Children =
                {
                    Lbl(title, 17, 800, primary ? pal.OnGold : pal.Text),
                    Lbl(desc, 13, 400, primary ? pal.OnGold : pal.Text2),
                }
            },
            MinimumHeightRequest = 64,
        };
        BindTap(b, () => { Haptics.Play(HapticKind.Selection); click(); });
        SemanticProperties.SetDescription(b, title + ". " + desc);
        return b;
    }

    static string Fmt(double t)
    {
        int m = (int)(t / 60);
        return $"{m}:{t - m * 60:00}";
    }

    static string Timecode(double t)
    {
        int h = (int)(t / 3600);
        int m = (int)(t / 60) % 60;
        return h > 0 ? $"{h:00}:{m:00}:{t % 60:00}" : $"{m:00}:{t % 60:00}";
    }
}
