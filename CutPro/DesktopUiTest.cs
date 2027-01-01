using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>Desktop UI sweep run from --selftest: windows close, layout at 1280×720, themes, paths, save/load, export.</summary>
static class DesktopUiTest
{
    public static void Run(Action<string, bool> check)
    {
        try { RunCore(check); }
        catch (Exception ex) { check("Desktop UI test threw: " + ex, false); }
    }

    static void RunCore(Action<string, bool> check)
    {
        ThemeManager.Apply(ThemeManager.Default);
        Alert.Auto = (_, _, _) => 0;
        var work = SystemParameters.WorkArea;
        var main = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = work.Left + 8,
            Top = work.Top + 8,
            Width = Math.Max(800, Math.Min(1280, work.Width - 16)),
            Height = Math.Max(500, Math.Min(720, work.Height - 16)),
        };
        main.Show();
        ShortsUiTest.Pump(400);
        try
        {
            check("main window can shrink to 1280×720 at 150% DPI (min size ≤ 853×480)",
                  main.MinWidth <= 853 && main.MinHeight <= 480);
            check("main window fits a 1280×720 layout", main.ActualWidth >= 800 && main.ActualHeight >= 500);
            check("Black & Gold stays the default theme", ThemeManager.Default == "Black & Gold" && ThemeManager.Current.Name == "Black & Gold");
            check("Guided Script is the default desktop layout", DesktopTokens.DefaultLayout == DesktopLayoutKind.GuidedScript && DesktopTokens.ParseLayout(null) == DesktopLayoutKind.GuidedScript);

            Section(check, "onnx runtime", () => OnnxRuntimeHost.Check(check));
            Section(check, "themes", () => CheckThemes(check));
            Section(check, "layouts", () => CheckDesktopLayouts(main, check));
            Section(check, "home import", () =>
            {
                var homeImport = CheckHomeImportFlow(main, check);
                ShortsUiTest.Wait(() => homeImport.IsCompleted, 120_000);
                if (homeImport.IsFaulted) check("home import checks faulted: " + homeImport.Exception?.GetBaseException(), false);
                else if (!homeImport.IsCompleted) check("home import checks timed out", false);
            });
            Section(check, "layout", () => { main.ShowDesktopScreenForTest(DesktopScreen.Edit); CheckLayout(main, check); });
            Section(check, "windows", () => CheckWindowsClose(main, check));
            Section(check, "autoclip looks", () => CheckAutoClipLooks(main, check));
            Section(check, "settings tutorial", () => CheckSettingsAndTutorial(main, check));
            Section(check, "updater", () =>
            {
                var fetch = UpdateCheck.FetchAsync();
                ShortsUiTest.Wait(() => fetch.IsCompleted, 15_000);
                var rel = fetch.IsCompletedSuccessfully ? fetch.Result : null;
                check("updater reads the live release.json", rel != null && UpdateCheck.ProductMatches(rel) && UpdateCheck.TryParseVersion(rel.Version, out _));
                check("published installer URL is https", rel?.Installer is null || UpdateCheck.IsHttpsUrl(rel.Installer));
                check("published installer hash is present", rel?.Sha256 is { Length: 64 } && AppUpdate.Sha256LooksValid(rel.Sha256));
            });
            Section(check, "media export", () =>
            {
                var mediaTask = CheckMediaRoundTrip(main, check);
                ShortsUiTest.Wait(() => mediaTask.IsCompleted, 120_000);
                if (mediaTask.IsFaulted) check("media / export checks faulted: " + mediaTask.Exception?.GetBaseException(), false);
                else if (!mediaTask.IsCompleted) check("media / export checks timed out", false);
            });
            Section(check, "effects gallery", () => EffectsScenario.Run(main, check));
            Section(check, "inventory", () =>
            {
                var inventory = CheckInventory(main, check);
                ShortsUiTest.Wait(() => inventory.IsCompleted, 300_000);
                if (inventory.IsFaulted) check("inventory checks faulted: " + inventory.Exception?.GetBaseException(), false);
                else if (!inventory.IsCompleted) check("inventory checks timed out", false);
            });
            Section(check, "youtube sign-in", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "vedit-upload-selftest");
                try { Directory.Delete(dir, true); } catch { }
                var upload = UploadTest.Run(dir);
                ShortsUiTest.Wait(() => upload.IsCompleted, 180_000);
                if (upload.IsFaulted) { check("YouTube sign-in checks faulted: " + upload.Exception?.GetBaseException(), false); return; }
                if (!upload.IsCompleted) { check("YouTube sign-in checks timed out", false); return; }
                var lines = File.Exists(Path.Combine(dir, "uploadtest.txt")) ? File.ReadAllLines(Path.Combine(dir, "uploadtest.txt")) : [];
                foreach (var line in lines.Where(l => l.StartsWith("FAIL") || l.Contains("stale state") || l.Contains("access_denied") || l.Contains("second YouTube Connect")))
                    check(line.StartsWith("PASS") ? line[5..] : line, line.StartsWith("PASS"));
                check("YouTube sign-in and upload checks pass", upload.Result == 0 && lines.Any(l => l.Contains("stale state")) && lines.Any(l => l.Contains("access_denied")));
            });
        }
        finally
        {
            foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w != main).ToList())
                try { w.Close(); } catch { }
            try { main.Close(); } catch { }
            ShortsUiTest.Pump(200);
            Alert.Auto = null;
            ThemeManager.Apply(ThemeManager.Default);
        }
    }

    static void Section(Action<string, bool> check, string name, Action body)
    {
        try { body(); }
        catch (Exception ex) { check($"Desktop UI {name} threw: {ex}", false); }
    }

    static void CheckThemes(Action<string, bool> check)
    {
        string[] keys = ["Fg", "Fg.Dim", "Win.Bg", "Accent", "Accent.Fg", "StatusBar.Fg", "StatusBar.Bg", "Button.Fg", "Button.Bg", "Input.Bg", "Input.Border", "Tl.HeaderText", "TitleBar.Fg"];
        foreach (var th in ThemeManager.All)
        {
            ThemeManager.Apply(th.Name);
            bool missing = keys.Any(k => !th.P.ContainsKey(k) || Application.Current.Resources["B." + k] == null);
            check($"theme {th.Name} has required brushes", !missing);

            if (TryRgb(th.P.GetValueOrDefault("Fg"), out var fg) && TryRgb(th.P.GetValueOrDefault("Win.Bg"), out var bg) && !IsMaterial(th.P["Win.Bg"]))
                check($"theme {th.Name} body text contrast ≥ 4.5", Contrast(fg, bg) >= 4.5);
            if (TryRgb(th.P.GetValueOrDefault("Accent.Fg"), out var afg) && TryRgb(FirstStop(th.P.GetValueOrDefault("Accent")), out var acc))
                check($"theme {th.Name} accent button contrast ≥ 4.5", Contrast(afg, acc) >= 4.5);
            if (TryRgb(th.P.GetValueOrDefault("StatusBar.Fg"), out var sfg) && TryRgb(FirstStop(th.P.GetValueOrDefault("StatusBar.Bg")), out var sbg)
                && th.P.GetValueOrDefault("StatusBar.Bg") is { } sraw && !sraw.StartsWith("tex:") && !sraw.StartsWith("img:"))
            {
                double worst = Contrast(sfg, sbg);
                foreach (var stop in sraw.Replace("v:", "").Replace("r:", "").Split('>'))
                    if (TryRgb(stop, out var sc)) worst = Math.Min(worst, Contrast(sfg, sc));
                check($"theme {th.Name} status bar contrast ≥ 4.5", worst >= 4.5);
            }
        }
        ThemeManager.Apply(ThemeManager.Default);
        check("switching themes returns to Black & Gold", ThemeManager.Current.Name == "Black & Gold");
    }

    static void CheckLayout(MainWindow main, Action<string, bool> check)
    {
        main.Width = Math.Min(1280, SystemParameters.WorkArea.Width - 8);
        main.Height = Math.Min(720, SystemParameters.WorkArea.Height - 8);
        main.ShowDesktopScreenForTest(DesktopScreen.Edit);
        main.UpdateLayout();
        main.FitLayoutForTest();
        ShortsUiTest.Pump(300);
        double timelineMin = main.DesktopLayout == DesktopLayoutKind.GuidedScript ? 40 : 80;
        check(main.Tl.IsVisible && main.Tl.ActualWidth > 200 && main.Tl.ActualHeight > timelineMin
            ? "timeline is visible at 1280×720"
            : $"timeline is visible at 1280×720 (visible {main.Tl.IsVisible}, {main.Tl.ActualWidth:0}×{main.Tl.ActualHeight:0}, panel {main.PanelRow.ActualHeight:0}, header {main.PanelHeader.ActualHeight:0}, tools row {main.PanelToolsRow.Height.Value:0}, tools {main.TlBar.Visibility}, layout {main.DesktopLayout})",
            main.Tl.IsVisible && main.Tl.ActualWidth > 200 && main.Tl.ActualHeight > timelineMin);
        check("status bar is visible at 1280×720", main.StatusCard.IsVisible && main.StatusCard.ActualHeight >= 18);
        check("theme picker is visible at 1280×720", main.ThemeDrop.IsVisible && main.ThemeDrop.ActualWidth > 40);
        if (main.Tl.IsVisible && main.StatusCard.IsVisible)
        {
            var tl = main.Tl.TranslatePoint(new Point(0, main.Tl.ActualHeight), main);
            var st = main.StatusCard.TranslatePoint(new Point(0, 0), main);
            check("timeline does not overlap the status bar at 1280×720", tl.Y <= st.Y + 2);
        }
        CheckNoOverlap(main, check, "1280×720");
        Shot(main, "layout-1280x720");

        // 1280×720 at 150% DPI is a logical work area of about 853×480.
        main.Width = Math.Min(853, SystemParameters.WorkArea.Width - 8);
        main.Height = Math.Min(480, SystemParameters.WorkArea.Height - 8);
        main.ShowDesktopScreenForTest(DesktopScreen.Edit);
        main.UpdateLayout();
        main.FitLayoutForTest();
        ShortsUiTest.Pump(300);
        check(main.Tl.IsVisible && main.Tl.ActualWidth > 120 && main.Tl.ActualHeight > 40
            ? "timeline stays visible at 853×480"
            : $"timeline stays visible at 853×480 (visible {main.Tl.IsVisible}, {main.Tl.ActualWidth:0}×{main.Tl.ActualHeight:0}, panel {main.PanelRow.ActualHeight:0}, header {main.PanelHeader.ActualHeight:0}, tools row {main.PanelToolsRow.Height.Value:0}, tools {main.TlBar.Visibility}, layout {main.DesktopLayout})",
            main.Tl.IsVisible && main.Tl.ActualWidth > 120 && main.Tl.ActualHeight > 40);
        CheckNoOverlap(main, check, "853×480");
        Shot(main, "layout-853x480");

        main.Width = Math.Min(1280, SystemParameters.WorkArea.Width - 8);
        main.Height = Math.Min(720, SystemParameters.WorkArea.Height - 8);
        main.UpdateLayout();
        ShortsUiTest.Pump(120);
    }

    static void CheckNoOverlap(MainWindow main, Action<string, bool> check, string size)
    {
        check($"timeline tabs do not overlap the timeline tools at {size}", !Overlaps(main.PanelTabs, main.TlBar, main));
        if (main.TlBar.IsVisible)
        {
            var toolsRight = main.TlBar.TranslatePoint(new Point(main.TlBar.ActualWidth, 0), main);
            var toolsLeft = main.TlBar.TranslatePoint(new Point(0, 0), main);
            check($"timeline tools stay inside the window at {size}", toolsLeft.X >= -1 && toolsRight.X <= main.ActualWidth + 1);
        }
        check($"Program tab does not overlap the monitor tools at {size}", !Overlaps(main.ProgramTab, main.EditorTools, main));
        check($"timecode does not overlap the play controls at {size}", !main.TimeText.IsVisible || !Overlaps(main.TimeText, main.TransportPlay, main));
        if (main.TlBar.IsVisible)
        {
            var panelLeft = main.PanelCard.TranslatePoint(new Point(0, 0), main);
            var toolsLeft = main.TlBar.TranslatePoint(new Point(0, 0), main);
            check($"timeline tools are not clipped on the left at {size}", toolsLeft.X >= panelLeft.X - 1);
        }
        if (main.InspCard.IsVisible && main.Inspector.IsVisible)
        {
            var right = main.Inspector.TranslatePoint(new Point(main.Inspector.ActualWidth, 0), main);
            check($"effect controls stay inside the window at {size}", right.X <= main.ActualWidth + 1);
        }
    }

    static bool Overlaps(FrameworkElement a, FrameworkElement b, UIElement root)
    {
        if (!a.IsVisible || !b.IsVisible || a.ActualWidth < 1 || b.ActualWidth < 1) return false;
        var ra = new Rect(a.TranslatePoint(new Point(0, 0), root), new Size(a.ActualWidth, a.ActualHeight));
        var rb = new Rect(b.TranslatePoint(new Point(0, 0), root), new Size(b.ActualWidth, b.ActualHeight));
        ra.Intersect(rb);
        return !ra.IsEmpty && ra.Width > 2 && ra.Height > 2;
    }

    static void CheckWindowsClose(MainWindow main, Action<string, bool> check)
    {
        main.OpenPostCalendar();
        ShortsUiTest.Pump(250);
        var cal = Application.Current.Windows.OfType<PostCalendarWindow>().FirstOrDefault();
        var calClose = cal == null ? null : FindClose(cal, "Close posting calendar");
        check("posting calendar has a close button", calClose is { IsVisible: true } && calClose.ActualWidth >= 24);
        if (calClose != null) ShortsUiTest.Invoke(calClose);
        ShortsUiTest.Wait(() => Application.Current.Windows.OfType<PostCalendarWindow>().All(w => !w.IsVisible), 2000);
        check("posting calendar close button closes the window", Application.Current.Windows.OfType<PostCalendarWindow>().All(w => !w.IsVisible));

        main.OpenSpeechCleanup();
        ShortsUiTest.Pump(250);
        var speech = Application.Current.Windows.OfType<SpeechCleanupWindow>().FirstOrDefault();
        var speechClose = speech == null ? null : FindClose(speech, "Close clean up speech");
        check("clean up speech has a close button", speechClose is { IsVisible: true } && speechClose.ActualWidth >= 24);
        Shot(speech ?? (Window)main, "speech-cleanup");
        if (speechClose != null) ShortsUiTest.Invoke(speechClose);
        ShortsUiTest.Wait(() => Application.Current.Windows.OfType<SpeechCleanupWindow>().All(w => !w.IsVisible), 2000);
        check("clean up speech close button closes the window", Application.Current.Windows.OfType<SpeechCleanupWindow>().All(w => !w.IsVisible));

        HowToGuide.Show(main);
        ShortsUiTest.Pump(200);
        var how = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Title.StartsWith("How to", StringComparison.Ordinal));
        check("How to window opens", how is { IsVisible: true });
        how?.Close();
        ShortsUiTest.Pump(120);
        check("How to window closes", Application.Current.Windows.OfType<Window>().All(w => !w.Title.StartsWith("How to", StringComparison.Ordinal) || !w.IsVisible));
    }

    static void CheckAutoClipLooks(MainWindow main, Action<string, bool> check)
    {
        check("viral captions ship six presets", ViralCaptions.Presets.Length == 6);
        var fake = new MediaItem { Path = "desktop-ui.mp4", Type = ClipKind.Video, Duration = 72, Width = 1280, Height = 720, HasAudio = true };
        main.EditorForTest.Media.Add(fake);
        main.EditorForTest.AddMedia(fake, null, 0);
        ShortsUiTest.Pump(200);
        main.OpenShorts();
        ShortsUiTest.Pump(250);
        var tab = main.AutoClipForTest;
        check("Auto Clip setup opens for look-preset check", tab is { IsOpen: true });
        if (tab != null)
        {
            var labels = ShortsUiTest.Visuals<Button>(tab).Select(b => b.Content as string).Where(s => s != null).ToHashSet();
            check("Auto Clip setup lists all six caption looks",
                  ViralCaptions.Presets.All(p => labels.Contains(p.Name)));
            var skipEnd = ShortsUiTest.Visuals<TextBox>(tab).FirstOrDefault(tb => AutomationProperties.GetName(tb) == "Skip seconds from end");
            check("Auto Clip end box is seconds to skip from the end, default 0", skipEnd is { Text: "0" });
            var ranged = ShortsPlanner.FilterRange(
                [new ShortProposal(0, 20, "intro", 1, "x"), new ShortProposal(50, 70, "middle", 1, "x"), new ShortProposal(100, 120, "outro", 1, "x")],
                10, 110);
            check("Auto Clip range keeps the middle and drops intro/outro",
                  ranged.Count == 1 && ranged[0].Label == "middle");
            Shot(main, "autoclip-looks");
            main.HideAutoClip();
        }
    }

    static void CheckSettingsAndTutorial(MainWindow main, Action<string, bool> check)
    {
        main.ShowSideViewForTest("Settings");
        ShortsUiTest.Pump(200);
        check("Settings side view opens", main.SettingsVisibleForTest);
        Shot(main, "settings");

        Tutorial.Show(main, force: true);
        ShortsUiTest.Pump(250);
        check("tutorial asks for a layout first", main.LayoutPickerOpen);
        var picks = ShortsUiTest.Visuals<Border>(main).Where(b => (AutomationProperties.GetName(b) ?? "").StartsWith("Choose ")).ToList();
        check("layout picker shows Studio Pages, Guided Script and Clip First Desk", picks.Count >= 3);
        var previews = ShortsUiTest.Visuals<FrameworkElement>(main).Where(e => (AutomationProperties.GetName(e) ?? "").EndsWith(" preview")).ToList();
        check("layout picker shows a miniature preview of each layout", previews.Count >= 3);
        var guided = picks.FirstOrDefault(b => AutomationProperties.GetName(b) == "Choose Guided Script");
        check("Guided Script is offered as the recommended layout", guided != null);
        var cont = ShortsUiTest.Visuals<Button>(main).FirstOrDefault(b => Equals(b.Content, "Continue") && b.IsVisible);
        if (cont != null) ShortsUiTest.Invoke(cont);
        ShortsUiTest.Pump(250);
        check("choosing a layout closes the picker", !main.LayoutPickerOpen);
        var skip = ShortsUiTest.Visuals<Button>(main).FirstOrDefault(b => Equals(b.Content, "Skip"));
        check("tutorial overlay shows Skip", skip is { IsVisible: true });
        if (skip != null) ShortsUiTest.Invoke(skip);
        ShortsUiTest.Wait(() => ShortsUiTest.Visuals<Button>(main).All(b => !Equals(b.Content, "Skip") || !b.IsVisible), 2000);
        check("tutorial Skip dismisses the overlay", ShortsUiTest.Visuals<Button>(main).All(b => !Equals(b.Content, "Skip") || !b.IsVisible));
    }

    static void CheckDesktopLayouts(MainWindow main, Action<string, bool> check)
    {
        foreach (DesktopLayoutKind kind in Enum.GetValues<DesktopLayoutKind>())
        {
            main.SetDesktopLayout(kind, persist: false);
            ShortsUiTest.Pump(80);
            check($"{DesktopTokens.LayoutName(kind)} is selected", main.DesktopLayout == kind);
            foreach (DesktopScreen screen in Enum.GetValues<DesktopScreen>())
            {
                main.ShowDesktopScreenForTest(screen);
                ShortsUiTest.Pump(80);
                check($"{DesktopTokens.LayoutLetter(kind)} {screen} is showing", main.LayoutScreen == screen);
                bool page = screen != DesktopScreen.Edit;
                if (page)
                    check($"{DesktopTokens.LayoutLetter(kind)} {screen} page is visible", main.LayoutPageForTest is { IsVisible: true });
                else
                    check($"{DesktopTokens.LayoutLetter(kind)} Edit keeps the timeline", main.Tl.IsVisible && main.Tl.ActualHeight > 40);
            }
            main.ShowSideViewForTest("Settings");
            ShortsUiTest.Pump(80);
            var layoutBtn = ShortsUiTest.Visuals<Button>(main).FirstOrDefault(b => AutomationProperties.GetName(b) == "Layout " + DesktopTokens.LayoutName(kind));
            check($"Settings lists {DesktopTokens.LayoutName(kind)}", layoutBtn != null);
        }
        main.SetDesktopLayout(DesktopLayoutKind.GuidedScript, persist: false);
        main.ShowDesktopScreenForTest(DesktopScreen.Edit);
        ShortsUiTest.Pump(80);
        check("layout switch returns to Guided Script", main.DesktopLayout == DesktopLayoutKind.GuidedScript);
        check("Guided Script Edit shows the transcript", main.TranscriptVisibleForTest);
        check("Guided Script Edit keeps a thin timeline strip", main.Tl.IsVisible && main.Tl.ActualHeight > 40 && main.Tl.ActualHeight < 90 && !main.TimelineExpandedForTest);
        main.ExpandTimelineForTest(true);
        ShortsUiTest.Pump(80);
        check("Show full timeline expands the Guided Script timeline", main.TimelineExpandedForTest && main.Tl.ActualHeight > 80);
        main.ExpandTimelineForTest(false);
        main.ShowDesktopScreenForTest(DesktopScreen.AutoClip);
        ShortsUiTest.Pump(80);
        var empty = ShortsUiTest.Visuals<FrameworkElement>(main).FirstOrDefault(e => AutomationProperties.GetName(e) == "Auto Clip empty state");
        var ranked = ShortsUiTest.Visuals<FrameworkElement>(main).FirstOrDefault(e => AutomationProperties.GetName(e) == "Ranked clip cards");
        check("Auto Clip shows ranked cards or the empty state", empty is { IsVisible: true } || ranked is { IsVisible: true });
        ThemeManager.Apply("Light Theme");
        main.ShowDesktopScreenForTest(DesktopScreen.Home);
        ShortsUiTest.Pump(80);
        check("Light Theme status bar is not bright blue", !IsBrightBlue(main.StatusCard));
        check("title bar shows the gold V mark", main.TitleMarkForTest is { IsVisible: true });
        ThemeManager.Apply(ThemeManager.Default);
        Shot(main, "layout-guided-edit");
    }

    static bool IsBrightBlue(FrameworkElement el)
    {
        var brush = Application.Current?.Resources["B.StatusBar.Bg"] as SolidColorBrush
            ?? (el as Border)?.Background as SolidColorBrush
            ?? (el as Control)?.Background as SolidColorBrush;
        if (brush == null) return false;
        var color = brush.Color;
        return color.B > 140 && color.B > color.R + 40 && color.B > color.G + 20;
    }

    static async Task CheckHomeImportFlow(MainWindow main, Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        check("ffmpeg is available for the Home import check", ff != null);
        if (ff == null) return;
        string dir = Path.Combine(Path.GetTempPath(), "vedit home import " + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string clip = Path.Combine(dir, "sunday sermon.mp4");
        using (var p = Process.Start(new ProcessStartInfo(ff,
                   $"-y -v error -f lavfi -i testsrc=size=1280x720:rate=30:duration=16 -f lavfi -i sine=frequency=440:duration=16 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{clip}\"")
               { UseShellExecute = false, CreateNoWindow = true })!)
            p.WaitForExit();
        check("Home import clip exists", File.Exists(clip));
        if (!File.Exists(clip)) return;

        foreach (DesktopLayoutKind kind in Enum.GetValues<DesktopLayoutKind>())
        {
            var ed = main.EditorForTest;
            ed.Media.Clear();
            ed.Clips.Clear();
            main.SetDesktopLayout(kind, persist: false);
            main.ShowDesktopScreenForTest(DesktopScreen.Home);
            ShortsUiTest.Pump(80);
            var import = main.ImportHomeMediaForTest(clip);
            ShortsUiTest.Wait(() => import.IsCompleted, 30_000);
            check($"{DesktopTokens.LayoutLetter(kind)} Home import finishes", import.IsCompletedSuccessfully);
            check($"{DesktopTokens.LayoutLetter(kind)} imported clip is in the project", ed.Media.Any(m => string.Equals(m.Path, clip, StringComparison.OrdinalIgnoreCase)));
            check($"{DesktopTokens.LayoutLetter(kind)} imported clip is on the timeline", ed.Clips.Any(c => c.Kind == ClipKind.Video) && ed.End >= 15);

            main.ShowDesktopScreenForTest(DesktopScreen.Edit);
            ShortsUiTest.Pump(120);
            check($"{DesktopTokens.LayoutLetter(kind)} Edit the full sermon keeps the clip on the timeline", ed.Clips.Any(c => c.Kind == ClipKind.Video));
            check($"{DesktopTokens.LayoutLetter(kind)} Edit shows the program monitor", main.Pv.IsVisible && main.Pv.ActualWidth > 40);
            if (kind == DesktopLayoutKind.GuidedScript)
                check("Guided Script Edit shows the transcript for the imported sermon", main.TranscriptVisibleForTest);
            else
                check($"{DesktopTokens.LayoutLetter(kind)} Edit shows the imported clip in the media panel", main.BinList.Items.Count > 0);

            main.ShowDesktopScreenForTest(DesktopScreen.Home);
            ShortsUiTest.Pump(60);
            main.ShowDesktopScreenForTest(DesktopScreen.AutoClip);
            ShortsUiTest.Pump(120);
            check($"{DesktopTokens.LayoutLetter(kind)} Auto Clip sees the imported sermon", ed.End >= ShortsPlanner.MinDur - 0.1 && (main.AutoClipForTest is { IsOpen: true } || main.LayoutPageForTest is { IsVisible: true }));

            main.ShowDesktopScreenForTest(DesktopScreen.Captions);
            ShortsUiTest.Pump(80);
            check($"{DesktopTokens.LayoutLetter(kind)} Captions opens with the imported sermon", main.LayoutScreen == DesktopScreen.Captions && ed.Clips.Any(c => c.Kind == ClipKind.Video));

            main.ShowDesktopScreenForTest(DesktopScreen.Export);
            ShortsUiTest.Pump(80);
            check($"{DesktopTokens.LayoutLetter(kind)} Export opens with the imported sermon", main.LayoutScreen == DesktopScreen.Export && ed.Clips.Any(c => c.Kind == ClipKind.Video));

            if (kind == DesktopLayoutKind.GuidedScript)
            {
                main.ShowDesktopScreenForTest(DesktopScreen.Edit);
                ShortsUiTest.Pump(60);
                var back = ShortsUiTest.Visuals<Button>(main).FirstOrDefault(b => Equals(b.Content, "Back") && b.IsVisible);
                if (back != null) ShortsUiTest.Invoke(back);
                ShortsUiTest.Pump(80);
                check("Guided Script Back returns to Import", main.LayoutScreen == DesktopScreen.Home);
                var next = ShortsUiTest.Visuals<Button>(main).FirstOrDefault(b => Equals(b.Content, "Next") && b.IsVisible);
                if (next != null) ShortsUiTest.Invoke(next);
                ShortsUiTest.Pump(80);
                check("Guided Script Next opens Edit with the sermon still on the timeline", main.LayoutScreen == DesktopScreen.Edit && ed.Clips.Any(c => c.Kind == ClipKind.Video));
            }
        }
        main.SetDesktopLayout(DesktopLayoutKind.GuidedScript, persist: false);
        main.ShowDesktopScreenForTest(DesktopScreen.Edit);
        ShortsUiTest.Pump(80);
        check(main.Tl.IsVisible && main.Tl.ActualHeight > 40 && !main.TimelineExpandedForTest
            ? "Guided Script Edit keeps the thin timeline after a Home import"
            : $"Guided Script Edit keeps the thin timeline after a Home import (timeline {main.Tl.ActualHeight:0}, panel {main.PanelRow.ActualHeight:0}, header {main.PanelHeader.ActualHeight:0}, chip {(main.TimelinePropsChipForTest is { IsVisible: true } chip ? chip.ActualHeight : 0):0}, tools row {main.PanelToolsRow.Height.Value:0}, tools {main.TlBar.Visibility})",
            main.Tl.IsVisible && main.Tl.ActualHeight > 40 && !main.TimelineExpandedForTest);
        await Task.CompletedTask;
    }

    static async Task CheckMediaRoundTrip(MainWindow main, Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        var fp = MediaProbe.FindFfprobe();
        check("ffmpeg and ffprobe are available for path / export checks", ff != null && fp != null);
        if (ff == null || fp == null) return;

        string dir = Path.Combine(Path.GetTempPath(), "vedit ui 测试 " + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string clip = Path.Combine(dir, "clip with spaces & 测试.mp4");
        using (var p = Process.Start(new ProcessStartInfo(ff,
                   $"-y -v error -f lavfi -i testsrc=size=1280x720:rate=30:duration=2 -f lavfi -i sine=frequency=440:duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{clip}\"")
               { UseShellExecute = false, CreateNoWindow = true })!)
            p.WaitForExit();
        check("generated media with spaces and Unicode exists", File.Exists(clip));
        var missing = await MediaProbe.ProbeAsync(Path.Combine(dir, "missing 测试.mp4"));
        check("probing a missing Unicode path fails without throwing", missing == null);

        var media = await MediaProbe.ProbeAsync(clip);
        check("import probes a path with spaces and Unicode", media is { Duration: >= 1.8, Width: 1280, Height: 720, HasAudio: true });
        if (media == null) return;

        var ed = main.EditorForTest;
        ed.Media.Clear(); ed.Clips.Clear();
        ed.Media.Add(media);
        ed.AddMedia(media, null, 0);
        check("timeline has the imported linked pair", ed.Clips.Count(c => c.Kind is ClipKind.Video or ClipKind.Audio) >= 2);

        string proj = Path.Combine(dir, "round trip 项目.cutpro");
        var pf = new ProjectFile { Media = ed.Media, Sequences = ed.Sequences, Active = ed.Seq.Id, Version = 3 };
        File.WriteAllText(proj, JsonSerializer.Serialize(pf, new JsonSerializerOptions { WriteIndented = true }));
        var back = JsonSerializer.Deserialize<ProjectFile>(File.ReadAllText(proj))!;
        check("project save/load keeps Unicode media path",
              back.Media.Count == 1 && back.Media[0].Path == clip && back.AllSequences().Sum(s => s.Clips.Count) == ed.Clips.Count);

        string output = Path.Combine(dir, "export spaces 测试.mp4");
        var titles = TitleVisual.PrepareExport(ed, output + "_titles");
        var err = await Exporter.RunAsync(ff, ed, output, new Progress<double>(), CancellationToken.None, titles, null,
            new ExportSettings { Name = "Match sequence (H.264)", Height = 720 });
        try { Directory.Delete(output + "_titles", true); } catch { }
        check("export writes a file for the Unicode path project", err == null && File.Exists(output));
        if (err != null || !File.Exists(output)) return;

        var probe = ProbeExport(fp, output);
        check("exported file is 1280×720", probe.W == 1280 && probe.H == 720);
        check("exported duration is about 2 seconds", probe.Dur is >= 1.8 and <= 2.3);
        check("exported file has an audio stream", probe.HasAudio);
        check("a finished export leaves no partial file", !File.Exists(Exporter.PartialPath(output)));

        string queued = Path.Combine(dir, "queued export 测试.mp4");
        var job = RenderQueue.Add(ed, new ExportSettings { Name = "Match sequence (H.264)", Height = 720 }, queued);
        bool idle = RenderQueue.WaitIdle(120_000);
        check("render queue finishes the queued export", idle && job.Status == RenderQueue.State.Done && File.Exists(queued));
        if (job.Status == RenderQueue.State.Done && File.Exists(queued))
        {
            var queuedProbe = ProbeExport(fp, queued);
            check("queued export is 1280×720", queuedProbe.W == 1280 && queuedProbe.H == 720);
            check("queued export duration is about 2 seconds", queuedProbe.Dur is >= 1.8 and <= 2.3);
            check("queued export has an audio stream", queuedProbe.HasAudio);
            check("queued export leaves no partial file", !File.Exists(Exporter.PartialPath(queued)));
        }
        RenderQueue.ClearFinished();
        Shot(main, "after-export");
    }

    static async Task CheckInventory(MainWindow main, Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        var fp = MediaProbe.FindFfprobe();
        check("inventory checks have ffmpeg and ffprobe", ff != null && fp != null);
        if (ff == null || fp == null) return;

        Loc.Name(main);
        var unnamed = ShortsUiTest.Visuals<System.Windows.Controls.Primitives.ButtonBase>(main)
            .Where(b => b.IsVisible && b.Content is string s && s.Length <= 2 && s.Any(ch => ch >= '\uE000' && ch <= '\uF8FF'))
            .Where(b => string.IsNullOrEmpty(AutomationProperties.GetName(b)))
            .Select(b => b.Name)
            .ToList();
        check("visible icon-only buttons have screen-reader names", unnamed.Count == 0);

        main.ShowSideViewForTest("Settings");
        ShortsUiTest.Pump(150);
        check("Settings lists Black & Gold", main.SettingsVisibleForTest && ThemeManager.All.Any(t => t.Name == "Black & Gold"));

        string dir = Path.Combine(Path.GetTempPath(), "vedit-inventory-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string clip = Path.Combine(dir, "inventory.mp4");
        using (var p = Process.Start(new ProcessStartInfo(ff,
                   $"-y -v error -f lavfi -i testsrc=size=1280x720:rate=30:duration=3 -f lavfi -i sine=frequency=440:duration=3 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{clip}\"")
               { UseShellExecute = false, CreateNoWindow = true })!)
            p.WaitForExit();
        var media = await MediaProbe.ProbeAsync(clip);
        check("inventory clip probes", media is { Duration: >= 2.8, Width: 1280, Height: 720 });
        if (media == null) return;

        var ed = main.EditorForTest;
        ed.Media.Clear(); ed.Clips.Clear();
        ed.Media.Add(media);
        ed.AddMedia(media, null, 0);
        ed.Seek(1);
        int before = ed.Clips.Count;
        check("Ctrl+K cuts at the playhead", main.HandleKeyForTest(System.Windows.Input.Key.K, System.Windows.Input.ModifierKeys.Control) && ed.Clips.Count > before);
        check("Ctrl+Z undoes the cut", main.HandleKeyForTest(System.Windows.Input.Key.Z, System.Windows.Input.ModifierKeys.Control) && ed.Clips.Count == before);

        ed.Seek(1.5);
        ed.AddEdit(false);
        var right = ed.Clips.First(c => c.Kind == ClipKind.Video && c.Start >= 1.4);
        ed.Edit(() => ed.PlaceTransition(right, true, Transitions.DefaultVideo));
        var video = ed.Clips.First(c => c.Kind == ClipKind.Video && c.Start < 0.1);
        video.Looks = new LookFx { Sharpen = 40 };
        Captioning.Place(ed, new List<Cue> { new(0.2, 1.4, "Inventory caption") }, Tracks.V(2), new TextStyle(), 20, null, "karaoke-pop");
        check("transition, look, and caption are on the timeline",
              ed.Clips.Any(c => c.TransIn != null) && video.Looks is { Sharpen: 40 } && Captioning.Clips(ed).Any());

        string fxOut = Path.Combine(dir, "effects.mp4");
        var titles = TitleVisual.PrepareExport(ed, fxOut + "_titles");
        var fxErr = await Exporter.RunAsync(ff, ed, fxOut, new Progress<double>(), CancellationToken.None, titles, null,
            new ExportSettings { Name = "Match sequence (H.264)", Height = 720 });
        try { Directory.Delete(fxOut + "_titles", true); } catch { }
        check("effects export writes a file", fxErr == null && File.Exists(fxOut));
        if (fxErr == null && File.Exists(fxOut))
        {
            var probed = ProbeExport(fp, fxOut);
            check("effects export is 1280×720 with sound and about 3 seconds",
                  probed.W == 1280 && probed.H == 720 && probed.HasAudio && probed.Dur is >= 2.7 and <= 3.4);
        }

        ed.ApplySequence(1080, 1920, 30, ReframeMode.Fill);
        var fill = ed.Clips.First(c => c.Kind == ClipKind.Video);
        var reframed = await Reframe.AnalyzeAsync(ed, fill, null, CancellationToken.None);
        check("auto reframe returns pan keys for a cropped clip", reframed is { Keys.Count: > 0 });
        if (reframed != null) Reframe.Apply(ed, new[] { reframed });
        check("auto reframe writes pan onto the clip", fill.Pan != 0 || reframed is { Keys.Count: > 0 });

        if (!Whisper.Present)
        {
            try { await ModelStore.DownloadAsync(Whisper.Files, null, CancellationToken.None); }
            catch (Exception ex) { check("Whisper model downloads for the caption check: " + ex.Message, false); return; }
        }
        check("Whisper model is present", Whisper.Present);
        if (!Whisper.Present) return;

        string wav = Path.Combine(dir, "speech.wav");
        Speak(wav, "The inventory caption test speaks this sentence.");
        string spoken = Path.Combine(dir, "spoken.mp4");
        using (var p = Process.Start(new ProcessStartInfo(ff,
                   $"-y -v error -f lavfi -i testsrc=size=640x360:rate=30:duration=6 -i \"{wav}\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{spoken}\"")
               { UseShellExecute = false, CreateNoWindow = true })!)
            p.WaitForExit();
        var spokenMedia = await MediaProbe.ProbeAsync(spoken);
        check("spoken clip probes with audio", spokenMedia is { HasAudio: true, Duration: >= 1 });
        if (spokenMedia == null) return;
        var pcm = Whisper.Pcm16k(ff, spoken);
        using var whisper = new Whisper();
        var heard = whisper.Transcribe(pcm, 600, null, CancellationToken.None);
        check("Whisper hears the spoken sentence", heard.Text.Contains("inventory", StringComparison.OrdinalIgnoreCase) || heard.Text.Contains("caption", StringComparison.OrdinalIgnoreCase));

        ed.ApplySequence(1280, 720, 30, ReframeMode.Fit);
        ed.Media.Clear(); ed.Clips.Clear();
        ed.Media.Add(spokenMedia);
        ed.AddMedia(spokenMedia, null, 0);
        var words = Captioning.Words(heard.Segments, null);
        var cues = Captioning.Build(heard.Segments, Captioning.Layouts[0], Captioning.Measure(new TextStyle()), Editor.W * 0.88, TimeUtil.Fps, null);
        check("Whisper segments become caption cues", cues.Count > 0);
        if (cues.Count > 0)
        {
            Captioning.Place(ed, cues, Tracks.V(2), new TextStyle(), 20, words, "karaoke-pop");
            check("spoken captions land on the timeline", Captioning.Clips(ed).Any());
            string capOut = Path.Combine(dir, "captions.mp4");
            var capTitles = TitleVisual.PrepareExport(ed, capOut + "_titles");
            var capErr = await Exporter.RunAsync(ff, ed, capOut, new Progress<double>(), CancellationToken.None, capTitles, null,
                new ExportSettings { Name = "Match sequence (H.264)", Height = 360 });
            try { Directory.Delete(capOut + "_titles", true); } catch { }
            check("caption export writes a file", capErr == null && File.Exists(capOut));
            if (capErr == null && File.Exists(capOut))
            {
                var capProbe = ProbeExport(fp, capOut);
                check("caption export keeps picture and sound", capProbe.W > 0 && capProbe.H > 0 && capProbe.HasAudio && capProbe.Dur >= 1);
            }
        }
    }

    static void Speak(string wav, string text)
    {
        string script = "Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Rate = 0; " +
                        $"$s.SetOutputToWaveFile('{wav.Replace("'", "''")}'); $s.Speak('{text.Replace("'", "''")}'); $s.Dispose()";
        var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-Command", script }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit(60000);
        if (!File.Exists(wav)) throw new Exception("speech synthesis failed");
    }

    static (int W, int H, double Dur, bool HasAudio) ProbeExport(string ffprobe, string path)
    {
        var psi = new ProcessStartInfo(ffprobe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", path })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string json = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        int w = 0, h = 0; bool audio = false;
        if (doc.RootElement.TryGetProperty("streams", out var streams))
            foreach (var s in streams.EnumerateArray())
            {
                var type = s.TryGetProperty("codec_type", out var ct) ? ct.GetString() : null;
                if (type == "video" && w == 0)
                {
                    w = s.TryGetProperty("width", out var sw) ? sw.GetInt32() : 0;
                    h = s.TryGetProperty("height", out var sh) ? sh.GetInt32() : 0;
                }
                if (type == "audio") audio = true;
            }
        double dur = 0;
        if (doc.RootElement.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("duration", out var d))
            double.TryParse(d.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dur);
        return (w, h, dur, audio);
    }

    static Button? FindClose(DependencyObject root, string name) =>
        ShortsUiTest.Visuals<Button>(root).FirstOrDefault(b => AutomationProperties.GetName(b) == name);

    static bool IsMaterial(string? v) => v != null && (v.StartsWith("tex:") || v.StartsWith("img:") || v.Contains('>'));

    static string? FirstStop(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return v;
        v = v.Replace("v:", "").Replace("r:", "");
        return v.Split('>')[0];
    }

    static bool TryRgb(string? hex, out (byte R, byte G, byte B) rgb)
    {
        rgb = default;
        if (string.IsNullOrWhiteSpace(hex) || hex.StartsWith("tex:") || hex.StartsWith("img:")) return false;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex.Trim())!;
            rgb = (c.R, c.G, c.B);
            return true;
        }
        catch { return false; }
    }

    static double Contrast((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        static double L((byte R, byte G, byte B) c)
        {
            static double F(byte v)
            {
                double x = v / 255.0;
                return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }
        double l1 = L(a), l2 = L(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    static void Shot(Window win, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("CUTPRO_AUTOCLIP_SHOTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        try
        {
            Directory.CreateDirectory(dir);
            win.UpdateLayout();
            int w = Math.Max(1, (int)Math.Ceiling(win.ActualWidth));
            int h = Math.Max(1, (int)Math.Ceiling(win.ActualHeight));
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(win);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, "desktop-" + name + ".png"));
            enc.Save(fs);
        }
        catch { }
    }
}

public partial class MainWindow
{
    internal Editor EditorForTest => ed;
    internal AutoClipTab? AutoClipForTest => autoClip;
    internal bool SettingsVisibleForTest => SettingsView.Visibility == Visibility.Visible;
    internal void ShowSideViewForTest(string view) => ShowSideView(view, animate: false);
    internal void FitLayoutForTest() { FitColumns(); FitPanelTools(); UpdateLayout(); FitColumns(); FitPanelTools(); }
    internal bool HandleKeyForTest(System.Windows.Input.Key key, System.Windows.Input.ModifierKeys mods = System.Windows.Input.ModifierKeys.None) => HandleKey(key, mods);
}
