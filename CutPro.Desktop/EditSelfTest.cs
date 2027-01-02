using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Headless check that the timeline draws and the program monitor can show a decoded frame.</summary>
static class EditSelfTest
{
    public static int Run()
    {
        int fail = 0;
        void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine((ok ? "  OK  " : "  FAIL ") + name + (detail.Length > 0 ? " · " + detail : ""));
            if (!ok) fail++;
        }

        Program.BuildHeadlessApp().SetupWithoutStarting();
        Check("macOS application name is V-Edit", Application.Current?.Name == AppInfo.Name, Application.Current?.Name ?? "null");
        var shell = new DesktopShell();
        shell.Load("B", true, startOnEdit: true);
        var ui = new UiKit(shell, mac: false);
        var session = EditSession.Sample();
        var timeline = new TimelineControl(session, ui, slim: false)
        {
            Width = 900,
            Height = 180,
        };
        var win = new Window { Width = 920, Height = 220, Content = timeline };
        win.Show();
        var bmp = win.CaptureRenderedFrame();
        Check("timeline renders a frame", bmp != null && bmp.PixelSize.Width > 100, bmp == null ? "no frame" : $"{bmp.PixelSize.Width}x{bmp.PixelSize.Height}");
        if (bmp != null)
        {
            var path = Path.Combine(Path.GetTempPath(), "vedit-timeline-selftest.png");
            bmp.Save(path, PngBitmapEncoderOptions.Default);
            Check("timeline frame is not empty", new FileInfo(path).Length > 800, path);
        }
        win.Close();

        var tools = FfmpegLocator.Find();
        var ff = tools.Ffmpeg;
        Console.WriteLine("  ..  ffmpeg=" + (ff ?? "not found") + " ffprobe=" + (tools.Ffprobe ?? "not found"));
        if (OperatingSystem.IsMacOS())
            Console.WriteLine("  ..  Mac ffmpeg search: bundled Contents/MacOS first, then PATH, then /opt/homebrew/bin and /usr/local/bin.");
        if (OperatingSystem.IsMacOS())
        {
            Check("macOS ffmpeg found", tools.Ok, ff ?? "not found");
            var bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg");
            if (File.Exists(bundled))
                Check("macOS uses the bundled ffmpeg", ff != null && Path.GetFullPath(ff) == Path.GetFullPath(bundled), ff ?? "null");
        }
        if (ff == null)
        {
            Check("program monitor skipped (no ffmpeg)", true);
            Check("missing ffmpeg prompt names Homebrew on Mac",
                !OperatingSystem.IsMacOS()
                || (FfmpegLocator.MissingToolsMessage().Contains("brew install ffmpeg", StringComparison.Ordinal)
                    && FfmpegLocator.MissingToolsMessage().Contains("/opt/homebrew/bin", StringComparison.Ordinal)),
                FfmpegLocator.MissingToolsMessage().Replace('\n', ' '));
        }
        else
        {
            var mp4 = Path.Combine(Path.GetTempPath(), "vedit-monitor-" + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=0xC9A227:s=320x180:d=0.4:r=30", "-pix_fmt", "yuv420p", mp4 })
                    psi.ArgumentList.Add(a);
                using (var p = System.Diagnostics.Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
                session.Clips[0].Path = mp4;
                session.Clips[0].MediaDuration = 0.4;
                session.Seek(0.1);
                var frame = FrameGrab.Bgra(mp4, 0.1, 160, 90);
                Check("program monitor decodes the clip under the playhead", frame is { Length: 160 * 90 * 4 });
            }
            finally { try { File.Delete(mp4); } catch { } }
        }

        string tour = DesktopShell.TutorialBody(DesktopLayoutKind.GuidedScript, mac: true);
        Check("macOS Guided Script tour has no Ctrl", !tour.Contains("Ctrl", StringComparison.Ordinal), tour);
        Check("macOS Guided Script tour uses Command", tour.Contains("⌘1", StringComparison.Ordinal) && tour.Contains("⌘↩", StringComparison.Ordinal), tour);
        var queue = new DesktopOpenQueue();
        var media = Path.Combine(Path.GetTempPath(), "vedit-open-" + Guid.NewGuid().ToString("N") + ".mp4");
        File.WriteAllBytes(media, [0, 1, 2, 3]);
        try
        {
            queue.Block();
            queue.Offer(media);
            Check("open file waits while a first-run window is open", queue.TakeReady().Count == 0 && queue.Pending.Count == 1);
            queue.Unblock();
            var ready = queue.TakeReady();
            Check("open file imports after the first-run window closes", ready.Count == 1 && ready[0] == media);
        }
        finally { try { File.Delete(media); } catch { } }

        var gallery = new EffectsGalleryView(light: false, clipPath: FindEffectsClip());
        var gwin = new Window { Width = 1280, Height = 800, Content = gallery };
        gwin.Show();
        var gframe = gwin.CaptureRenderedFrame();
        Check("effects gallery renders", gframe != null && gallery.CardCount > 0, gallery.StatusText);
        Check("effects gallery lists transitions", gallery.CardCount == EffectLibrary.All.Count(i => i.Category == "transition"), gallery.CardCount.ToString());
        Check("effects rail uses the Card Gallery labels", gallery.RailLabels == "Transitions|Titles|Sounds|Looks|Overlays|Packs|Favorites", gallery.RailLabels);
        Check("effects gallery selects a default item", gallery.FocusedItem != null, gallery.FocusedItem?.Id ?? "none");
        var gap = EffectLibrary.All.First(i => i.Id == "tr.ink-bleed");
        double mid = EffectPreview.SampleTime(gap);
        Check("gap transition thumbnail samples the cut midpoint", mid > 2.0 && mid < 2.8, mid.ToString("0.00"));
        var applied = EditSession.Sample();
        Check("gallery apply records the library id", applied.ApplyEffect("tr.dip-black", applied.Clips[0].Id) && applied.Clips[0].EffectId == "tr.dip-black");
        gwin.Close();

        Console.WriteLine(fail == 0 ? "EDIT SELFTEST PASSED" : $"EDIT SELFTEST {fail} FAILED");
        return fail == 0 ? 0 : 1;
    }

    static string? FindEffectsClip()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var p = Path.Combine(dir.FullName, "tests", "effects", "short-portrait.mp4");
            if (File.Exists(p)) return p;
            dir = dir.Parent;
        }
        return null;
    }
}
