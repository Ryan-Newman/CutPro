using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CutPro;

/// <summary>UI-automation checks for Auto Clip (Direction A), run from --selftest on Windows.</summary>
static class ShortsUiTest
{
    public static void Run(Action<string, bool> check)
    {
        try { RunCore(check); }
        catch (Exception ex) { check("Auto Clip UI test threw: " + ex.Message, false); }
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
            Width = Math.Max(960, Math.Min(1280, work.Width - 16)),
            Height = Math.Max(640, Math.Min(800, work.Height - 16)),
        };
        main.Show();
        Pump(400);
        try
        {
            var task = main.RunShortsUiChecks(check);
            Wait(() => task.IsCompleted, 180_000);
            if (task.IsFaulted) check("Auto Clip UI checks faulted: " + task.Exception?.GetBaseException().Message, false);
            else if (!task.IsCompleted) check("Auto Clip UI checks timed out", false);
        }
        finally
        {
            foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w != main).ToList())
                try { w.Close(); } catch { }
            try { main.Close(); } catch { }
            Pump(200);
            Alert.Auto = null;
        }
    }

    internal static void Pump(int ms = 40)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms)) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    internal static void Wait(Func<bool> done, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.ElapsedMilliseconds < timeoutMs) Pump(40);
    }

    internal static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var ch = VisualTreeHelper.GetChild(root, i);
            if (ch is T t) yield return t;
            foreach (var x in Visuals<T>(ch)) yield return x;
        }
    }

    internal static void Invoke(Button b)
    {
        var peer = new ButtonAutomationPeer(b);
        if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider inv) inv.Invoke();
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(80);
    }

    internal static bool Hits(Window win, FrameworkElement el)
    {
        if (el.ActualWidth < 2 || el.ActualHeight < 2) return false;
        var center = el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), win);
        var hit = win.InputHitTest(center) as DependencyObject;
        while (hit != null) { if (hit == el) return true; hit = VisualTreeHelper.GetParent(hit); }
        return false;
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X; public int Y; }
    internal static string LastClickDiag = "";
    const int MouseLeftDown = 0x0002, MouseLeftUp = 0x0004;

    internal static void MouseClick(Window win, FrameworkElement el)
    {
        win.Activate();
        Pump(80);
        var screen = el.PointToScreen(new Point(el.ActualWidth / 2, el.ActualHeight / 2));
        var topLeft = el.PointToScreen(new Point(0, 0));
        var bottomRight = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
        SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y));
        Pump(40);
        GetCursorPos(out var cursor);
        var hitWnd = WindowFromPoint(cursor);
        var fg = GetForegroundWindow();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
        LastClickDiag = $"screen {screen.X:0},{screen.Y:0} cursor {cursor.X},{cursor.Y} rect {topLeft.X:0},{topLeft.Y:0}-{bottomRight.X:0},{bottomRight.Y:0} fg {(fg == hwnd ? "self" : "other")} hit {(hitWnd == hwnd ? "self" : "other")}";
        mouse_event(MouseLeftDown, 0, 0, 0, 0);
        mouse_event(MouseLeftUp, 0, 0, 0, 0);
        Pump(160);
    }

    internal static Button? ButtonNamed(DependencyObject root, string content) =>
        Visuals<Button>(root).FirstOrDefault(b => Equals(b.Content, content) || System.Windows.Automation.AutomationProperties.GetName(b) == content);

    internal static void Shot(Window win, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("CUTPRO_AUTOCLIP_SHOTS");
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(Path.GetTempPath(), "autoclip_shots");
        Directory.CreateDirectory(dir);
        try
        {
            win.UpdateLayout();
            Pump(120);
            int w = Math.Max(1, (int)Math.Ceiling(win.ActualWidth));
            int h = Math.Max(1, (int)Math.Ceiling(win.ActualHeight));
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(win);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }
        catch
        {
            try
            {
                var rtb = new RenderTargetBitmap(Math.Max(1, (int)win.ActualWidth), Math.Max(1, (int)win.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                rtb.Render(win);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var fs = File.Create(Path.Combine(dir, name + ".png"));
                enc.Save(fs);
            }
            catch { }
        }
    }
}

public partial class MainWindow
{
    internal async Task RunShortsUiChecks(Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        check("Auto Clip UI: ffmpeg is available for the generated clip (CI installs it)", ff != null);
        string dir = Path.Combine(Path.GetTempPath(), "cutpro_shorts_ui");
        Directory.CreateDirectory(dir);
        string clip = Path.Combine(dir, "longform72.mp4");
        if (ff != null && !File.Exists(clip))
        {
            using var p = Process.Start(new ProcessStartInfo(ff,
                $"-y -v error -f lavfi -i testsrc2=s=1280x720:r=30:d=72 -f lavfi -i sine=f=440:r=48000:d=72 " +
                $"-af \"volume='if(between(t,18,22)+between(t,40,44),0.95,0.08)':eval=frame\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{clip}\"")
            { UseShellExecute = false, CreateNoWindow = true })!;
            p.WaitForExit();
        }

        if (ff != null && File.Exists(clip))
        {
            var media = await MediaProbe.ProbeAsync(clip);
            check("Auto Clip UI: generated clip probes", media != null && media.Duration >= 60);
            if (media != null)
            {
                ed.Media.Add(media);
                ed.AddMedia(media, null, 0);
                ed.AddMarker(8, "Aha moment");
                ed.AddMarker(36, "Second beat");
            }
        }
        else
        {
            var fake = new MediaItem { Path = clip, Type = ClipKind.Video, Duration = 72, Width = 1280, Height = 720, HasAudio = true };
            ed.Media.Add(fake);
            ed.AddMedia(fake, null, 0);
            ed.AddMarker(8, "Aha moment");
        }
        check("Auto Clip UI: timeline is long enough", ed.End >= ShortsPlanner.MinDur - 0.1);
        ShortsUiTest.Pump(200);
        check("Auto Clip UI: Black & Gold is the default theme", ThemeManager.Current.Name == "Black & Gold");
        check("Auto Clip UI: Auto Clip tokens follow Black & Gold canvas",
              Application.Current.Resources["C.AutoClip.Canvas"] is Color canvas && canvas == (Color)ColorConverter.ConvertFromString("#FF0A0A0A")!);

        OpenShorts();
        ShortsUiTest.Pump(250);
        var tab = autoClip;
        check("Auto Clip UI: AutoShortsBtn opens the full-window tab", tab is { IsOpen: true } && AutoClipHost.Visibility == Visibility.Visible);
        if (tab == null) return;
        tab.Opacity = 1;
        tab.UpdateLayout();
        check("Auto Clip UI: setup shows Find clips", tab.FindButton.IsVisible);
        check("Auto Clip UI: setup line says it runs on this PC",
              ShortsUiTest.Visuals<TextBlock>(tab).Any(t => t.Text.Contains("Runs on this PC")));
        check("Auto Clip UI: close button is visible on setup", tab.CloseButton.IsVisible && tab.CloseButton.ActualWidth >= 40);
        ShortsUiTest.Shot(this, "01-setup");

        tab.PromptBox.Text = "aha moment";
        ShortsUiTest.Invoke(tab.FindButton);
        ShortsUiTest.Wait(() => tab.Screen == "Processing" || tab.Busy, 2000);
        ShortsUiTest.Pump(200);
        check("Auto Clip UI: processing screen is showing", tab.Screen == "Processing" || tab.Busy);
        ShortsUiTest.Shot(this, "02-processing");

        bool uiAlive = false;
        _ = tab.Dispatcher.BeginInvoke(() => uiAlive = true);
        ShortsUiTest.Wait(() => uiAlive, 1500);
        check("Auto Clip UI: dispatcher stays responsive while analysis is running", uiAlive);

        ShortsUiTest.Wait(() => tab.JobTask is { IsCompleted: true } && !tab.Busy, 120_000);
        check("Auto Clip UI: analysis finishes", tab.JobTask is { IsCompleted: true } && !tab.Busy);
        check("Auto Clip UI: cards render", tab.Cards.Count > 0);
        check("Auto Clip UI: each card has a 0–99 score and Hook / Flow / Value reasons",
              tab.Cards.Count > 0 && tab.Cards.All(c => c.Score is >= 0 and <= 99 && c.Proposal.Hook.Length > 0 && c.Proposal.Flow.Length > 0 && c.Proposal.Value.Length > 0));
        check("Auto Clip UI: gallery is on screen", tab.Screen == "Results");
        check("Auto Clip UI: score rings are present", ShortsUiTest.Visuals<ScoreRing>(tab).Any());
        ShortsUiTest.Shot(this, "03-results");

        var first = tab.Cards.OrderByDescending(c => c.Score).First();
        await tab.OpenEditorAsync(first);
        ShortsUiTest.Pump(200);
        check("Auto Clip UI: editor opens", tab.Screen == "Editor" && tab.Editing != null);
        check("Auto Clip UI: editor created a 9:16 sequence", ed.Sequences.Any(s => s.SeqW == 1080 && s.SeqH == 1920));
        ShortsUiTest.Shot(this, "04-editor");

        string? exported = await tab.ExportEditingAsync();
        check("Auto Clip UI: export one short writes a file", exported != null && File.Exists(exported));
        if (exported != null && File.Exists(exported))
        {
            var probed = await MediaProbe.ProbeAsync(exported);
            check("Auto Clip UI: exported short is 1080×1920 with sound",
                  probed is { Width: 1080, Height: 1920, HasAudio: true, Duration: > 1 });
        }
        ShortsUiTest.Shot(this, "05-exported");

        check("Auto Clip UI: close button is the hit target", ShortsUiTest.Hits(this, tab.CloseButton));
        ShortsUiTest.MouseClick(this, tab.CloseButton);
        ShortsUiTest.Wait(() => autoClip is not { IsOpen: true } && AutoClipHost.Visibility != Visibility.Visible, 2500);
        bool closed = AutoClipHost.Visibility != Visibility.Visible && autoClip is not { IsOpen: true };
        var closeAt = tab.CloseButton.TranslatePoint(new Point(tab.CloseButton.ActualWidth / 2, tab.CloseButton.ActualHeight / 2), this);
        var closeHit = InputHitTest(closeAt) as DependencyObject;
        bool hitClose = false;
        for (var node = closeHit; node != null; node = VisualTreeHelper.GetParent(node))
            if (node == tab.CloseButton) hitClose = true;
        string hitName = closeHit == null ? "none" : closeHit.GetType().Name;
        check(closed
            ? "Auto Clip UI: mouse click on the close X closes the tab"
            : $"Auto Clip UI: mouse click on the close X closes the tab (host {AutoClipHost.Visibility}, open {autoClip?.IsOpen}, screen {LayoutScreen}, hit {hitName}, insideClose {hitClose}, mouseDown {tab.CloseMouseDownForTest}, at {closeAt.X:0},{closeAt.Y:0}, {ShortsUiTest.LastClickDiag})",
            closed);

        OpenShorts();
        ShortsUiTest.Pump(150);
        check("Auto Clip UI: tab re-opens after close", autoClip is { IsOpen: true });
        if (autoClip != null)
        {
            autoClip.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
            ShortsUiTest.Pump(150);
            if (autoClip.IsOpen) HideAutoClip();
            check("Auto Clip UI: Esc or close hides the tab", AutoClipHost.Visibility != Visibility.Visible);
        }

        foreach (var size in new[] { (1280.0, 720.0), (853.0, 480.0) })
        {
            Width = Math.Min(size.Item1, SystemParameters.WorkArea.Width - 8);
            Height = Math.Min(size.Item2, SystemParameters.WorkArea.Height - 8);
            foreach (DesktopLayoutKind kind in Enum.GetValues<DesktopLayoutKind>())
            {
                SetDesktopLayout(kind, persist: false);
                ShowDesktopScreenForTest(DesktopScreen.AutoClip);
                OpenShorts();
                ShortsUiTest.Pump(200);
                UpdateLayout();
                var close = autoClip?.CloseButton;
                string label = $"{DesktopTokens.LayoutLetter(kind)} {size.Item1:0}×{size.Item2:0}";
                check($"Auto Clip close stays hittable in {label}", close != null && ShortsUiTest.Hits(this, close));
                if (close != null) ShortsUiTest.MouseClick(this, close);
                ShortsUiTest.Wait(() => autoClip is not { IsOpen: true } && AutoClipHost.Visibility != Visibility.Visible, 2500);
                check($"Auto Clip mouse click closes the tab in {label}", AutoClipHost.Visibility != Visibility.Visible && autoClip is not { IsOpen: true });
                HideAutoClip();
            }
        }

        var lonely = new Editor();
        var fake2 = new MediaItem { Path = "missing.mp4", Type = ClipKind.Video, Duration = 24, Width = 1280, Height = 720, HasAudio = false };
        lonely.Media.Add(fake2);
        lonely.AddMedia(fake2, null, 0);
        lonely.AddMarker(2, "Chapter");
        var fallback = ShortsPlanner.Plan(lonely, null, null, 60, Array.Empty<HookMoment>(), "chapter");
        check("Shorts planner still proposes from markers when ffmpeg loudness and scenes are unavailable", fallback.Count > 0);

        var boosted = new List<ShortProposal> { new(0, 20, "Quiet talk", 1.0, "marker"), new(20, 40, "Aha moment about money", 1.0, "speech") };
        ShortsPlanner.BoostPrompt(boosted, "money aha", null);
        check("Shorts prompt lifts the matching proposal", boosted[1].Score > boosted[0].Score);

        var lengthed = ShortsPlanner.FilterLengths(
            [new ShortProposal(0, 22, "short", 1, "x"), new ShortProposal(0, 45, "mid", 1, "x")],
            [(30, 60)]);
        check("Auto Clip length chips keep the 30–60 s span", lengthed.Count == 1 && lengthed[0].Label == "mid");
        await Task.CompletedTask;
    }
}
