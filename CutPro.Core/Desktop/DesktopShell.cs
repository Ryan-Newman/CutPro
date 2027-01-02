namespace CutPro;

/// <summary>One navigation target. Labels and shortcuts are data so WPF and Avalonia can share them.</summary>
public sealed record DesktopNavItem(string Id, string Label, DesktopScreen? Screen, string Shortcut);

public sealed record DesktopHomeCard(string Title, string Detail, DesktopScreen Target, bool Recommended);

public sealed record DesktopDestination(string Title, string Detail, bool Selected);

/// <summary>
/// Platform-neutral layout and screen state for the three desktop layouts.
/// Views read this model; they do not own the navigation rules.
/// </summary>
public sealed class DesktopShell
{
    public DesktopLayoutKind Layout { get; private set; } = DesktopTokens.DefaultLayout;
    public DesktopScreen Screen { get; private set; } = DesktopScreen.Home;
    public bool Compact { get; private set; }
    public bool LayoutChosen { get; private set; }
    public DesktopThemeMode Mode { get; private set; } = DesktopThemeMode.Dark;
    public string ThemeName { get; private set; } = "Black & Gold";

    public event Action? Changed;

    public void Load(string? layoutLetter, bool layoutChosen, bool startOnEdit)
    {
        Layout = DesktopTokens.ParseLayout(layoutLetter);
        LayoutChosen = layoutChosen;
        Screen = startOnEdit ? DesktopScreen.Edit : DesktopScreen.Home;
        Changed?.Invoke();
    }

    public void SelectLayout(DesktopLayoutKind layout)
    {
        Layout = layout;
        LayoutChosen = true;
        Changed?.Invoke();
    }

    public void Show(DesktopScreen screen)
    {
        Screen = screen;
        Changed?.Invoke();
    }

    public void SetMode(DesktopThemeMode mode)
    {
        Mode = mode;
        Changed?.Invoke();
    }

    public void SetTheme(string name)
    {
        ThemeName = name;
        if (name.Contains("Light", StringComparison.OrdinalIgnoreCase)) Mode = DesktopThemeMode.Light;
        else if (name.Contains("Dark", StringComparison.OrdinalIgnoreCase) || name.Contains("Black", StringComparison.OrdinalIgnoreCase))
            Mode = DesktopThemeMode.Dark;
        Changed?.Invoke();
    }


    public void SetSize(double width, double height)
    {
        bool compact = DesktopTokens.Compact(width, height);
        if (compact == Compact) return;
        Compact = compact;
        Changed?.Invoke();
    }

    public void Next()
    {
        int step = DesktopTokens.StepOf(Screen);
        Show(DesktopTokens.ScreenOfStep(Math.Min(4, step + 1)));
    }

    public void Back()
    {
        int step = DesktopTokens.StepOf(Screen);
        Show(DesktopTokens.ScreenOfStep(Math.Max(0, step - 1)));
    }

    public string StoreLetter => DesktopTokens.StoreLayout(Layout);

    public IReadOnlyList<DesktopNavItem> NavItems => NavItemsFor(OperatingSystem.IsMacOS());

    public IReadOnlyList<DesktopNavItem> NavItemsFor(bool mac)
    {
        string Key(int n) => mac ? "⌘" + n : "Ctrl+" + n;
        return Layout switch
        {
            DesktopLayoutKind.StudioPages =>
            [
                new("home", "Home", DesktopScreen.Home, Key(1)),
                new("clip", "Auto Clip", DesktopScreen.AutoClip, Key(2)),
                new("edit", "Edit", DesktopScreen.Edit, Key(3)),
                new("cap", "Captions", DesktopScreen.Captions, Key(4)),
                new("exp", "Export", DesktopScreen.Export, Key(5)),
            ],
            DesktopLayoutKind.ClipFirstDesk =>
            [
                new("home", "Home", DesktopScreen.Home, Key(1)),
                new("clip", "Auto Clip", DesktopScreen.AutoClip, Key(2)),
                new("edit", "Edit", DesktopScreen.Edit, Key(3)),
                new("cap", "Captions", DesktopScreen.Captions, Key(4)),
                new("exp", "Export", DesktopScreen.Export, Key(5)),
                new("cal", "Calendar", DesktopScreen.Calendar, Key(6)),
            ],
            _ =>
            [
                new("import", "Import", DesktopScreen.Home, Key(1)),
                new("script", "Script", DesktopScreen.Edit, Key(2)),
                new("clips", "Clips", DesktopScreen.AutoClip, Key(3)),
                new("captions", "Captions", DesktopScreen.Captions, Key(4)),
                new("share", "Share", DesktopScreen.Export, Key(5)),
            ],
        };
    }

    public static IReadOnlyList<DesktopHomeCard> GuidedHomeCards { get; } =
    [
        new("Make Shorts from a sermon", "Recommended · about 4 steps", DesktopScreen.AutoClip, true),
        new("Edit the full sermon", "Trim, titles, music", DesktopScreen.Edit, false),
        new("Just add captions", "Six animated styles", DesktopScreen.Captions, false),
    ];

    public static IReadOnlyList<DesktopDestination> ExportDestinations { get; } =
    [
        new("YouTube video", "16:9 · 1080p", false),
        new("Shorts, Reels, TikTok", "9:16 · 1080 × 1920", true),
        new("Square post", "1:1 · 1080 × 1080", false),
        new("Audio only", "Podcast MP3", false),
    ];

    public static string TutorialTitle(DesktopLayoutKind layout) => layout switch
    {
        DesktopLayoutKind.StudioPages => "Meet Studio Pages",
        DesktopLayoutKind.ClipFirstDesk => "Meet Clip First Desk",
        _ => "Meet Guided Script",
    };

    public static string TutorialBody(DesktopLayoutKind layout) => TutorialBody(layout, OperatingSystem.IsMacOS());

    public static string TutorialBody(DesktopLayoutKind layout, bool mac)
    {
        string mod = mac ? "⌘" : "Ctrl+";
        string enter = mac ? "⌘↩" : "Ctrl+Enter";
        return layout switch
        {
            DesktopLayoutKind.StudioPages => $"Home, Auto Clip, Edit, Captions and Export sit on the page bar. {mod}1 through {mod}5 switch pages.",
            DesktopLayoutKind.ClipFirstDesk => $"The sidebar leads with Auto Clip. {mod}1 through {mod}6 jump Home, Auto Clip, Edit, Captions, Export and Calendar. {mod}B collapses the sidebar.",
            _ => $"Import, Script, Clips, Captions, Share. The transcript is the editing surface. {mod}1 through {mod}5 jump steps, {enter} goes Next.",
        };
    }


    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var shell = new DesktopShell();
        shell.Load(null, false, startOnEdit: false);
        One("shell defaults to Guided Script on Home", shell.Layout == DesktopLayoutKind.GuidedScript && shell.Screen == DesktopScreen.Home);
        One("Guided Script nav is the five steps", shell.NavItems.Count == 5 && shell.NavItems[0].Label == "Import" && shell.NavItems[4].Label == "Share");
        shell.Next();
        One("Next walks Import to Script", shell.Screen == DesktopScreen.Edit);
        shell.SelectLayout(DesktopLayoutKind.StudioPages);
        One("Studio Pages nav starts at Home", shell.NavItems[0].Label == "Home" && shell.LayoutChosen);
        shell.SelectLayout(DesktopLayoutKind.ClipFirstDesk);
        One("Clip First Desk adds Calendar", shell.NavItems.Count == 6 && shell.NavItems[5].Label == "Calendar" && shell.NavItems[5].Screen == DesktopScreen.Calendar);
        shell.SetSize(853, 480);
        One("853×480 is compact", shell.Compact);
        shell.SetSize(1280, 720);
        One("1280×720 is not compact", !shell.Compact);
        One("tutorial copy follows the chosen layout", TutorialTitle(DesktopLayoutKind.GuidedScript) == "Meet Guided Script");
        One("Windows tour keeps Ctrl", TutorialBody(DesktopLayoutKind.GuidedScript, mac: false).Contains("Ctrl+1", StringComparison.Ordinal) && TutorialBody(DesktopLayoutKind.GuidedScript, mac: false).Contains("Ctrl+Enter", StringComparison.Ordinal));
        One("Mac tour uses Command and has no Ctrl",
            !TutorialBody(DesktopLayoutKind.GuidedScript, mac: true).Contains("Ctrl", StringComparison.Ordinal)
            && !TutorialBody(DesktopLayoutKind.StudioPages, mac: true).Contains("Ctrl", StringComparison.Ordinal)
            && !TutorialBody(DesktopLayoutKind.ClipFirstDesk, mac: true).Contains("Ctrl", StringComparison.Ordinal)
            && TutorialBody(DesktopLayoutKind.GuidedScript, mac: true).Contains("⌘1", StringComparison.Ordinal)
            && TutorialBody(DesktopLayoutKind.GuidedScript, mac: true).Contains("⌘↩", StringComparison.Ordinal));
        var macNav = new DesktopShell();
        macNav.Load("B", true, startOnEdit: false);
        One("Mac nav shortcuts use Command", macNav.NavItemsFor(mac: true).All(i => i.Shortcut.StartsWith("⌘", StringComparison.Ordinal) && !i.Shortcut.Contains("Ctrl", StringComparison.Ordinal)));
        One("Windows nav shortcuts keep Ctrl", macNav.NavItemsFor(mac: false).All(i => i.Shortcut.StartsWith("Ctrl+", StringComparison.Ordinal)));
        shell.SetTheme("Black & Gold");
        One("Black & Gold stays the dark default", shell.ThemeName == "Black & Gold" && shell.Mode == DesktopThemeMode.Dark);
        One("export destinations include Shorts", ExportDestinations.Any(d => d.Selected && d.Title.Contains("Shorts")));
        return fail;
    }
}
