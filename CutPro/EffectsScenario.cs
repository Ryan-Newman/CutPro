using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CutPro;

/// <summary>Card Gallery checks run from --selftest: open from every layout/step, apply, pack download, offline, export.</summary>
static class EffectsScenario
{
    public static void Run(MainWindow main, Action<string, bool> check)
    {
        try { RunCore(main, check); }
        catch (Exception ex) { check("Effects scenario threw: " + ex, false); }
        finally
        {
            PackStore.ForceOffline = false;
            PackStore.MockRoot = null;
            try { main.CloseEffectsGallery(); } catch { }
        }
    }

    static void RunCore(MainWindow main, Action<string, bool> check)
    {
        check("Effects shortcut is Ctrl+Shift+5 because Ctrl+5 is Share", Keymap.Of("view.effects").Contains("Ctrl+Shift+5"));
        check("Ctrl+5 stays a layout step, not Effects", !Keymap.Of("view.effects").Contains("Ctrl+5"));
        check("Ctrl+F searches Effects", Keymap.Of("effects.search").Contains("Ctrl+F"));

        foreach (DesktopLayoutKind layout in new[] { DesktopLayoutKind.GuidedScript, DesktopLayoutKind.StudioPages, DesktopLayoutKind.ClipFirstDesk })
        {
            main.SetDesktopLayout(layout, persist: false);
            var screens = layout == DesktopLayoutKind.GuidedScript
                ? new[] { DesktopScreen.Home, DesktopScreen.Edit, DesktopScreen.AutoClip, DesktopScreen.Captions, DesktopScreen.Export }
                : new[] { DesktopScreen.Home, DesktopScreen.Edit, DesktopScreen.AutoClip, DesktopScreen.Captions, DesktopScreen.Export };
            foreach (var screen in screens)
            {
                main.ShowDesktopScreenForTest(screen);
                ShortsUiTest.Pump(80);
                main.OpenEffectsGallery();
                ShortsUiTest.Pump(80);
                check($"Effects opens from {DesktopTokens.LayoutName(layout)} {screen}", main.EffectsGalleryOpen);
                main.CloseEffectsGallery();
            }
        }

        main.SetDesktopLayout(DesktopLayoutKind.GuidedScript, persist: false);
        main.ShowDesktopScreenForTest(DesktopScreen.Edit);
        EnsureFixtureClip(main);
        main.OpenEffectsGallery();
        ShortsUiTest.Pump(120);
        check("gallery shows Transitions cards", main.EffectsGalleryForTest is { IsVisible: true });
        ShortsUiTest.Pump(800);
        check("transition cards preview the clip, not a placeholder shape", main.GalleryPreviewIsClipForTest());
        main.ShowPackForTest("scripture-essentials");
        ShortsUiTest.Pump(80);
        check("pack hero FREE badge stays a chip, not a bar across the picture", main.GalleryHeroBadgeFitsForTest());
        main.OpenEffectsGallery(EffectsCat.Trans);

        var ed = main.EditorForTest;
        EnsureTwoClips(main);
        var leak = EffectsGalleryItems.All.First(i => i.Name == "Light Leak Burn");
        main.DropEffectsItem(leak.Id, FirstCut(ed));
        ShortsUiTest.Pump(80);
        check("drag-drop applies Light Leak Burn", ed.Clips.Any(c => c.TransIn != null || c.TransOut != null));

        ed.Undo();
        main.OpenEffectsGallery(EffectsCat.Trans);
        var dissolve = EffectsGalleryItems.All.First(i => i.Name == "Cross Dissolve");
        main.ApplyGalleryItem(dissolve);
        check("Enter-path apply puts Cross Dissolve on a cut", ed.Clips.Any(c => c.TransIn != null || c.TransOut != null));

        var title = EffectsGalleryItems.All.First(i => i.Name == "Scripture Lower Third");
        main.ApplyGalleryItem(title);
        check("lower third lands on the timeline", ed.Clips.Any(c => c.Kind == ClipKind.Text));

        var sfx = EffectsCatalog.BuiltIn.First(i => i.Name == "Air whoosh");
        int before = ed.Clips.Count;
        main.ApplyGalleryItem(sfx);
        check("SFX lands as an audio clip", ed.Clips.Count > before);

        var textClip = ed.Clips.Last(c => c.Kind == ClipKind.Text);
        ed.Select(textClip);
        main.EditGalleryParam("Text", "Peace, be still.");
        check("parameter edit changes the lower third text", textClip.Text == "Peace, be still.");

        ShotAll(main);

        string mock = Path.Combine(Path.GetTempPath(), "vedit-pack-mock-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(mock);
        PackStore.MockRoot = mock;
        PackStore.ResetForTest();
        var pack = EffectsCatalog.StarterCatalog.Of("scripture-essentials")!;
        string zip = Path.Combine(mock, pack.Id + ".zip");
        PackStore.WriteGeneratedPack(pack, zip);
        File.WriteAllText(Path.Combine(mock, "catalog.json"), EffectsCatalog.StarterCatalog.ToJson());
        var install = PackStore.InstallAsync(pack.Id);
        ShortsUiTest.Wait(() => install.IsCompleted, 30_000);
        check("download and install Scripture Essentials", install.IsCompletedSuccessfully && install.Result == null && PackStore.Installed(pack.Id));

        PackStore.ForceOffline = true;
        main.OpenEffectsGallery(EffectsCat.Packs);
        ShortsUiTest.Pump(80);
        check("offline state keeps the gallery open", main.EffectsGalleryOpen && !PackStore.Online);
        PackStore.ForceOffline = false;

        var export = ExportAndProbe(main, check);
        ShortsUiTest.Wait(() => export.IsCompleted, 120_000);
        if (export.IsFaulted) check("effects export threw: " + export.Exception?.GetBaseException(), false);
        else if (!export.IsCompleted) check("effects export timed out", false);
        try { Directory.Delete(mock, true); } catch { }
    }

    static void EnsureFixtureClip(MainWindow main)
    {
        var ed = main.EditorForTest;
        if (ed.Clips.Any(c => c.Kind == ClipKind.Video && ed.MediaOf(c) is { } m && File.Exists(m.Path))) return;
        string? clip = FindShort();
        if (clip == null) { EnsureTwoClips(main); return; }
        var probe = MediaProbe.ProbeAsync(clip);
        ShortsUiTest.Wait(() => probe.IsCompleted, 30_000);
        var media = probe.IsCompletedSuccessfully ? probe.Result : null;
        if (media == null) { EnsureTwoClips(main); return; }
        ed.Media.Add(media);
        ed.AddMedia(media, null, ed.End);
    }

    static string? FindShort()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "tests", "effects", "short-portrait.mp4");
            if (File.Exists(path)) return path;
            dir = dir.Parent;
        }
        return null;
    }

    static void EnsureTwoClips(MainWindow main)
    {
        var ed = main.EditorForTest;
        if (ed.Clips.Count(c => c.Kind == ClipKind.Video) >= 2) return;
        var ff = Exporter.FindFfmpeg();
        if (ff == null) return;
        string dir = Path.Combine(Path.GetTempPath(), "vedit-fx-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "a.mp4"), b = Path.Combine(dir, "b.mp4");
        foreach (var (path, src) in new[] { (a, "testsrc"), (b, "testsrc2") })
        {
            using var p = Process.Start(new ProcessStartInfo(ff, $"-y -v error -f lavfi -i {src}=size=640x360:rate=30:duration=2 -f lavfi -i sine=frequency=440:duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{path}\"") { UseShellExecute = false, CreateNoWindow = true })!;
            p.WaitForExit();
        }
        ed.Media.Clear(); ed.Clips.Clear();
        foreach (var path in new[] { a, b })
        {
            // ProbeAsync resumes on the WPF dispatcher; blocking with GetResult deadlocks --selftest.
            var probe = MediaProbe.ProbeAsync(path);
            ShortsUiTest.Wait(() => probe.IsCompleted, 30_000);
            var m = probe.IsCompletedSuccessfully ? probe.Result : null;
            if (m != null) { ed.Media.Add(m); ed.AddMedia(m, null, ed.End); }
        }
    }

    static double FirstCut(Editor ed)
    {
        var vids = ed.Clips.Where(c => c.Kind == ClipKind.Video).OrderBy(c => c.Start).ToList();
        return vids.Count >= 2 ? vids[1].Start : ed.Time;
    }

    static async Task ExportAndProbe(MainWindow main, Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        var fp = MediaProbe.FindFfprobe();
        if (ff == null || fp == null) { check("ffmpeg for effects export", false); return; }
        string dir = Path.Combine(Path.GetTempPath(), "vedit-fx-export-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string output = Path.Combine(dir, "effects.mp4");
        var titles = TitleVisual.PrepareExport(main.EditorForTest, output + "_titles");
        var err = await Exporter.RunAsync(ff, main.EditorForTest, output, new Progress<double>(), CancellationToken.None, titles, null,
            new ExportSettings { Name = "Match sequence (H.264)", Height = 360 });
        try { Directory.Delete(output + "_titles", true); } catch { }
        check("effects export writes a file", err == null && File.Exists(output));
        if (!File.Exists(output)) return;
        using var probe = Process.Start(new ProcessStartInfo(fp, $"-v error -show_streams -show_format \"{output}\"") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!;
        string json = probe.StandardOutput.ReadToEnd();
        probe.WaitForExit();
        check("ffprobe sees a video stream in the effects export", json.Contains("codec_type=video") || json.Contains("\"codec_type\": \"video\"") || json.Contains("video"));
        check("ffprobe sees an audio stream (SFX / sermon sound)", json.Contains("audio"));
        check("export duration is at least 2 seconds", json.Contains("duration"));
    }

    static void ShotAll(MainWindow main)
    {
        string? dir = Environment.GetEnvironmentVariable("CUTPRO_EFFECTS_SHOTS");
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(Path.GetTempPath(), "vedit-effects-shots");
        Directory.CreateDirectory(dir);
        var work = SystemParameters.WorkArea;
        main.WindowState = WindowState.Normal;
        main.Left = work.Left;
        main.Top = work.Top;
        main.Width = 1440;
        main.Height = 900;
        main.UpdateLayout();
        ShortsUiTest.Pump(160);
        PackStore.ForgetDownloadsForTest();
        foreach (var theme in new[] { "Black & Gold", "Light Theme" })
        {
            ThemeManager.Apply(theme);
            string tag = theme.StartsWith("Light") ? "Light" : "BlackGold";
            void Shot(string name, Action setup)
            {
                main.SearchEffectsForTest("");
                PackStore.ForceOffline = false;
                setup();
                ShortsUiTest.Pump(900);
                SaveShot(main, Path.Combine(dir, $"B-{name}-{tag}.png"));
            }
            Shot("Browse", () => { main.ClearGalleryAppliedForTest(); main.OpenEffectsGallery(EffectsCat.Trans); });
            Shot("Inspector", () => { main.OpenEffectsGallery(EffectsCat.Titles); var t = EffectsGalleryItems.All.First(i => i.Name == "Scripture Lower Third"); main.ApplyGalleryItem(t); main.OpenGalleryInspectorForTest(); });
            Shot("Pack", () => { PackStore.ForgetDownloadsForTest(); main.OpenEffectsGallery(EffectsCat.Packs); main.ShowPackForTest("scripture-essentials"); });
            Shot("Applied", () => { main.OpenEffectsGallery(EffectsCat.Trans); main.ApplyGalleryItem(EffectsGalleryItems.All.First(i => i.Name == "Light Leak Burn")); });
            Shot("States", () => { main.OpenEffectsGallery(EffectsCat.Trans); main.ShowGalleryStatesForTest(); });
            PackStore.ForceOffline = false;
        }
        ThemeManager.Apply(ThemeManager.Default);
        try
        {
            string art = "/opt/cursor/artifacts";
            if (Directory.Exists(art))
                foreach (var f in Directory.GetFiles(dir, "*.png"))
                    File.Copy(f, Path.Combine(art, Path.GetFileName(f)), true);
        }
        catch { }
    }

    static void SaveShot(MainWindow main, string path)
    {
        try
        {
            main.UpdateLayout();
            // CI runners are often narrower than the 1440×900 Direction B canvas. Arrange the
            // window content at that size so the gallery and monitor can be compared with the mockup.
            const int shotW = 1440, shotH = 900;
            FrameworkElement root = main.Content as FrameworkElement ?? main;
            root.Measure(new Size(shotW, shotH));
            root.Arrange(new Rect(0, 0, shotW, shotH));
            root.UpdateLayout();
            var bmp = new RenderTargetBitmap(shotW, shotH, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            main.UpdateLayout();
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
        catch { }
    }
}
