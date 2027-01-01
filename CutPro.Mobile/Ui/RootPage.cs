using CutPro;

namespace CutPro.Mobile;

/// <summary>Hosts every redesign screen. Layout A/B/C and light/dark swap through tokens.</summary>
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

    public RootPage()
    {
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);
        Vm = new AppViewModel(ThemeService.Store);
        Vm.Changed += Rebuild;
        ThemeService.Store.Changed += Rebuild;
        preview.TimeChanged += t =>
        {
            if (!Vm.Playing) return;
            Vm.Time = t;
        };
        timeline.Selected += id => { Vm.SelectedClipId = id; Rebuild(); };
        timeline.Seeked += t => { Vm.Time = t; Rebuild(); };
        timeline.Edited += Rebuild;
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
            try { await SampleMedia.EnsureAsync(); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "sample-media-error.txt"), ex.ToString()); }
            session.LoadLibrary();
            if (ShotRunner.Active) { Vm.SeedSampleLibrary(); ShotRunner.Attach(this); }
            else if (session.Library.Count > 0)
            {
                Vm.Library.Clear();
                Vm.Library.AddRange(session.Library);
                Vm.Project = session.Project;
            }
            else Vm.SeedSampleLibrary();
            foreach (var project in Vm.Library) AttachSample(project);
            AttachSample(Vm.Project);
            Rebuild();
            await ShotRunner.RunIfRequested(this);
            await ExportCheck.RunIfRequested();
        };
    }

    public void Rebuild()
    {
        ThemeService.Apply();
        var pal = ThemeService.Pal;
        BackgroundColor = ThemeService.C(pal.Bg);
        bool hideTabs = Vm.Screen is AppScreen.Editor or AppScreen.Timeline or AppScreen.Picker
            or AppScreen.ClipSetup or AppScreen.Processing or AppScreen.Results or AppScreen.Captions or AppScreen.Export;
        tabs.IsVisible = !hideTabs && !Vm.SheetOpen;
        tabs.Content = BuildTabs();
        // Preview and timeline are reused across screens. Android throws if MAUI
        // adds them to a new parent while the previous layout still owns them.
        Detach(preview);
        Detach(timeline);
        body.Content = Vm.Screen switch
        {
            AppScreen.Picker => BuildPicker(),
            AppScreen.Editor => BuildEditor(),
            AppScreen.Timeline => BuildTimelineEditor(),
            AppScreen.Captions => BuildEditor(),
            AppScreen.ClipSetup => BuildClipSetup(),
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

    View BuildHome() => Vm.Layout switch
    {
        MobileLayoutKind.StudioRail => HomeA(),
        MobileLayoutKind.GuidedSteps => HomeB(),
        _ => HomeC(),
    };

    View HomeC()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(Wordmark(), IconBtn("search", () => Vm.Go(AppScreen.Search))));
        var actions = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8 };
        actions.Add(GoldBtn("Choose video", () => { Vm.Go(AppScreen.Picker); }), 0);
        actions.Add(GhostBtn("Files", async () => await ImportFiles()), 1);
        var cardBody = new VerticalStackLayout { Spacing = 8 };
        cardBody.Add(Icon("spark", pal.GoldText, 22));
        cardBody.Add(Lbl(Vm.Plain ? "Turn Sunday's sermon into Shorts" : "Turn a sermon into Shorts", Compact ? 18 : 22, 700, pal.Text));
        cardBody.Add(Lbl("Pick a long video. V-Edit finds the best moments, captions them and frames the speaker, all on this phone.", 15, 400, pal.Text2));
        cardBody.Add(actions);
        var card = new Border
        {
            Stroke = ThemeService.C(pal.Gold),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 6, 4 },
            BackgroundColor = ThemeService.C(pal.Surface),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Padding = 14,
            Content = cardBody,
        };
        stack.Add(card);
        if (Vm.Store.UseSermonTemplate && Vm.Plain)
            stack.Add(Storyboard());
        stack.Add(RowBetween(Lbl("Latest Shorts", 17, 700, pal.Text), Link("All " + Vm.Project.Shorts.Count, () => Vm.Go(AppScreen.Results))));
        var row = new HorizontalStackLayout { Spacing = 8 };
        foreach (var s in Vm.Project.Shorts.Take(3).Select((c, i) => (c, i)))
            row.Add(ScoreCard(s.c, s.i, 74, Compact ? 78 : 124));
        stack.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row });
        return Scroll(stack);
    }

    View HomeA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(Wordmark(), IconBtn("gear", () => Vm.Go(AppScreen.Settings))));
        stack.Add(GoldBtn("New project", () => Vm.Go(AppScreen.Picker)));
        var tools = new Grid { ColumnDefinitions = { Star(), Star(), Star(), Star() }, ColumnSpacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        string[][] qt = { new[] { "spark", "Auto Clip" }, new[] { "cc", "Captions" }, new[] { "crop", "Reframe 9:16" }, new[] { "wave", "Clean up speech" } };
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            var b = QuickTile(qt[i][0], qt[i][1], () =>
            {
                if (k == 0) Vm.Go(AppScreen.ClipSetup);
                else if (k == 1) { Vm.Go(AppScreen.Editor); Vm.Go(AppScreen.Captions); }
                else if (k == 2) _ = Reframe();
                else _ = CleanSpeech();
            });
            tools.Add(b, i, 0);
        }
        stack.Add(tools);
        stack.Add(RowBetween(Lbl("Projects", 17, 700, pal.Text), Link("See all", () => Vm.Go(AppScreen.Projects))));
        var grid = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8, RowSpacing = 8 };
        int n = 0;
        foreach (var p in Vm.Library)
        {
            var cell = ProjectTile(p, n);
            grid.Add(cell, n % 2, n / 2);
            if (n % 2 == 1) { }
            n++;
            if (n == 2) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }
        if (grid.RowDefinitions.Count == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        if (Vm.Library.Count > 2) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        stack.Add(grid);
        return Scroll(stack);
    }

    View HomeB()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(Wordmark());
        stack.Add(Lbl("What are you making today?", 28, 800, pal.Text));
        stack.Add(ChoiceCard("Sermon clip", "Find the best minute of Sunday's message", "spark", true, () => { Vm.GuidedKind = "Sermon clip"; Vm.GuidedStep = 1; Vm.Go(AppScreen.Picker); }));
        stack.Add(ChoiceCard("Announcement", "Title, music and captions in 4 steps", "text", false, () => { Vm.GuidedKind = "Announcement"; Vm.GuidedStep = 1; Vm.Go(AppScreen.Picker); }));
        stack.Add(ChoiceCard("Caption a video", "Add words people can read with sound off", "cc", false, () => { Vm.GuidedKind = "Caption a video"; Vm.Go(AppScreen.Picker); }));
        stack.Add(ChoiceCard("Full editor", "Every tool, with a timeline", "layers", false, () => Vm.Go(AppScreen.Timeline)));
        stack.Add(Lbl("Continue", 17, 800, pal.Text));
        var cont = Vm.Library.FirstOrDefault();
        if (cont != null)
            stack.Add(ChoiceCard(cont.Name, "Step 3 of 5 · Words", "folder", false, () => { Vm.Project = cont; Vm.Go(AppScreen.Editor); }));
        return Scroll(stack);
    }

    View BuildPicker() => Vm.Layout switch
    {
        MobileLayoutKind.GuidedSteps => PickerB(),
        MobileLayoutKind.StudioRail => PickerA(),
        _ => PickerC(),
    };

    View PickerC()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("x", () => Vm.Go(AppScreen.Home)), Lbl("Choose a long video", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        var sug = Vm.Library.FirstOrDefault();
        if (sug != null)
        {
            stack.Add(new Border
            {
                Stroke = ThemeService.C(pal.Gold), StrokeThickness = 1.5,
                BackgroundColor = ThemeService.C(pal.Raised),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Padding = 8,
                Content = new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        Thumb(0, 64, 40),
                        new VerticalStackLayout
                        {
                            Children =
                            {
                                Lbl("Suggested · newest long video", 11, 700, pal.GoldText),
                                Lbl(sug.Name, 17, 800, pal.Text),
                                Lbl($"{Fmt(sug.Duration)} · {sug.EditedUtc:ddd, MMM d}", 13, 500, pal.Text2),
                            }
                        }
                    }
                }
            });
        }
        stack.Add(Chips(new[] { "Long (10 min+)", "All videos", "Files" }, 0));
        var grid = ThumbGrid(9);
        stack.Add(grid);
        stack.Add(GoldBtn(sug == null ? "Continue" : "Continue with " + sug.Name, () =>
        {
            if (sug != null) Vm.Project = sug;
            Vm.Go(Vm.Layout == MobileLayoutKind.ClipFirst ? AppScreen.ClipSetup : AppScreen.Editor);
        }));
        return Scroll(stack);
    }

    View PickerA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("x", () => Vm.Go(AppScreen.Home)), Lbl("Add media", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        stack.Add(Chips(new[] { "9:16", "16:9", "1:1" }, Vm.Project.Vertical ? 0 : 1, i => { Vm.Project.Vertical = i == 0; Rebuild(); }));
        stack.Add(Seg(new[] { "Videos", "Photos", "Albums" }, 0));
        stack.Add(ThumbGrid(12));
        stack.Add(GoldBtn("Add 3", async () => { await ImportRoll(); Vm.Go(AppScreen.Editor); }));
        return Scroll(stack);
    }

    View PickerB()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(StepHead(1, Vm.GuidedKind == "Sermon clip" ? "Pick your sermon video" : "Pick your video"));
        stack.Add(Storyboard());
        stack.Add(ThumbGrid(4, tall: true));
        stack.Add(Lbl("Long videos are fine. V-Edit only uses the parts you keep.", 17, 400, pal.Text2));
        stack.Add(GoldBtn("Next: Trim", () => { Vm.GuidedStep = 2; Vm.Go(AppScreen.Editor); }));
        return Scroll(stack);
    }

    View BuildEditor() => Vm.Layout switch
    {
        MobileLayoutKind.GuidedSteps => EditorB(),
        MobileLayoutKind.StudioRail => BuildTimelineEditor(),
        _ => EditorC(),
    };

    View EditorC()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = true;
        preview.FillFrame = false;
        preview.HeightRequest = 220;
        preview.HorizontalOptions = LayoutOptions.Fill;
        preview.VerticalOptions = LayoutOptions.Fill;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        var g = new Grid { RowDefinitions = { Auto(), new RowDefinition(220), StarRow(), Auto(), Auto() }, BackgroundColor = ThemeService.C(pal.Bg) };
        g.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl($"Clip 1 · {Fmt(Vm.Project.Duration)}", 15, 600, pal.Text), GoldPill("Export", () => Vm.Go(AppScreen.Export))), 0, 0);
        g.Add(preview, 0, 1);
        g.Add(TranscriptView(), 0, 2);
        g.Add(WaveBar(), 0, 3);
        g.Add(RailC(), 0, 4);
        return g;
    }

    View EditorB()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = true;
        preview.FillFrame = false;
        preview.HeightRequest = 180;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        var stack = Col(pal);
        stack.Add(StepHead(2, "Trim the start and end"));
        stack.Add(preview);
        stack.Add(new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center, Spacing = 14,
            Children =
            {
                Lbl(Fmt(Vm.Time), 15, 700, pal.Text),
                GoldCircle("play", () => { Vm.Playing = !Vm.Playing; preview.TogglePlay(); Rebuild(); }),
                Lbl(Fmt(Vm.Project.Duration), 15, 400, pal.Text2),
            }
        });
        timeline.Bind(Vm);
        stack.Add(timeline);
        stack.Add(Tip("Drag the gold handles to cut the start and end. Tap Split to cut in the middle."));
        var row = new Grid { ColumnDefinitions = { Star(), Star(), Star() }, ColumnSpacing = 6 };
        row.Add(GhostBtn("Split here", Split), 0); row.Add(GhostBtn("Undo", () => Vm.Undo()), 1); row.Add(GhostBtn("Remove part", DeleteSel), 2);
        stack.Add(row);
        stack.Add(GoldBtn("Next: Words", () => { Vm.GuidedStep = 3; Vm.Go(AppScreen.Captions); }));
        return Scroll(stack);
    }

    View BuildTimelineEditor()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = true;
        preview.FillFrame = false;
        preview.HeightRequest = 200;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        timeline.Bind(Vm);
        var g = new Grid { RowDefinitions = { Auto(), new RowDefinition(200), Auto(), StarRow(), Auto() }, BackgroundColor = ThemeService.C(pal.Bg) };
        var right = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                IconBtn("undo", () => Vm.Undo()),
                IconBtn("redo", () => Vm.Redo()),
                GoldPill("Export", () => Vm.Go(AppScreen.Export)),
            }
        };
        g.Add(TopBar(IconBtn("x", () => Vm.Go(AppScreen.Home)), Lbl(Vm.Project.Name, 15, 600, pal.Text), right), 0, 0);
        g.Add(preview, 0, 1);
        g.Add(new HorizontalStackLayout
        {
            Padding = new Thickness(12, 6),
            Children =
            {
                Lbl($"{Timecode(Vm.Time)} / {Timecode(Vm.Project.Duration)}", 13, 600, pal.Text),
                IconBtn("play", () => { Vm.Playing = !Vm.Playing; preview.TogglePlay(); }),
            }
        }, 0, 2);
        g.Add(timeline, 0, 3);
        g.Add(RailA(), 0, 4);
        return g;
    }

    View BuildClipSetup() => Vm.Layout switch
    {
        MobileLayoutKind.GuidedSteps => SetupB(),
        MobileLayoutKind.StudioRail => SetupA(),
        _ => SetupC(),
    };

    View SetupC()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Auto Clip", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        stack.Add(Thumb(0, -1, 110));
        stack.Add(Lbl(Vm.Plain ? "What should the clips be about?" : "What should the clips be about?", 17, 800, pal.Text));
        var prompt = new Editor { Text = string.IsNullOrWhiteSpace(Vm.ClipRequest.Prompt) ? "Moments about peace in the storm, plus the Mark 4 reading" : Vm.ClipRequest.Prompt, HeightRequest = 72, TextColor = ThemeService.C(pal.Text), BackgroundColor = ThemeService.C(pal.Surface), FontFamily = ThemeService.Font(400) };
        prompt.TextChanged += (_, e) => Vm.ClipRequest.Prompt = e.NewTextValue ?? "";
        stack.Add(prompt);
        stack.Add(Chips(new[] { "Length · Auto", "Sermon", "Karaoke gold", "9:16 face", "04:00–44:30" }, -1));
        stack.Add(GoldBtn("Find Shorts", async () => await RunAutoClip()));
        stack.Add(Lbl("On this phone · free · no watermark", 11, 500, pal.Text2));
        return Scroll(stack);
    }

    View SetupA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Auto Clip", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        stack.Add(Lbl("Length", 13, 700, pal.Text2));
        stack.Add(Chips(new[] { "Auto (under 60s)", "15–30s", "30–60s", "60–90s" }, 0, i => Vm.ClipRequest.Length = new[] { "Auto", "15-30", "30-60", "60-90" }[i]));
        stack.Add(Lbl("Genre", 13, 700, pal.Text2));
        stack.Add(Chips(new[] { "Sermon", "Podcast", "Testimony" }, 0, i => Vm.ClipRequest.Genre = new[] { "Sermon", "Podcast", "Testimony" }[i]));
        stack.Add(Lbl("Find clips about", 13, 700, pal.Text2));
        var e = new Entry { Text = "grace when life is hard", TextColor = ThemeService.C(pal.Text), BackgroundColor = ThemeService.C(pal.Raised) };
        e.TextChanged += (_, a) => Vm.ClipRequest.Prompt = a.NewTextValue ?? "";
        stack.Add(e);
        stack.Add(GoldBtn("Find Shorts", async () => await RunAutoClip()));
        stack.Add(Lbl("Runs on this phone · free · no watermark", 11, 500, pal.Text2));
        return Scroll(stack);
    }

    View SetupB()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(StepHead(1, "How long should each clip be?", 2));
        stack.Add(ChoiceCard("Short", "15–30 seconds", "spark", Vm.ClipRequest.Length == "Short", () => { Vm.ClipRequest.Length = "Short"; Rebuild(); }));
        stack.Add(ChoiceCard("Standard", "30–60 seconds, works on all Shorts apps", "spark", Vm.ClipRequest.Length is "Standard" or "Auto", () => { Vm.ClipRequest.Length = "Standard"; Rebuild(); }));
        stack.Add(ChoiceCard("Long", "60–90 seconds", "spark", Vm.ClipRequest.Length == "Long", () => { Vm.ClipRequest.Length = "Long"; Rebuild(); }));
        stack.Add(Lbl("What's the message about? (optional)", 17, 800, pal.Text));
        var e = new Entry { Text = "God's peace in hard seasons", TextColor = ThemeService.C(pal.Text), BackgroundColor = ThemeService.C(pal.Surface) };
        e.TextChanged += (_, a) => Vm.ClipRequest.Prompt = a.NewTextValue ?? "";
        stack.Add(e);
        stack.Add(GoldBtn("Find my clips", async () => await RunAutoClip()));
        return Scroll(stack);
    }

    View BuildProcessing()
    {
        var pal = ThemeService.Pal;
        var p = Vm.ClipProgress;
        if (Vm.Layout == MobileLayoutKind.GuidedSteps)
        {
            var stack = Col(pal);
            stack.Add(Lbl("Finding the best moments", 28, 800, pal.Text));
            stack.Add(Lbl("About 3 minutes left", 15, 400, pal.Text2));
            stack.Add(Bar(p.Fraction));
            stack.Add(Stage("Listening to the sermon", p.Fraction > 0.25));
            stack.Add(Stage("Finding strong moments", p.Fraction > 0.55));
            stack.Add(Stage("Checking each clip's hook", p.Fraction > 0.8));
            stack.Add(Stage("Framing the speaker for phones", p.Fraction >= 1));
            stack.Add(Tip("You can close V-Edit. We'll send a notification when your clips are ready."));
            stack.Add(GhostBtn("Got it", () => Vm.Go(AppScreen.Home)));
            return Scroll(stack);
        }
        if (Vm.Layout == MobileLayoutKind.StudioRail)
        {
            var stack = Col(pal);
            stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Finding Shorts", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
            stack.Add(Ring(p.Fraction, 104));
            stack.Add(Stage("Transcribe with Whisper", p.Fraction > 0.3));
            stack.Add(Stage("Find moments", p.Fraction > 0.6));
            stack.Add(Stage("Score Hook · Flow · Value", p.Fraction > 0.85));
            stack.Add(Stage("Reframe to 9:16", p.Fraction >= 1));
            stack.Add(Tip("Keep editing or lock your phone. V-Edit sends a notification when your Shorts are ready. Everything stays on this device."));
            stack.Add(GoldBtn("Run in background", () => Vm.Go(AppScreen.Home)));
            return Scroll(stack);
        }
        var c = Col(pal);
        c.Add(Ring(p.Fraction, 120));
        c.Add(Lbl("Finding moments", 17, 800, pal.Text));
        c.Add(Lbl($"Transcribed {Fmt(Vm.Project.Duration)} · scoring now", 13, 500, pal.Text2));
        c.Add(Lbl("Found so far · " + p.Found.Count, 15, 800, pal.Text));
        var row = new HorizontalStackLayout { Spacing = 6 };
        foreach (var s in p.Found.Take(3).Select((x, i) => (x, i)))
            row.Add(ScoreCard(s.x, s.i, 100, 118));
        c.Add(row);
        c.Add(ToggleRow("Notify me when done", Vm.NotifyWhenDone, v => Vm.NotifyWhenDone = v));
        return Scroll(c);
    }

    View BuildResults()
    {
        if (Vm.Layout == MobileLayoutKind.ClipFirst && !Vm.ShowGrid) return FeedC();
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        if (Vm.Layout == MobileLayoutKind.GuidedSteps)
        {
            stack.Add(Lbl("We found " + Vm.Project.Shorts.Count + " great moments", 22, 800, pal.Text));
            stack.Add(Lbl("Best first. Tap one to watch it.", 15, 400, pal.Text2));
            int i = 0;
            foreach (var s in Vm.Project.Shorts.Take(6))
            {
                stack.Add(ResultRowB(s, i++));
            }
            stack.Add(GoldBtn("Use the top 3", () => Vm.Go(AppScreen.Export)));
            return Scroll(stack);
        }
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl(Vm.Project.Shorts.Count + " Shorts found", 17, 700, pal.Text), IconBtn("search", () => Vm.Go(AppScreen.Search))));
        stack.Add(Chips(new[] { "Score", "Liked", "Under 60s", "Time" }, 0));
        var grid = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8, RowSpacing = 8 };
        int n = 0;
        foreach (var s in Vm.Project.Shorts)
        {
            if (n % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var card = ScoreCard(s, n, -1, 150);
            var tap = new TapGestureRecognizer();
            var shortRef = s;
            tap.Tapped += (_, _) => OpenShort(shortRef);
            card.GestureRecognizers.Add(tap);
            grid.Add(card, n % 2, n / 2);
            n++;
        }
        stack.Add(grid);
        stack.Add(GoldBtn("Export all " + Vm.Project.Shorts.Count, () => Vm.Go(AppScreen.Export)));
        return Scroll(stack);
    }

    View FeedC()
    {
        var pal = ThemeService.Pal;
        var s = Vm.CurrentShort() ?? Vm.Project.Shorts.First();
        var g = new Grid { BackgroundColor = ThemeService.C("#3B2A1A") };
        // The results mockup is a full-bleed clip frame. The editor player stays off this screen:
        // stretched to the feed it paints a black surface on Android and hides the frame.
        ImageSource frameSource = SampleMedia.Poster(Vm.FeedIndex);
        if (!string.IsNullOrEmpty(s.ThumbnailPath) && File.Exists(s.ThumbnailPath))
            frameSource = ImageSource.FromFile(s.ThumbnailPath);
        g.Add(new Image
        {
            Source = frameSource,
            Aspect = Aspect.AspectFill,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            BackgroundColor = ThemeService.C("#3B2A1A"),
        });
        double feedTime = Math.Min(Vm.Project.Duration, 0.4 + Vm.FeedIndex * 0.35);
        var caption = new Label
        {
            Text = PreviewHost.CaptionLine(Vm.Project, feedTime),
            TextColor = Colors.White,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Start,
        };
        g.Add(caption);
        g.SizeChanged += (_, _) =>
        {
            if (g.Height > 1)
                caption.Margin = new Thickness(16, g.Height * 0.42, 16, 0);
        };
        var top = TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home), "#FFFFFF"), Lbl($"{Vm.FeedIndex + 1} of {Vm.Project.Shorts.Count}", 13, 700, "#FFFFFF"), IconBtn("grid", () => { Vm.ShowGrid = true; Rebuild(); }, "#FFFFFF"));
        top.VerticalOptions = LayoutOptions.Start;
        g.Add(top);
        var actions = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End, Margin = new Thickness(8, 72, 10, 10), Spacing = 18,
            Children =
            {
                FeedAct("heart", "Like", s.Liked, () => { Vm.LikeCurrent(); Haptics.Play(HapticKind.Like); }),
                FeedAct("pencil", "Edit", false, () => { OpenShort(s); Vm.Go(AppScreen.Editor); }),
                FeedAct("share", "Export", false, () => Vm.Go(AppScreen.Export)),
                FeedAct("x", "Skip", false, () => { Vm.SkipCurrent(); Haptics.Play(HapticKind.Warning); }),
            }
        };
        g.Add(actions);
        var bottom = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End, Padding = new Thickness(12, 40, 12, 22),
            Background = new LinearGradientBrush(new GradientStopCollection { new(Colors.Transparent, 0), new(Color.FromRgba(0, 0, 0, 0.85), 1) }, new Point(0, 0), new Point(0, 1)),
            Children =
            {
                new HorizontalStackLayout { Spacing = 8, Children = { Ring(s.Score / 100.0, 44, s.Score.ToString(), onVideo: true), Lbl(s.Title, 17, 800, "#FFFFFF") } },
                Lbl($"{Fmt(s.Duration)} · from {Timecode(s.Start)}", 11, 500, "#FFFFFF"),
                Chips(new[] { $"Hook {s.Hook}", $"Flow {s.Flow}", $"Value {s.Value}" }, -1, onVideo: true),
                Lbl(s.Reason, 13, 400, "#FFFFFF"),
            }
        };
        g.Add(bottom);
        var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up };
        swipe.Swiped += (_, _) =>
        {
            if (Vm.FeedIndex >= Vm.Project.Shorts.Count - 1) Haptics.Play(HapticKind.Warning);
            else { Vm.FeedIndex++; Haptics.Play(HapticKind.Soft); Rebuild(); }
        };
        g.GestureRecognizers.Add(swipe);
        SemanticProperties.SetDescription(g, $"Score {s.Score}: Hook {s.Hook}, Flow {s.Flow}, Value {s.Value}");
        return g;
    }

    View BuildSheet() => Vm.Sheet == AppScreen.Export ? ExportSheet() : CaptionsSheet();

    View CaptionsSheet()
    {
        var pal = ThemeService.Pal;
        var box = new VerticalStackLayout { Spacing = 8, Padding = 12, BackgroundColor = ThemeService.C(pal.Surface) };
        box.Add(Handle());
        if (Vm.Layout == MobileLayoutKind.ClipFirst)
        {
            box.Add(Seg(new[] { "Presets", "Highlight", "Position", "Lines" }, 0));
            var car = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Start };
            for (int i = 0; i < DesignTokens.CaptionPresets.Length; i++)
            {
                var tile = PresetTile(i, carousel: true);
                tile.Margin = new Thickness(0, 0, 6, 6);
                car.Add(tile);
            }
            box.Add(car);
            var colors = new HorizontalStackLayout { Spacing = 8 };
            colors.Add(Lbl("Highlight color", 13, 500, pal.Text2));
            foreach (var hex in DesignTokens.HighlightColors)
            {
                var sw = new BoxView { Color = ThemeService.C(hex), WidthRequest = 16, HeightRequest = 16, CornerRadius = 8 };
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => { Vm.Project.CaptionHighlight = hex; Haptics.Play(HapticKind.Preset); Rebuild(); };
                sw.GestureRecognizers.Add(tap);
                colors.Add(sw);
            }
            box.Add(colors);
        }
        else if (Vm.Layout == MobileLayoutKind.GuidedSteps)
        {
            box.Add(StepHead(3, "Choose how words look"));
            var grid = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8, RowSpacing = 8 };
            for (int i = 0; i < 6; i++)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                grid.Add(PresetTile(i, carousel: false, plain: true), i % 2, i / 2);
            }
            box.Add(grid);
            box.Add(Tip("Tap a word to fix it"));
            box.Add(GoldBtn("Next: Look", () => { Vm.GuidedStep = 4; Vm.Go(AppScreen.Editor); }));
        }
        else
        {
            box.Add(RowBetween(Lbl("Captions", 20, 600, pal.Text), Link("Done", () => { Vm.SheetOpen = false; Vm.Go(AppScreen.Editor); })));
            box.Add(Seg(new[] { "Style", "Edit words", "Position" }, 0));
            var grid = new Grid { ColumnDefinitions = { Star(), Star(), Star() }, ColumnSpacing = 6, RowSpacing = 6 };
            for (int i = 0; i < 6; i++)
            {
                if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                grid.Add(PresetTile(i), i % 3, i / 3);
            }
            box.Add(grid);
            box.Add(Lbl("Whisper on this phone · English", 13, 400, pal.Text2));
            box.Add(GoldBtn("Apply to all captions", async () => await GenerateCaptions()));
        }
        var wrap = new Grid { VerticalOptions = LayoutOptions.End };
        wrap.Add(box);
        return wrap;
    }

    View ExportSheet()
    {
        var pal = ThemeService.Pal;
        var box = new VerticalStackLayout { Spacing = 8, Padding = 14, BackgroundColor = ThemeService.C(pal.Surface) };
        box.Add(Handle());
        if (Vm.Layout == MobileLayoutKind.ClipFirst)
        {
            int liked = Math.Max(1, Vm.Project.Shorts.Count(s => s.Liked));
            box.Add(Lbl($"Export {liked} liked Shorts", 22, 800, pal.Text));
            box.Add(Lbl("1080×1920 · 30 fps · captions burned in · no watermark", 13, 400, pal.Text2));
            box.Add(ToggleRow("Save to Photos", Vm.SaveToPhotos, v => Vm.SaveToPhotos = v));
            box.Add(ToggleRow("Open share sheet after export", Vm.ShareAfter, v => Vm.ShareAfter = v));
            box.Add(ToggleRow("Add to posting calendar", Vm.AddToCalendar, v => Vm.AddToCalendar = v));
            box.Add(GoldBtn($"Export {liked} Shorts", async () => await ExportNow()));
        }
        else if (Vm.Layout == MobileLayoutKind.GuidedSteps)
        {
            box.Add(StepHead(5, "Your clip is ready"));
            box.Add(ChoiceCard("Save to Photos", "Best quality, 1080p, no watermark", "down", false, async () => await ExportNow()));
            box.Add(ChoiceCard("Send to the media team", "Messages, AirDrop, email", "share", false, async () => await ShareNow()));
            box.Add(ChoiceCard("Post to YouTube Shorts", "Opens YouTube with this video", "film", false, async () => await ShareNow()));
            box.Add(ChoiceCard("Schedule for Sun, Jan 3", "9:00 AM ET reminder", "cal", false, () => Vm.Go(AppScreen.Calendar)));
            box.Add(Link("Change quality", () => { }));
        }
        else
        {
            box.Add(Lbl("Export", 20, 600, pal.Text));
            box.Add(Lbl($"{Vm.Project.Name} · {Fmt(Vm.Project.Duration)} · {(Vm.Project.Vertical ? "9:16" : "16:9")}", 13, 400, pal.Text2));
            box.Add(Lbl("Resolution", 13, 700, pal.Text2));
            box.Add(Seg(new[] { "720p", "1080p", "4K" }, Vm.ExportHeight == 720 ? 0 : Vm.ExportHeight >= 2160 ? 2 : 1, i => Vm.ExportHeight = i == 0 ? 720 : i == 2 ? 2160 : 1080));
            box.Add(Lbl("Frame rate", 13, 700, pal.Text2));
            box.Add(Seg(new[] { "30 fps", "60 fps" }, Vm.ExportFps == 60 ? 1 : 0, i => Vm.ExportFps = i == 1 ? 60 : 30));
            box.Add(ToggleRow("Burn in captions", Vm.Project.BurnCaptions, v => Vm.Project.BurnCaptions = v));
            box.Add(RowBetween(Lbl("No watermark", 15, 400, pal.Text), Lbl("Always", 15, 700, pal.Success)));
            box.Add(GoldBtn("Export video", async () => await ExportNow()));
        }
        return new Grid { VerticalOptions = LayoutOptions.End, Children = { box } };
    }

    View BuildSettings()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Settings", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        stack.Add(Lbl("Layout", 13, 700, pal.Text2));
        stack.Add(ChoiceCard("Clip First", "Auto Clip leads. Default.", "spark", Vm.Layout == MobileLayoutKind.ClipFirst, () => Vm.SetLayout(MobileLayoutKind.ClipFirst)));
        stack.Add(ChoiceCard("Studio Rail", "Preview, timeline, tool rail.", "layers", Vm.Layout == MobileLayoutKind.StudioRail, () => Vm.SetLayout(MobileLayoutKind.StudioRail)));
        stack.Add(ChoiceCard("Guided Steps", "Plain-language steps.", "book", Vm.Layout == MobileLayoutKind.GuidedSteps, () => Vm.SetLayout(MobileLayoutKind.GuidedSteps)));
        stack.Add(Lbl("All layouts are free.", 13, 400, pal.Text2));
        stack.Add(ToggleRow("Light mode", Vm.Mode == ThemeMode.Light, v => Vm.SetMode(v ? ThemeMode.Light : ThemeMode.Dark)));
        stack.Add(ToggleRow("Reduce Motion", Vm.Store.ReduceMotion, v => { Vm.Store.ReduceMotion = v; Rebuild(); }));
        return Scroll(stack);
    }

    View BuildCalendar()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(Lbl("Posting calendar", 22, 700, pal.Text));
        stack.Add(Lbl("Mon, Jan 4 · When the storm doesn't stop", 15, 400, pal.Text));
        stack.Add(Lbl("Wed, Jan 6 · Peace isn't the absence of wind", 15, 400, pal.Text));
        stack.Add(Lbl("Fri, Jan 8 · Mark 4:39 — Peace, be still", 15, 400, pal.Text));
        return Scroll(stack);
    }

    View BuildProjects()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Projects", 17, 700, pal.Text), new BoxView { WidthRequest = 16 }));
        int i = 0;
        foreach (var p in Vm.Library) stack.Add(ProjectTile(p, i++));
        return Scroll(stack);
    }

    View BuildSearch()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        var e = new Entry { Placeholder = "Search projects", Text = Vm.Query, TextColor = ThemeService.C(pal.Text) };
        e.TextChanged += (_, a) => { Vm.Query = a.NewTextValue ?? ""; };
        stack.Add(e);
        foreach (var p in Vm.FilteredLibrary()) stack.Add(Lbl(p.Name, 15, 600, pal.Text));
        stack.Add(GhostBtn("Close", () => Vm.Go(AppScreen.Home)));
        return Scroll(stack);
    }

    View BuildTabs()
    {
        var pal = ThemeService.Pal;
        var names = Vm.Tabs;
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Surface), Padding = new Thickness(6, 6, 6, 14) };
        for (int i = 0; i < names.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            string label = names[i];
            View item;
            if (label == "+")
                item = GoldCircle("plus", () => Vm.Go(AppScreen.Picker));
            else
            {
                bool on = TabActive(label);
                var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center };
                col.Add(Icon(TabIcon(label), on ? pal.GoldText : pal.Text2, Vm.Layout == MobileLayoutKind.GuidedSteps ? 22 : 18));
                col.Add(Lbl(label, Vm.Layout == MobileLayoutKind.GuidedSteps ? 13 : 11, 600, on ? pal.GoldText : pal.Text2));
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => OnTab(label);
                col.GestureRecognizers.Add(tap);
                SemanticProperties.SetDescription(col, label);
                item = col;
            }
            g.Add(item, k, 0);
        }
        return g;
    }

    void OnTab(string label)
    {
        if (label is "Home" or "Make" or "Clips") Vm.Go(AppScreen.Home);
        else if (label is "Shorts" or "Edit") Vm.Go(label == "Edit" ? AppScreen.Editor : AppScreen.Results);
        else if (label is "Calendar" or "Schedule") Vm.Go(AppScreen.Calendar);
        else if (label is "Settings" or "Me") Vm.Go(AppScreen.Settings);
        else if (label is "Projects") Vm.Go(AppScreen.Projects);
    }

    static string TabIcon(string label) => label switch
    {
        "Home" or "Make" => "home",
        "Shorts" or "Clips" => "spark",
        "Edit" => "film",
        "Calendar" or "Schedule" => "cal",
        "Projects" => "folder",
        _ => "user",
    };

    // ----- actions -----
    async Task ImportRoll()
    {
        try
        {
            var files = await MediaImport.PickAsync(this, true);
            foreach (var f in files) await session.ImportAsync(f);
            session.Save();
            Vm.Project = session.Project;
            Rebuild();
        }
        catch (Exception ex) { await DisplayAlert("Import", ex.Message, "OK"); }
    }

    async Task ImportFiles()
    {
        await ImportRoll();
        Vm.Go(AppScreen.ClipSetup);
    }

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
            await DisplayAlert("Captions", ex.Message, "OK");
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
            await DisplayAlert("Auto Clip", ex.Message, "OK");
            Vm.Go(AppScreen.Home);
        }
    }

    async Task ExportNow()
    {
        try
        {
            session.Project = Vm.Project;
            Vm.LastExport = await session.ExportAsync(null);
            if (Vm.SaveToPhotos) await PlatformExport.SaveToLibraryAsync(Vm.LastExport);
            Haptics.Play(HapticKind.Success);
            if (Vm.ShareAfter) await ShareNow();
            else await DisplayAlert("Export", "Saved on this device. No watermark.", "OK");
        }
        catch (Exception ex)
        {
            Haptics.Play(HapticKind.Error);
            await DisplayAlert("Export", ex.Message, "OK");
        }
    }

    async Task ShareNow()
    {
        Vm.LastExport ??= await session.ExportAsync(null);
        await Share.Default.RequestAsync(new ShareFileRequest { Title = "Share V-Edit video", File = new ShareFile(Vm.LastExport) });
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
        Vm.Go(AppScreen.Editor);
    }

    // ----- transcript / rails -----
    View TranscriptView()
    {
        var pal = ThemeService.Pal;
        var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Padding = 14 };
        wrap.Add(Lbl("12:04 · Pastor", 11, 500, pal.Text2));
        foreach (var w in Vm.Project.Words)
        {
            var lab = Lbl(w.Text + " ", 17, w.Struck ? 400 : 400, w.Struck ? pal.Text2 : pal.Text);
            if (w.Struck) lab.TextDecorations = TextDecorations.Strikethrough;
            bool active = Vm.Time >= w.Start && Vm.Time < w.End;
            if (active) { lab.BackgroundColor = ThemeService.C(pal.Gold); lab.TextColor = ThemeService.C(pal.OnGold); }
            var id = w.Id;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                Vm.Edit(p => MobileTranscript.Strike(p, id));
                Haptics.Play(HapticKind.WordsCut);
            };
            lab.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(lab, w.Struck ? $"Restore {w.Text}" : $"Cut {w.Text}");
            wrap.Add(lab);
        }
        var chips = Chips(new[] { "Snap to sentence", "Remove 6 fillers" }, -1, i =>
        {
            if (i == 0) Vm.Time = MobileTranscript.SnapToSentence(Vm.Project, Vm.Time);
            else Vm.Edit(p => MobileTranscript.RemoveFillers(p));
            Rebuild();
        });
        return new ScrollView { Content = new VerticalStackLayout { Children = { wrap, chips } } };
    }

    View WaveBar()
    {
        var pal = ThemeService.Pal;
        return new BoxView { HeightRequest = 18, Color = ThemeService.C(pal.Raised), Margin = new Thickness(14, 4) };
    }

    View RailC()
    {
        var pal = ThemeService.Pal;
        var items = new[] { ("scissors", "Cut words"), ("cc", "Captions"), ("crop", "Reframe"), ("music", "Music"), ("layers", "Timeline") };
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Surface), Padding = new Thickness(6, 6, 6, 16) };
        for (int i = 0; i < items.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            var col = RailItem(items[i].Item1, items[i].Item2, i == 0, () =>
            {
                if (k == 1) Vm.Go(AppScreen.Captions);
                else if (k == 2) _ = Reframe();
                else if (k == 4) Vm.Go(AppScreen.Timeline);
                else if (k == 0) Vm.Edit(p => MobileTranscript.ApplyCuts(p));
            });
            g.Add(col, i, 0);
        }
        return g;
    }

    View RailA()
    {
        var pal = ThemeService.Pal;
        var items = new[] { ("scissors", "Split"), ("film", "Trim"), ("crop", "Reframe"), ("wave", "Clean up"), ("vol", "Volume"), ("trash", "Delete") };
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Surface), Padding = new Thickness(6, 6, 6, 16) };
        for (int i = 0; i < items.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            g.Add(RailItem(items[i].Item1, items[i].Item2, i == 0, () =>
            {
                if (k == 0) Split();
                else if (k == 2) _ = Reframe();
                else if (k == 3) _ = CleanSpeech();
                else if (k == 5) DeleteSel();
            }), i, 0);
        }
        return g;
    }

    // ----- primitives (tokens only) -----
    VerticalStackLayout Col(Palette pal) => new()
    {
        Spacing = DesignTokens.Spacing(Vm.Layout)[1],
        Padding = DesignTokens.ScreenMargin(Vm.Layout),
        BackgroundColor = ThemeService.C(pal.Bg),
    };

    static ScrollView Scroll(View v) => new() { Content = v, Padding = new Thickness(0, 0, 0, 12) };
    static ColumnDefinition Star() => new(GridLength.Star);
    static ColumnDefinition AutoCol() => new(GridLength.Auto);
    static RowDefinition Auto() => new(GridLength.Auto);
    static RowDefinition StarRow() => new(GridLength.Star);

    Label Lbl(string text, double size, int weight, string hex) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = ThemeService.Font(weight),
        FontAttributes = weight >= 700 ? FontAttributes.Bold : FontAttributes.None,
        TextColor = ThemeService.C(hex),
        LineBreakMode = LineBreakMode.WordWrap,
    };

    View Wordmark() => new VerticalStackLayout
    {
        Children =
        {
            new Label { Text = "V-Edit", FontFamily = DesignTokens.WordmarkFont, FontSize = 16, TextColor = ThemeService.C(ThemeService.Pal.GoldText), FontAttributes = FontAttributes.Bold },
        }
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
        var b = new Button
        {
            Text = text,
            BackgroundColor = ThemeService.C(gold ? pal.Gold : pal.Raised),
            TextColor = ThemeService.C(gold ? pal.OnGold : pal.Text),
            BorderColor = ThemeService.C(gold ? pal.Gold : pal.Border),
            BorderWidth = gold ? 0 : 1,
            CornerRadius = (int)DesignTokens.RadiusControl(Vm.Layout),
            HeightRequest = DesignTokens.PrimaryButtonHeight(Vm.Layout) - (Vm.Layout == MobileLayoutKind.GuidedSteps ? 10 : 0),
            FontFamily = ThemeService.Font(700),
            FontSize = Vm.Layout == MobileLayoutKind.GuidedSteps ? 17 : 15,
            MinimumHeightRequest = DeviceInfo.Platform == DevicePlatform.Android ? 48 : 44,
        };
        b.Clicked += async (_, _) =>
        {
            if (click is Func<Task> f) await f();
            else if (click is Action a) a();
        };
        SemanticProperties.SetDescription(b, text);
        return b;
    }

    View GoldPill(string text, Action click)
    {
        var pal = ThemeService.Pal;
        var b = new Button { Text = text, BackgroundColor = ThemeService.C(pal.Gold), TextColor = ThemeService.C(pal.OnGold), CornerRadius = 16, HeightRequest = 36, MinimumWidthRequest = 72, FontSize = 13, FontAttributes = FontAttributes.Bold, Padding = new Thickness(12, 0) };
        b.Clicked += (_, _) => click();
        return b;
    }

    View GoldCircle(string icon, Action click)
    {
        var pal = ThemeService.Pal;
        var b = new Border
        {
            WidthRequest = 40, HeightRequest = 40, BackgroundColor = ThemeService.C(pal.Gold),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            Content = Icon(icon, pal.OnGold, 18),
        };
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        b.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(b, icon);
        return b;
    }

    View IconBtn(string name, Action click, string? hex = null)
    {
        var v = Icon(name, hex ?? ThemeService.Pal.Text, 18);
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        v.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(v, name);
        v.MinimumWidthRequest = 44; v.MinimumHeightRequest = 44;
        return v;
    }

    View Icon(string name, string hex, double size) => new StrokeIcon(name, ThemeService.C(hex), size, fill: name == "heart" && hex == "#FFD25A");

    View Link(string text, Action click)
    {
        var l = Lbl(text, 13, 600, ThemeService.Pal.GoldText);
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        l.GestureRecognizers.Add(tap);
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
                Padding = new Thickness(9, 4),
                Margin = 3,
                BackgroundColor = onVideo ? Color.FromRgba(255, 255, 255, 41) : ThemeService.C(sel ? pal.Gold : pal.Raised),
                Stroke = onVideo ? Colors.Transparent : ThemeService.C(sel ? pal.Gold : pal.Border),
                StrokeThickness = onVideo ? 0 : 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
                Content = Lbl(items[i], 13, 600, onVideo ? "#FFFFFF" : sel ? pal.OnGold : pal.Text),
            };
            if (pick != null)
            {
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => { pick(k); Haptics.Play(HapticKind.Selection); };
                chip.GestureRecognizers.Add(tap);
            }
            SemanticProperties.SetDescription(chip, items[i] + (sel ? ", selected" : ""));
            row.Add(chip);
        }
        return row;
    }

    View Seg(string[] items, int on, Action<int>? pick = null)
    {
        var pal = ThemeService.Pal;
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Raised), Padding = 2 };
        for (int i = 0; i < items.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            var cell = new Border
            {
                BackgroundColor = i == on ? ThemeService.C(pal.Surface) : Colors.Transparent,
                Padding = 6,
                Content = Lbl(items[i], 13, 600, pal.Text),
            };
            ((Label)cell.Content).HorizontalTextAlignment = TextAlignment.Center;
            if (pick != null)
            {
                var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => pick(k);
                cell.GestureRecognizers.Add(tap);
            }
            g.Add(cell, i);
        }
        return g;
    }

    View Thumb(int k, double w, double h)
    {
        var img = new Image
        {
            Source = SampleMedia.Poster(k),
            Aspect = Aspect.AspectFill,
            BackgroundColor = ThemeService.C("#3B2A1A"),
        };
        var box = new Border
        {
            StrokeThickness = 0,
            Padding = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = w < 0 && h < 0 ? 0 : 8 },
            Content = img,
        };
        if (w > 0) box.WidthRequest = w;
        if (h > 0) box.HeightRequest = h;
        return box;
    }

    View ThumbGrid(int n, bool tall = false)
    {
        int cols = tall ? 2 : 3;
        var g = new Grid { ColumnSpacing = 3, RowSpacing = 3 };
        for (int i = 0; i < cols; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < n; i++)
        {
            if (i % cols == 0) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            g.Add(Thumb(i, -1, tall ? 84 : 72), i % cols, i / cols);
        }
        return g;
    }

    View ScoreCard(MobileShort s, int k, double w, double h)
    {
        var pal = ThemeService.Pal;
        double cardW = w > 0 ? w : 160;
        var stack = new VerticalStackLayout { Spacing = 4, WidthRequest = w > 0 ? w : -1 };
        var thumb = Thumb(k, w > 0 ? w : -1, h);
        var badge = new Border
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.55),
            StrokeThickness = 0,
            Padding = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(4),
            Content = Ring(s.Score / 100.0, 26, s.Score.ToString(), onVideo: true),
        };
        var frame = new Grid { WidthRequest = w > 0 ? w : -1, HeightRequest = h > 0 ? h : -1 };
        frame.Add(thumb);
        frame.Add(badge);
        stack.Add(frame);
        var title = Lbl(s.Title, 13, 600, pal.Text);
        title.MaxLines = 2;
        title.LineBreakMode = LineBreakMode.TailTruncation;
        title.WidthRequest = cardW;
        title.HeightRequest = 40;
        stack.Add(title);
        SemanticProperties.SetDescription(stack, $"Score {s.Score}: Hook {s.Hook}, Flow {s.Flow}, Value {s.Value}");
        return stack;
    }

    View ProjectTile(MobileProject p, int k)
    {
        var pal = ThemeService.Pal;
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(Thumb(k, -1, 62));
        stack.Add(Lbl(p.Name, 13, 600, pal.Text));
        stack.Add(Lbl(p.EditedUtc.ToLocalTime().ToString("MMM d"), 11, 400, pal.Text2));
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => { Vm.Project = p; Vm.Go(AppScreen.Editor); };
        stack.GestureRecognizers.Add(tap);
        return stack;
    }

    View QuickTile(string icon, string label, Action click)
    {
        var pal = ThemeService.Pal;
        var b = new Border
        {
            BackgroundColor = ThemeService.C(pal.Surface),
            Stroke = ThemeService.C(pal.Border),
            Padding = 8,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = new VerticalStackLayout { Children = { Icon(icon, pal.GoldText, 18), Lbl(label, 11, 600, pal.Text) } },
        };
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        b.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(b, label);
        return b;
    }

    View ChoiceCard(string title, string desc, string icon, bool primary, Action click) =>
        ChoiceCard(title, desc, icon, primary, () => { click(); return Task.CompletedTask; });

    View ChoiceCard(string title, string desc, string icon, bool primary, Func<Task> click)
    {
        var pal = ThemeService.Pal;
        var b = new Border
        {
            Padding = 12,
            BackgroundColor = ThemeService.C(primary ? pal.Gold : pal.Surface),
            Stroke = ThemeService.C(primary ? pal.Gold : pal.Border),
            StrokeThickness = primary ? 3 : 1,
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
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => { Haptics.Play(HapticKind.Selection); await click(); };
        b.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(b, title + ". " + desc);
        return b;
    }

    View Storyboard()
    {
        var pal = ThemeService.Pal;
        return new Border
        {
            Padding = 10,
            BackgroundColor = ThemeService.C(pal.Raised),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new VerticalStackLayout
            {
                Children =
                {
                    Lbl("Sermon clip storyboard", 13, 700, pal.Text),
                    Chips(new[] { "1. Hook", "2. Scripture", "3. Main point", "4. Invitation" }, -1),
                }
            }
        };
    }

    View StepHead(int step, string name, int total = 5)
    {
        var pal = ThemeService.Pal;
        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Add(Lbl($"Step {step} of {total}", 15, 600, pal.Text2));
        var bars = new Grid { ColumnSpacing = 4 };
        for (int i = 0; i < total; i++)
        {
            bars.ColumnDefinitions.Add(Star());
            bars.Add(new BoxView { HeightRequest = 5, Color = ThemeService.C(i < step ? pal.Gold : pal.Border), CornerRadius = 3 }, i);
        }
        stack.Add(bars);
        stack.Add(Lbl(name, 22, 800, pal.Text));
        return stack;
    }

    View Tip(string text)
    {
        var pal = ThemeService.Pal;
        return new Border
        {
            Padding = 10,
            BackgroundColor = ThemeService.C(pal.Raised),
            Stroke = ThemeService.C(pal.Border),
            Content = Lbl(text, Vm.Layout == MobileLayoutKind.GuidedSteps ? 17 : 13, 400, pal.Text2),
        };
    }

    View Ring(double frac, double size, string? label = null, bool onVideo = false)
    {
        var pal = ThemeService.Pal;
        var color = onVideo ? ThemeService.C("#FFD25A") : ThemeService.C(pal.Gold);
        var track = onVideo ? Color.FromRgba(255, 255, 255, 64) : ThemeService.C(pal.Border);
        var text = onVideo ? Colors.White : ThemeService.C(pal.Text);
        return new ScoreRing(frac, size, label ?? $"{frac * 100:0}%", color, track, text, size >= 100 ? 8 : 4);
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
            if (string.IsNullOrWhiteSpace(media.Path) || !File.Exists(media.Path))
                media.Path = SampleMedia.VideoPath;
        }
    }

    bool TabActive(string label) => label switch
    {
        "Home" or "Make" or "Clips" => Vm.Screen == AppScreen.Home,
        "Shorts" => Vm.Screen == AppScreen.Results,
        "Edit" => Vm.Screen is AppScreen.Editor or AppScreen.Timeline,
        "Calendar" or "Schedule" => Vm.Screen == AppScreen.Calendar,
        "Projects" => Vm.Screen == AppScreen.Projects,
        "Settings" or "Me" => Vm.Screen == AppScreen.Settings,
        _ => false,
    };

    View Bar(double frac)
    {
        var pal = ThemeService.Pal;
        var g = new Grid { HeightRequest = 8 };
        g.Add(new BoxView { Color = ThemeService.C(pal.Border), CornerRadius = 4 });
        g.Add(new BoxView { Color = ThemeService.C(pal.Gold), CornerRadius = 4, WidthRequest = Math.Max(8, 280 * frac), HorizontalOptions = LayoutOptions.Start });
        return g;
    }

    View Stage(string text, bool done)
    {
        var pal = ThemeService.Pal;
        return Lbl((done ? "✓ " : "○ ") + text, 15, done ? 700 : 400, done ? pal.Text : pal.Text2);
    }

    View ToggleRow(string label, bool on, Action<bool> set)
    {
        var pal = ThemeService.Pal;
        var sw = new Switch { IsToggled = on, OnColor = ThemeService.C(pal.Gold) };
        sw.Toggled += (_, e) => set(e.Value);
        return RowBetween(Lbl(label, 15, 400, pal.Text), sw);
    }

    View Handle() => new BoxView { WidthRequest = 34, HeightRequest = 4, CornerRadius = 3, Color = ThemeService.C(ThemeService.Pal.Border), HorizontalOptions = LayoutOptions.Center };

    View PresetTile(int i, bool carousel = false, bool plain = false)
    {
        var pal = ThemeService.Pal;
        bool on = Vm.Project.CaptionPreset == DesignTokens.CaptionPresetIds[i];
        var tile = new Border
        {
            WidthRequest = carousel ? 104 : -1,
            Padding = 6,
            Stroke = ThemeService.C(on ? pal.Gold : pal.Border),
            StrokeThickness = on ? 2 : 1,
            BackgroundColor = ThemeService.C("#1A1712"),
            Content = new VerticalStackLayout
            {
                Children =
                {
                    Lbl(DesignTokens.CaptionPresets[i], 11, on ? 700 : 500, pal.Text),
                    plain ? Lbl(DesignTokens.CaptionPlain[i], 11, 400, pal.Text2) : new BoxView { HeightRequest = 0 },
                }
            }
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => { Vm.Project.CaptionPreset = DesignTokens.CaptionPresetIds[i]; Haptics.Play(HapticKind.Preset); Rebuild(); };
        tile.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(tile, DesignTokens.CaptionPresets[i] + (on ? ", selected" : ""));
        return tile;
    }

    View RailItem(string icon, string label, bool on, Action click)
    {
        var pal = ThemeService.Pal;
        var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center };
        col.Add(Icon(icon, on ? pal.GoldText : pal.Text, 18));
        col.Add(Lbl(label, 11, 600, on ? pal.GoldText : pal.Text));
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        col.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(col, label);
        col.MinimumHeightRequest = 44;
        return col;
    }

    View FeedAct(string icon, string label, bool on, Action click)
    {
        // BoxView picks up the implicit style BackgroundColor, which paints a square behind the circle.
        var circle = new Border
        {
            WidthRequest = 40,
            HeightRequest = 40,
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.45),
            StrokeThickness = 0,
            Stroke = Colors.Transparent,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            HorizontalOptions = LayoutOptions.Center,
            Padding = 0,
        };
        var glyph = Icon(icon, on ? "#FFD25A" : "#FFFFFF", 18);
        glyph.HorizontalOptions = LayoutOptions.Center;
        glyph.VerticalOptions = LayoutOptions.Center;
        circle.Content = glyph;
        var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 4, WidthRequest = 52 };
        col.Add(circle);
        col.Add(Lbl(label, 11, 600, "#FFFFFF"));
        var tap = new TapGestureRecognizer(); tap.Tapped += (_, _) => click();
        col.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(col, label);
        return col;
    }

    View ResultRowB(MobileShort s, int i)
    {
        var pal = ThemeService.Pal;
        return new Border
        {
            Padding = 8,
            BackgroundColor = ThemeService.C(pal.Surface),
            Stroke = ThemeService.C(pal.Border),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new HorizontalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    Thumb(i, 52, 92),
                    new VerticalStackLayout
                    {
                        Children =
                        {
                            Lbl(s.Score + "  " + MobileAutoClip.PlainReason(s), 22, 800, pal.GoldText),
                            Lbl(s.Title, 13, 600, pal.Text),
                            Lbl($"Hook {s.Hook}  Flow {s.Flow}  Value {s.Value}", 13, 500, pal.Text2),
                        }
                    }
                }
            }
        };
    }

    static string Fmt(double t)
    {
        int m = (int)(t / 60);
        return $"{m}:{t - m * 60:00}";
    }

    static string Timecode(double t)
    {
        int m = (int)(t / 60);
        return $"{m:00}:{t - m * 60:00.0}";
    }
}
