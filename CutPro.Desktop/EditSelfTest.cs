using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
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

        var homeSettings = new DesktopSettings { Layout = "B", LayoutChosen = true, Theme = "Black & Gold", Mode = "Dark" };
        var home = new MainWindow(homeSettings, forceMac: OperatingSystem.IsMacOS(), screenshot: false);
        home.Show();
        home.UpdateLayout();
        var homeText = string.Join('\n', home.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text ?? ""));
        Check("home list has no sample project names",
            !homeText.Contains("Grace in the Storm", StringComparison.OrdinalIgnoreCase)
            && !homeText.Contains("Youth Night recap", StringComparison.OrdinalIgnoreCase)
            && !homeText.Contains("Easter invite", StringComparison.OrdinalIgnoreCase),
            homeText.Replace('\n', '|'));
        int customLights = home.GetVisualDescendants().OfType<Border>().Count(b => Math.Abs(b.Width - 12) < 0.1 && Math.Abs(b.Height - 12) < 0.1 && b.CornerRadius.TopLeft >= 5);
        Check("window draws no custom traffic lights", customLights == 0, customLights.ToString());
        if (OperatingSystem.IsMacOS())
            Check("macOS window extends into the title bar", home.ExtendClientAreaToDecorationsHint);
        home.Close();

        Console.WriteLine(fail == 0 ? "EDIT SELFTEST PASSED" : $"EDIT SELFTEST {fail} FAILED");
        return fail == 0 ? 0 : 1;
    }
}
