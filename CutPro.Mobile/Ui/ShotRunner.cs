using CutPro;

namespace CutPro.Mobile;

/// <summary>Walks every main screen for CI screenshots. Activated by VEDIT_SHOTS=1.
/// VEDIT_SMOKE=1 starts from a saved project with 0 Shorts and taps the real controls.</summary>
public static class ShotRunner
{
    public static bool Active => Flag("VEDIT_SHOTS", "vedit.shots");
    public static bool Smoke => Flag("VEDIT_SMOKE", "vedit.smoke");
    public static bool ImportSmoke => Flag("VEDIT_IMPORT", "vedit.import");

    static bool Flag(string key, string pref)
    {
        if (Environment.GetEnvironmentVariable(key) == "1") return true;
        if (Preferences.Default.Get(pref, false)) return true;
        return LaunchFlag(key);
    }

    static bool LaunchFlag(string key)
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-" + key || args[i] == key) return true;
                if (args[i].StartsWith(key + "=", StringComparison.Ordinal)) return args[i].EndsWith("1");
            }
        }
        catch { }
        return false;
    }

    static string LaunchValue(string key, string fallback)
    {
        var env = Environment.GetEnvironmentVariable(key);
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (key == "VEDIT_LAYOUT")
        {
            var pref = Preferences.Default.Get("vedit.shotLayout", "");
            if (!string.IsNullOrWhiteSpace(pref)) return pref;
        }
        if (key == "VEDIT_MODE")
        {
            var pref = Preferences.Default.Get("vedit.shotMode", "");
            if (!string.IsNullOrWhiteSpace(pref)) return pref;
        }
        if (key == "VEDIT_IMPORT_FILE")
        {
            var pref = Preferences.Default.Get("vedit.importFile", "");
            if (!string.IsNullOrWhiteSpace(pref)) return pref;
        }
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-" + key || args[i] == key) return args[i + 1];
            foreach (var a in args)
                if (a.StartsWith(key + "=", StringComparison.Ordinal)) return a[(key.Length + 1)..];
        }
        catch { }
        return fallback;
    }

    public static string OutDir =>
        Environment.GetEnvironmentVariable("VEDIT_SHOT_DIR")
        ?? Path.Combine(FileSystem.AppDataDirectory, "shots");

    static readonly (AppScreen screen, string name)[] Screens =
    {
        (AppScreen.Home, "home"),
        (AppScreen.ClipSetup, "import"),
        (AppScreen.Results, "results"),
        (AppScreen.Editor, "editor"),
        (AppScreen.Captions, "captions"),
        (AppScreen.Export, "export"),
    };

    public static void Attach(RootPage page)
    {
        var layout = DesignTokens.ParseLayout(LaunchValue("VEDIT_LAYOUT", Preferences.Default.Get("vedit.shotLayout", "B")));
        var mode = DesignTokens.ParseMode(LaunchValue("VEDIT_MODE", Preferences.Default.Get("vedit.shotMode", "dark")));
        ThemeService.Store.Layout = layout;
        ThemeService.Store.Mode = mode;
        ThemeService.Store.FirstRunDone = true;
        page.VmSet();
    }

    /// <summary>Saved library matching a phone that imported two clips and has not found Shorts yet.</summary>
    public static async Task EnsureRealClipAsync()
    {
        string dest = Path.Combine(FileSystem.AppDataDirectory, "portrait-import.mov");
        if (File.Exists(dest) && new FileInfo(dest).Length > 32) return;
        await using var src = await FileSystem.OpenAppPackageFileAsync("kevin-carter-portrait.mp4");
        await using var dst = File.Create(dest);
        await src.CopyToAsync(dst);
    }

    public static string RealClipPath()
    {
        string staged = Path.Combine(FileSystem.AppDataDirectory, "portrait-import.mov");
        if (File.Exists(staged) && new FileInfo(staged).Length > 32) return staged;
        throw new InvalidOperationException("The real talking-head clip is missing.");
    }

    public static void WriteBlankLibrary()
    {
        string root = Path.Combine(FileSystem.AppDataDirectory, "CutPro");
        string projects = Path.Combine(root, "projects");
        Directory.CreateDirectory(projects);
        foreach (var file in Directory.GetFiles(projects, "*.json"))
            File.Delete(file);
        var project = new MobileProject { Name = "Untitled", EditedUtc = DateTime.UtcNow };
        project.Save(Path.Combine(root, "mobile.vedit.json"));
        project.Save(Path.Combine(projects, "Untitled.json"));
    }

    public static void WriteEmptyLibrary()
    {
        string root = Path.Combine(FileSystem.AppDataDirectory, "CutPro");
        string projects = Path.Combine(root, "projects");
        Directory.CreateDirectory(projects);
        foreach (var file in Directory.GetFiles(projects, "*.json"))
            File.Delete(file);
        var project = new MobileProject { Name = "Untitled", EditedUtc = DateTime.UtcNow };
        string path = RealClipPath();
        var first = new MobileMedia
        {
            Name = "clip-a.mp4", Path = path, Kind = MobileMediaKind.Video,
            Duration = SampleMedia.Duration, Width = 1920, Height = 1080, HasAudio = true,
        };
        var second = new MobileMedia
        {
            Name = "clip-b.mp4", Path = path, Kind = MobileMediaKind.Video,
            Duration = SampleMedia.Duration, Width = 1920, Height = 1080, HasAudio = true,
        };
        MobileTimeline.AddClip(project, first);
        MobileTimeline.AddClip(project, second);
        project.Shorts.Clear();
        project.Words.Clear();
        project.Save(Path.Combine(root, "mobile.vedit.json"));
        project.Save(Path.Combine(projects, "Untitled.json"));
    }

    public static async Task RunIfRequested(RootPage page)
    {
        if (ImportSmoke) { await RunImportSmoke(page); return; }
        if (Smoke) { await RunSmoke(page); return; }
        if (!Active) return;
        Directory.CreateDirectory(OutDir);
        var layout = ThemeService.Store.Layout;
        var mode = ThemeService.Store.Mode;
        string prefix = $"{layout}_{mode}";
        bool failed = false;
        async Task Shot(string name)
        {
            await WaitForImportOverlay(page);
            await Task.Delay(700);
            try
            {
                byte[]? stable = await CaptureStableAsync();
                if (stable != null)
                    await File.WriteAllBytesAsync(Path.Combine(OutDir, $"{prefix}_{name}.png"), stable);
            }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
        }
        try
        {
            RootPage.Vm.Go(AppScreen.Home);
            page.Rebuild();
            await Shot("upload");
            await page.ImportVideoAsync(files: false, injected: RealClipPath());
            await FrameLibrary.PeaksForAsync(RootPage.Vm.Project);
            var media = RootPage.Vm.Project.Media.FirstOrDefault();
            if (media == null || !File.Exists(media.Path) || SampleMedia.IsSample(media.Path))
                throw new InvalidOperationException("Screenshot run did not import the real clip.");
            if (string.IsNullOrWhiteSpace(media.ThumbnailPath) || !File.Exists(media.ThumbnailPath))
                throw new InvalidOperationException("Screenshot run did not write a real thumbnail.");
        }
        catch (Exception ex)
        {
            failed = true;
            WriteError(prefix, "import", ex);
        }
        foreach (var (screen, name) in Screens)
        {
            RootPage.Vm.ShowGrid = screen == AppScreen.Results && layout != MobileLayoutKind.ClipFeed;
            RootPage.Vm.TimelineMode = false;
            if (screen == AppScreen.Processing)
            {
                RootPage.Vm.ClipProgress.Fraction = 0.62;
                RootPage.Vm.ClipProgress.Found = RootPage.Vm.Project.Shorts.Take(2).ToList();
            }
            UiGuard.Clear();
            try
            {
                if (screen == AppScreen.Editor)
                    RootPage.Vm.Time = 1.0;
                RootPage.Vm.Go(screen);
                page.Rebuild();
            }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
            if (UiGuard.LastError != null)
            {
                failed = true;
                WriteError(prefix, name, UiGuard.LastError);
            }
            await WaitForImportOverlay(page);
            await Task.Delay(screen is AppScreen.Editor ? 2400 : screen is AppScreen.Captions or AppScreen.Results or AppScreen.Export ? 1800 : 900);
            try
            {
                byte[]? stable = await CaptureStableAsync();
                if (stable != null)
                {
                    string path = Path.Combine(OutDir, $"{prefix}_{name}.png");
                    await File.WriteAllBytesAsync(path, stable);
                }
            }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
        }
        File.WriteAllText(Path.Combine(OutDir, failed ? $"{prefix}_FAIL" : $"{prefix}_DONE"), failed ? "fail" : "ok");
    }

    static async Task RunSmoke(RootPage page)
    {
        Directory.CreateDirectory(OutDir);
        var layout = ThemeService.Store.Layout;
        string prefix = $"smoke_{layout}";
        bool failed = false;
        async Task Step(string name, Func<Task> act)
        {
            UiGuard.Clear();
            try { await act(); }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
            if (UiGuard.LastError != null)
            {
                failed = true;
                WriteError(prefix, name, UiGuard.LastError);
            }
            await WaitForImportOverlay(page);
            await Task.Delay(700);
            try
            {
                byte[]? stable = await CaptureStableAsync();
                if (stable != null)
                    await File.WriteAllBytesAsync(Path.Combine(OutDir, $"{prefix}_{name}.png"), stable);
            }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
        }

        await Step("home", () =>
        {
            if (RootPage.Vm.Project.Shorts.Count != 0 || RootPage.Vm.Project.Clips.Count != 2)
                throw new InvalidOperationException("Smoke library is not the saved 2-clip, 0-Short project.");
            return Task.CompletedTask;
        });

        string homeTab = layout == MobileLayoutKind.ClipFeed ? "Create" : layout == MobileLayoutKind.StudioBar ? "Projects" : "Home";
        foreach (var tab in RootPage.Vm.Tabs)
        {
            string label = tab;
            await Step("tab_" + label, () =>
            {
                if (!Tap(page, label))
                    throw new InvalidOperationException("Could not tap the " + label + " tab.");
                return Task.CompletedTask;
            });
            if (label == "Clips" && !HasText(page, "No Shorts yet"))
            {
                failed = true;
                WriteError(prefix, "tab_Clips", new InvalidOperationException("Clips did not show the empty state."));
            }
            bool clipsTabRoot = label == "Clips" && RootPage.Vm.Screen == AppScreen.Results && !RootPage.Vm.ClipsPushed;
            if (!clipsTabRoot && RootPage.Vm.Screen is AppScreen.Results or AppScreen.Picker or AppScreen.ClipSetup)
            {
                await Step("back_" + label, () =>
                {
                    if (!Tap(page, "chevL") && !Tap(page, "x"))
                        RootPage.Vm.Go(AppScreen.Home);
                    return Task.CompletedTask;
                });
            }
        }

        await Step("all", () =>
        {
            if (!Tap(page, homeTab))
                throw new InvalidOperationException("Could not return to " + homeTab + ".");
            return Task.CompletedTask;
        });
        if (layout == MobileLayoutKind.ClipFeed)
        {
            await Step("all_link", () =>
            {
                if (!Tap(page, "All 0"))
                    throw new InvalidOperationException("Could not tap the All 0 link.");
                return Task.CompletedTask;
            });
            if (!HasText(page, "No Shorts yet"))
            {
                failed = true;
                WriteError(prefix, "all_link", new InvalidOperationException("All 0 did not show the empty state."));
            }
        }

        File.WriteAllText(Path.Combine(OutDir, failed ? $"{prefix}_FAIL" : $"{prefix}_DONE"), failed ? "fail" : "ok");
    }

    static async Task RunImportSmoke(RootPage page)
    {
        Directory.CreateDirectory(OutDir);
        string prefix = "import_ClipFeed";
        bool failed = false;
        async Task Shot(string name)
        {
            await WaitForImportOverlay(page);
            await Task.Delay(700);
            try
            {
                byte[]? stable = await CaptureStableAsync();
                if (stable != null)
                    await File.WriteAllBytesAsync(Path.Combine(OutDir, $"{prefix}_{name}.png"), stable);
            }
            catch (Exception ex)
            {
                failed = true;
                WriteError(prefix, name, ex);
            }
        }

        try
        {
            RootPage.Vm.SetLayout(MobileLayoutKind.ClipFeed);
            RootPage.Vm.Go(AppScreen.Home);
            page.Rebuild();
            await Shot("home_empty");
            if (!HasText(page, "Upload a video"))
                throw new InvalidOperationException("Empty Home did not offer Upload a video.");
            string video = LaunchValue("VEDIT_IMPORT_FILE", "");
            if (string.IsNullOrWhiteSpace(video) || !File.Exists(video))
                video = Path.Combine(FileSystem.AppDataDirectory, "portrait-import.mov");
            if (string.IsNullOrWhiteSpace(video) || !File.Exists(video))
                throw new InvalidOperationException("Import smoke needs the real talking-head clip.");
            VideoImport.TestVideoPath = video;
            await page.ImportVideoAsync(files: false, injected: video);
            await Shot("autoclip");
            var media = RootPage.Vm.Project.Media.FirstOrDefault();
            if (media == null || !File.Exists(media.Path))
                throw new InvalidOperationException("Import did not create a project video.");
            if (string.IsNullOrWhiteSpace(media.ThumbnailPath) || !File.Exists(media.ThumbnailPath))
                throw new InvalidOperationException("Import did not write a thumbnail.");
            if (media.Duration <= 0)
                throw new InvalidOperationException("Import did not read a duration.");
            if (RootPage.Vm.Screen != AppScreen.ClipSetup || !HasText(page, "Find Shorts"))
                throw new InvalidOperationException("Import did not land on Auto Clip setup.");
            RootPage.Vm.Go(AppScreen.Home);
            page.Rebuild();
            await Shot("home_imported");
            if (!HasText(page, "Find Shorts"))
                throw new InvalidOperationException("Home did not show the imported video.");
            if (string.IsNullOrWhiteSpace(media.ThumbnailPath) || !File.Exists(media.ThumbnailPath))
                throw new InvalidOperationException("Imported home is missing the real thumbnail.");
            if (FrameLibrary.FilmPath(media, 0, 8) == null)
                throw new InvalidOperationException("Import did not write filmstrip frames.");
            await FrameLibrary.PeaksForAsync(RootPage.Vm.Project);
            var peaks = FrameLibrary.PeaksOrEmpty();
            if (peaks.Length < 8 || peaks.Max() - peaks.Min() < 0.05f)
                throw new InvalidOperationException("Import did not produce a real waveform.");
            File.WriteAllText(Path.Combine(OutDir, prefix + "_wave.txt"), string.Join(",", peaks.Select(p => p.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            RootPage.Vm.Project.Shorts =
            [
                new MobileShort
                {
                    Title = RootPage.Vm.Project.Name,
                    Start = 0,
                    End = Math.Min(4, RootPage.Vm.Project.Duration),
                    Score = 80, Hook = 80, Flow = 80, Value = 80,
                    ThumbnailPath = media.ThumbnailPath,
                    Reason = "Imported video",
                }
            ];
            RootPage.Vm.Go(AppScreen.Results);
            page.Rebuild();
            await Shot("results");
            RootPage.Vm.Go(AppScreen.Editor);
            page.Rebuild();
            await Task.Delay(1600);
            await Shot("editor");
        }
        catch (Exception ex)
        {
            failed = true;
            WriteError(prefix, "import", ex);
        }
        File.WriteAllText(Path.Combine(OutDir, failed ? $"{prefix}_FAIL" : $"{prefix}_DONE"), failed ? "fail" : "ok");
    }

    static async Task WaitForImportOverlay(RootPage page)
    {
        for (int i = 0; i < 40 && HasText(page, "Copying video"); i++)
            await Task.Delay(250);
    }

    static void WriteError(string prefix, string name, Exception ex) =>
        File.WriteAllText(Path.Combine(OutDir, $"{prefix}_{name}.error.txt"), ex.ToString());

    static bool Tap(Element root, string description)
    {
        var hit = Find(root, description);
        if (hit == null) return false;
        if (hit is Button button)
        {
            ((IButtonController)button).SendClicked();
            return true;
        }
        if (SendTap(hit)) return true;
        if (hit.Parent is View parent && SendTap(parent)) return true;
        return false;
    }

    static bool SendTap(View view)
    {
        foreach (var gesture in view.GestureRecognizers.OfType<TapGestureRecognizer>())
        {
            var send = gesture.GetType().GetMethod("SendTapped", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (send == null) continue;
            // MAUI's SendTapped takes the view and an optional tap-point callback.
            var args = send.GetParameters().Length == 1 ? new object?[] { view } : new object?[] { view, null };
            send.Invoke(gesture, args);
            return true;
        }
        return false;
    }

    static bool HasText(Element root, string text)
    {
        foreach (var node in Walk(root))
        {
            if (node is Label label && label.Text == text) return true;
            if (node is Button button && button.Text == text) return true;
        }
        return false;
    }

    static View? Find(Element root, string description)
    {
        View? fallback = null;
        foreach (var node in Walk(root))
        {
            if (node is not View view) continue;
            bool named = SemanticProperties.GetDescription(view) == description
                || view is Label label && label.Text == description
                || view is Button button && button.Text == description;
            if (!named) continue;
            if (CanTap(view)) return view;
            fallback ??= view;
        }
        return fallback;
    }

    static bool CanTap(View view) =>
        view is Button || view.GestureRecognizers.OfType<TapGestureRecognizer>().Any()
        || view.Parent is View parent && parent.GestureRecognizers.OfType<TapGestureRecognizer>().Any();

    static IEnumerable<Element> Walk(Element root)
    {
        yield return root;
        if (root is not IVisualTreeElement tree) yield break;
        foreach (var child in tree.GetVisualChildren())
        {
            if (child is Element element)
                foreach (var nested in Walk(element))
                    yield return nested;
        }
    }

    static async Task<byte[]?> CaptureStableAsync()
    {
        byte[]? previous = null;
        for (int i = 0; i < 8; i++)
        {
            var shot = await Screenshot.Default.CaptureAsync().WaitAsync(TimeSpan.FromSeconds(8));
            if (shot == null) continue;
            await using var src = await shot.OpenReadAsync();
            using var ms = new MemoryStream();
            await src.CopyToAsync(ms);
            byte[] current = ms.ToArray();
            if (previous != null && previous.AsSpan().SequenceEqual(current))
                return current;
            previous = current;
            await Task.Delay(400);
        }
        return previous;
    }
}

public partial class RootPage
{
    public void VmSet()
    {
        Vm.SetLayout(ThemeService.Store.Layout);
        Vm.SetMode(ThemeService.Store.Mode);
        Rebuild();
    }
}
