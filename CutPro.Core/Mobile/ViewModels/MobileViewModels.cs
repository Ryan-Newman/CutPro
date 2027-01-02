namespace CutPro;

public enum AppScreen
{
    Home, Picker, Editor, Timeline, Captions, ClipSetup, Processing, Results, Export,
    Settings, Calendar, Projects, Search
}

/// <summary>Root app state: layout, theme, navigation, sample seed for screenshots.</summary>
public sealed class AppViewModel
{
    public LayoutStore Store { get; }
    public MobileUndo History { get; } = new();
    public MobileProject Project { get; set; } = new();
    public List<MobileProject> Library { get; } = new();
    public AppScreen Screen { get; set; } = AppScreen.Home;
    public AppScreen Sheet { get; set; } = AppScreen.Home;
    public bool SheetOpen { get; set; }
    public string Query { get; set; } = "";
    public double Time { get; set; }
    public string? SelectedClipId { get; set; }
    public int FeedIndex { get; set; }
    public bool Playing { get; set; }
    public bool ShowGrid { get; set; }
    /// <summary>True when Clips was opened from Home's All link, so that screen can show a back button.</summary>
    public bool ClipsPushed { get; set; }
    /// <summary>True after Try a sample or a screenshot run. Normal launches leave this false.</summary>
    public bool SampleLibrary { get; set; }
    public int GuidedStep { get; set; } = 1;
    public string GuidedKind { get; set; } = "Sermon clip";
    public AutoClipRequest ClipRequest { get; } = new();
    public AutoClipProgress ClipProgress { get; } = new();
    public string? LastExport { get; set; }
    public string Status { get; set; } = "";
    public bool NotifyWhenDone { get; set; } = true;
    public int ExportHeight { get; set; } = 1080;
    public int ExportFps { get; set; } = 30;
    public bool SaveToPhotos { get; set; } = true;
    public bool ShareAfter { get; set; } = true;
    public bool AddToCalendar { get; set; } = true;
    public double PickerZoom { get; set; } = 1;
    public event Action? Changed;

    public AppViewModel(LayoutStore store) => Store = store;

    public MobileLayoutKind Layout => Store.Layout;
    public ThemeMode Mode => Store.Mode;
    public Palette Pal => Store.Colors;
    public bool Plain => Store.UsePlainLanguage;

    public void Go(AppScreen screen)
    {
        Screen = screen;
        if (screen is AppScreen.Captions or AppScreen.Export) { Sheet = screen; SheetOpen = true; }
        else SheetOpen = false;
        Notify();
    }

    public void SetLayout(MobileLayoutKind layout) { Store.Layout = layout; Notify(); }
    public void SetMode(ThemeMode mode) { Store.Mode = mode; Notify(); }

    public void Notify() => Changed?.Invoke();

    public void SeedSampleLibrary()
    {
        Library.Clear();
        SampleLibrary = true;
        Library.Add(SampleProject("Grace in the Storm", 48 * 60 + 12, true));
        Library.Add(SampleProject("Youth Night recap", 3 * 60 + 40, false));
        Library.Add(SampleProject("Easter invite", 30, false));
        Library.Add(SampleProject("Baptism Sunday", 6 * 60 + 5, false));
        Project = Library[0];
        SeedTranscript(Project);
        SeedShorts(Project);
        Time = 12.4;
        SelectedClipId = Project.Clips.FirstOrDefault()?.Id;
    }

    public static MobileProject SampleProject(string name, double seconds, bool vertical)
    {
        var p = new MobileProject { Name = name, Vertical = vertical, AutoReframe = vertical, EditedUtc = DateTime.UtcNow };
        var media = new MobileMedia
        {
            Name = name + ".mp4", Path = "", Kind = MobileMediaKind.Video,
            Duration = seconds, Width = vertical ? 1080 : 1920, Height = vertical ? 1920 : 1080, HasAudio = true,
        };
        MobileTimeline.AddClip(p, media);
        if (seconds > 20)
        {
            // keep a 48s working cut for the editor sample
            MobileTimeline.Trim(p, p.Clips[0].Id, 12 * 60 + 4, 12 * 60 + 4 + Math.Min(52, seconds));
        }
        MobileTimeline.AddTitle(p, name, 0.2, 3);
        p.CaptionPreset = "karaoke-gold";
        p.BurnCaptions = true;
        return p;
    }

    public static void SeedTranscript(MobileProject p)
    {
        var segs = new (double, double, string)[]
        {
            (0.0, 1.4, "So, um,"),
            (1.4, 4.2, "when the storm doesn't stop,"),
            (4.2, 6.8, "Jesus didn't panic."),
            (6.8, 10.4, "He stood up and said, peace, be still."),
            (10.4, 12.0, "you know, like,"),
            (12.0, 15.5, "and the wind obeyed."),
        };
        MobileAutoClip.ApplyWords(p, segs);
        // mark sample fillers as struck for the Clip First editor mock
        foreach (var w in p.Words)
            if (w.Text.Contains("um", StringComparison.OrdinalIgnoreCase) || w.Text.Contains("like", StringComparison.OrdinalIgnoreCase) || w.Text.StartsWith("So", StringComparison.OrdinalIgnoreCase) || w.Text.Contains("know", StringComparison.OrdinalIgnoreCase))
                w.Struck = true;
    }

    public static void SeedShorts(MobileProject p)
    {
        p.Shorts =
        [
            MakeShort("When the storm doesn't stop", 92, 95, 88, 91, 52, "Opens with a question, resolves with the verse"),
            MakeShort("Peace isn't the absence of wind", 87, 84, 90, 88, 41, "Lands a payoff line"),
            MakeShort("Mark 4:39 — Peace, be still", 84, 80, 86, 87, 34, "keeps a Scripture reading"),
            MakeShort("Your boat is not too small", 78, 76, 79, 80, 58, "opens on a spoken line"),
            MakeShort("The wind still knows his voice", 76, 74, 78, 77, 47, "explains a point or lesson"),
            MakeShort("Stay in the boat", 74, 72, 76, 75, 39, "length sits in the Shorts sweet spot"),
            MakeShort("He is in the storm with you", 71, 70, 73, 72, 44, "talks to the viewer"),
            MakeShort("Peace, be still", 70, 69, 71, 70, 33, "opens with a hook phrase"),
        ];
        p.Shorts[0].Liked = true;
        p.Shorts[1].Liked = true;
        p.Shorts[2].Liked = true;
    }

    static MobileShort MakeShort(string title, int score, int hook, int flow, int value, double dur, string reason) => new()
    {
        Title = title, Score = score, Hook = hook, Flow = flow, Value = value,
        Start = 12 * 60 + 4, End = 12 * 60 + 4 + dur, Reason = reason,
        HookWhy = hook >= 90 ? "opens on a question" : "opens on a spoken line",
        FlowWhy = "length sits in the Shorts sweet spot",
        ValueWhy = "lands a payoff line",
    };

    public IEnumerable<MobileProject> FilteredLibrary()
    {
        if (string.IsNullOrWhiteSpace(Query)) return Library;
        return Library.Where(p => p.Name.Contains(Query, StringComparison.OrdinalIgnoreCase));
    }

    public IEnumerable<MobileShort> VisibleShorts()
    {
        var list = Project.Shorts.Where(s => !s.Skipped);
        if (Screen == AppScreen.Results && Layout == MobileLayoutKind.ClipFeed && !ShowGrid)
            return list;
        return list.OrderByDescending(s => s.Score);
    }

    public MobileShort? CurrentShort()
    {
        var list = VisibleShorts().ToList();
        if (list.Count == 0) return null;
        FeedIndex = Math.Clamp(FeedIndex, 0, list.Count - 1);
        return list[FeedIndex];
    }

    public void LikeCurrent()
    {
        var s = CurrentShort();
        if (s != null) s.Liked = !s.Liked;
        Notify();
    }

    public void SkipCurrent()
    {
        var s = CurrentShort();
        if (s != null) s.Skipped = true;
        FeedIndex = Math.Min(FeedIndex, Math.Max(0, VisibleShorts().Count() - 1));
        Notify();
    }

    public bool Undo()
    {
        bool ok = History.Undo(Project);
        if (ok) Notify();
        return ok;
    }

    public bool Redo()
    {
        bool ok = History.Redo(Project);
        if (ok) Notify();
        return ok;
    }

    public void Edit(Action<MobileProject> change)
    {
        History.Capture(Project);
        change(Project);
        Project.EditedUtc = DateTime.UtcNow;
        Notify();
    }

    public string HomeTitle => Layout switch
    {
        MobileLayoutKind.StudioBar => "Projects",
        MobileLayoutKind.GoldGlass => "Projects",
        _ => "V-Edit",
    };

    public string[] Tabs => Layout switch
    {
        MobileLayoutKind.StudioBar => new[] { "Projects", "Templates", "Clips", "Me" },
        MobileLayoutKind.GoldGlass => new[] { "Home", "Templates", "Clips", "Me" },
        _ => new[] { "Create", "Clips", "Calendar", "Me" },
    };

    public string PostCaption { get; set; } = "";
    public bool PostYouTube { get; set; } = true;
    public bool PostTikTok { get; set; } = true;
    public bool PostInstagram { get; set; }
    public bool PostFacebook { get; set; }
    public bool SchedulePost { get; set; }
    public DateTime ScheduleAt { get; set; } = new DateTime(2027, 1, 3, 9, 0, 0);
    public string CaptionTab { get; set; } = "Presets";
    public int ResultFilter { get; set; }
    public string ClipPrompt { get; set; } = "";
    public double RangeStart { get; set; } = 240;
    public double RangeEnd { get; set; } = 2670;
    public bool TimelineMode { get; set; }
    public string EditorTool { get; set; } = "Words";
    public int WordsOnScreen { get; set; } = 3;
    public string QualityLabel => ExportHeight >= 2160 ? "4K" : ExportHeight <= 720 ? "720p" : "1080p";

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var vm = new AppViewModel(new LayoutStore(new MemoryPrefStore()));
        C("vm default B", vm.Layout == MobileLayoutKind.ClipFeed);
        C("vm default dark gold", vm.Pal.Gold == "#FFD25A");
        vm.SeedSampleLibrary();
        C("library has 4 projects", vm.Library.Count == 4);
        C("sample shorts 8", vm.Project.Shorts.Count == 8);
        C("liked top 3", vm.Project.Shorts.Count(s => s.Liked) == 3);
        C("B tabs are Create Clips Calendar Me", vm.Tabs.SequenceEqual(new[] { "Create", "Clips", "Calendar", "Me" }));
        vm.SetLayout(MobileLayoutKind.StudioBar);
        C("switch to A", vm.Layout == MobileLayoutKind.StudioBar && vm.Tabs[0] == "Projects");
        vm.SetLayout(MobileLayoutKind.GoldGlass);
        C("C home is Projects", vm.HomeTitle == "Projects");
        vm.SetLayout(MobileLayoutKind.ClipFeed);
        vm.SetMode(ThemeMode.Light);
        C("light C/B palette switches", vm.Mode == ThemeMode.Light);
        vm.Edit(p => MobileTimeline.AddTitle(p, "x", 0, 1));
        C("undo available after edit", vm.History.CanUndo);
        C("undo restores", vm.Undo() && vm.Project.Titles.All(t => t.Text != "x" || t.Text == vm.Project.Name));
        vm.Go(AppScreen.Captions);
        C("captions opens sheet", vm.SheetOpen && vm.Sheet == AppScreen.Captions);
        vm.Query = "Youth";
        C("search filters library", vm.FilteredLibrary().Count() == 1);
        vm.FeedIndex = 0;
        vm.LikeCurrent();
        var liked = vm.Project.Shorts.FirstOrDefault();
        C("like toggles", liked != null && liked.Liked == false);
        var empty = new AppViewModel(new LayoutStore(new MemoryPrefStore()));
        empty.Project = new MobileProject { Name = "Untitled" };
        empty.Library.Add(empty.Project);
        C("empty project has no current short", empty.CurrentShort() == null);
        empty.LikeCurrent();
        empty.SkipCurrent();
        C("like and skip stay safe with no shorts", empty.CurrentShort() == null && empty.Project.Shorts.Count == 0);
        empty.Go(AppScreen.Results);
        C("clips screen opens with no shorts", empty.Screen == AppScreen.Results);
        return fail;
    }
}
