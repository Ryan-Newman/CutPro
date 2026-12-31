using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CutPro;

/// <summary>UI-automation checks for Auto-create Shorts, run from --selftest on Windows.</summary>
static class ShortsUiTest
{
    public static void Run(Action<string, bool> check)
    {
        try { RunCore(check); }
        catch (Exception ex) { check("Shorts UI test threw: " + ex.Message, false); }
    }

    static void RunCore(Action<string, bool> check)
    {
        ThemeManager.Apply(ThemeManager.Default);
        Alert.Auto = (_, _, _) => 0;
        var main = new MainWindow();
        main.Show();
        Pump(400);
        try
        {
            var task = main.RunShortsUiChecks(check);
            Wait(() => task.IsCompleted, 120_000);
            if (task.IsFaulted) check("Shorts UI checks faulted: " + task.Exception?.GetBaseException().Message, false);
            else if (!task.IsCompleted) check("Shorts UI checks timed out", false);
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

    internal static bool Hits(Window win, Button button)
    {
        if (button.ActualWidth < 2 || button.ActualHeight < 2) return false;
        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), win);
        var hit = win.InputHitTest(center) as DependencyObject;
        while (hit != null) { if (hit == button) return true; hit = VisualTreeHelper.GetParent(hit); }
        return false;
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
    const int MouseLeftDown = 0x0002, MouseLeftUp = 0x0004;

    /// <summary>Real mouse click at the button centre. Invoke() would still succeed if a sibling covered the header.</summary>
    internal static void MouseClick(Window win, Button button)
    {
        win.Activate();
        Pump(80);
        var screen = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y));
        Pump(40);
        mouse_event(MouseLeftDown, 0, 0, 0, 0);
        mouse_event(MouseLeftUp, 0, 0, 0, 0);
        Pump(120);
    }

    internal static Button? ButtonNamed(Window w, string content) =>
        Visuals<Button>(w).FirstOrDefault(b => Equals(b.Content, content) || System.Windows.Automation.AutomationProperties.GetName(b) == content);
}

public partial class MainWindow
{
    internal async Task RunShortsUiChecks(Action<string, bool> check)
    {
        var ff = Exporter.FindFfmpeg();
        check("Shorts UI: ffmpeg is available for the generated clip (CI installs it)", ff != null);
        string dir = Path.Combine(Path.GetTempPath(), "cutpro_shorts_ui");
        Directory.CreateDirectory(dir);
        string clip = Path.Combine(dir, "longform.mp4");
        if (ff != null && !File.Exists(clip))
        {
            using var p = Process.Start(new ProcessStartInfo(ff,
                $"-y -v error -f lavfi -i testsrc2=s=1280x720:r=30:d=24 -f lavfi -i sine=f=440:r=48000:d=24 " +
                $"-af \"volume='if(between(t,8,10),0.95,0.08)':eval=frame\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{clip}\"")
            { UseShellExecute = false, CreateNoWindow = true })!;
            p.WaitForExit();
        }

        if (ff != null && File.Exists(clip))
        {
            var media = await MediaProbe.ProbeAsync(clip);
            check("Shorts UI: generated clip probes", media != null && media.Duration >= 20);
            if (media != null)
            {
                ed.Media.Add(media);
                ed.AddMedia(media, null, 0);
                ed.AddMarker(3, "Aha moment");
            }
        }
        else
        {
            var fake = new MediaItem { Path = clip, Type = ClipKind.Video, Duration = 24, Width = 1280, Height = 720, HasAudio = true };
            ed.Media.Add(fake);
            ed.AddMedia(fake, null, 0);
            ed.AddMarker(3, "Aha moment");
        }
        check("Shorts UI: timeline is long enough for Auto-create Shorts", ed.End >= ShortsPlanner.MinDur - 0.1);
        ShortsUiTest.Pump(200);

        // Open, prove the dispatcher stays alive during analysis, then close with the X.
        OpenShorts();
        ShortsUiTest.Pump(150);
        var win = Application.Current.Windows.OfType<ShortsWindow>().FirstOrDefault();
        check("Shorts UI: Auto-create Shorts window opens", win is { IsVisible: true });
        if (win == null) return;

        check("Shorts UI: close X is hit-test visible in WindowChrome",
              System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(win.CloseButton));
        check("Shorts UI: hit-test at the close X lands on the close button", ShortsUiTest.Hits(win, win.CloseButton));

        bool uiAlive = false;
        _ = win.Dispatcher.BeginInvoke(() => uiAlive = true);
        ShortsUiTest.Wait(() => uiAlive, 1500);
        check("Shorts UI: dispatcher stays responsive while analysis is running", uiAlive);

        ShortsUiTest.MouseClick(win, win.CloseButton);
        ShortsUiTest.Wait(() => !win.IsVisible, 2000);
        check("Shorts UI: mouse click on the close X closes the window", !win.IsVisible && !Application.Current.Windows.OfType<ShortsWindow>().Any());

        // Re-open and run a full analysis.
        OpenShorts();
        ShortsUiTest.Pump(150);
        win = Application.Current.Windows.OfType<ShortsWindow>().FirstOrDefault();
        check("Shorts UI: window re-opens after the X", win is { IsVisible: true });
        if (win == null) return;

        ShortsUiTest.Wait(() => win.AnalyzeTask is { IsCompleted: true } && !win.Busy, 90_000);
        check("Shorts UI: analysis finishes", win.AnalyzeTask is { IsCompleted: true } && !win.Busy);
        check("Shorts UI: analysis reports a finished status",
              win.StatusText.Text.Contains("proposal", StringComparison.OrdinalIgnoreCase)
              || win.StatusText.Text.Contains("Nothing to propose", StringComparison.OrdinalIgnoreCase)
              || win.StatusText.Text.Contains("Analysis", StringComparison.OrdinalIgnoreCase));
        if (!Whisper.Present)
            check("Shorts UI: missing Whisper is reported", win.StatusText.Text.Contains("Whisper", StringComparison.OrdinalIgnoreCase));
        if (Exporter.FindFfmpeg() == null)
            check("Shorts UI: missing ffmpeg is reported", win.StatusText.Text.Contains("ffmpeg", StringComparison.OrdinalIgnoreCase));

        check("Shorts UI: proposals appear", win.Proposals.Count > 0);
        check("Shorts UI: each proposal has a 0–99 score and Hook / Flow / Value reasons",
              win.Proposals.Count > 0 && win.Proposals.All(p => p.Viral is >= 0 and <= 99 && p.Hook.Length > 0 && p.Flow.Length > 0 && p.Value.Length > 0));
        check("Shorts UI: analysis selects the proposals", win.ChosenCount == win.Proposals.Count && win.Proposals.Count > 0);
        check("Shorts UI: after proposals render, the close X is still the hit target", ShortsUiTest.Hits(win, win.CloseButton));

        var none = ShortsUiTest.ButtonNamed(win, "Select none");
        check("Shorts UI: Select none is present", none != null);
        if (none != null) ShortsUiTest.Invoke(none);
        check("Shorts UI: Select none clears the ticks", win.ChosenCount == 0);

        var create = ShortsUiTest.ButtonNamed(win, "Create selected Shorts");
        check("Shorts UI: Create selected Shorts is present", create != null);
        if (create != null) ShortsUiTest.Invoke(create);
        check("Shorts UI: Create with nothing selected asks for a selection",
              win.StatusText.Text.Contains("Select at least one", StringComparison.OrdinalIgnoreCase));

        var all = ShortsUiTest.ButtonNamed(win, "Select all");
        if (all != null) ShortsUiTest.Invoke(all);
        check("Shorts UI: Select all ticks every proposal", win.ChosenCount == win.Proposals.Count && win.Proposals.Count > 0);

        var play = ShortsUiTest.Visuals<Button>(win).FirstOrDefault(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "").StartsWith("Go to "));
        check("Shorts UI: play / go-to button is present", play != null);
        if (play != null && win.Proposals.Count > 0)
        {
            ShortsUiTest.Invoke(play);
            var first = win.Proposals[0];
            check("Shorts UI: go-to seeks and marks the proposal range",
                  Math.Abs(ed.Time - first.Start) < 0.08 && ed.MarkIn is double mi && Math.Abs(mi - first.Start) < 0.08
                  && ed.MarkOut is double mo && Math.Abs(mo - first.End) < 0.08);
        }

        win.LlmToggle.IsChecked = true;
        ShortsUiTest.Pump(80);
        check("Shorts UI: LLM toggle shows endpoint, model, and key fields", win.LlmFields.Visibility == Visibility.Visible && win.LlmFields.Children.Count >= 6);
        win.LlmToggle.IsChecked = false;
        ShortsUiTest.Pump(80);
        check("Shorts UI: LLM toggle hides the fields again", win.LlmFields.Visibility == Visibility.Collapsed);

        win.PromptBox.Text = "aha moment";
        win.AutoEditBox.IsChecked = false;
        int seqBefore = ed.Sequences.Count;
        if (create != null) ShortsUiTest.Invoke(create);
        ShortsUiTest.Pump(200);
        var shorts = ed.Sequences.Where(s => s.SeqW == 1080 && s.SeqH == 1920).ToList();
        check("Shorts UI: Create selected Shorts adds 9:16 sequences", ed.Sequences.Count > seqBefore && shorts.Count > 0);
        check("Shorts UI: created Shorts keep clips", shorts.Any(s => s.Clips.Count > 0));

        win.AutoEditBox.IsChecked = true;
        check("Shorts UI: auto-edit option can be turned on", win.AutoEditBox.IsChecked == true);

        RenderQueue.Paused = true;
        int jobsBefore = RenderQueue.Jobs.Count;
        var export = ShortsUiTest.ButtonNamed(win, "Export all Shorts");
        check("Shorts UI: Export all Shorts is present", export != null);
        if (export != null) ShortsUiTest.Invoke(export);
        ShortsUiTest.Pump(200);
        check("Shorts UI: Export all Shorts queues the Short sequences", RenderQueue.Jobs.Count > jobsBefore);
        foreach (var j in RenderQueue.Jobs.ToList()) RenderQueue.Cancel(j);
        RenderQueue.Paused = false;

        var analyze = ShortsUiTest.ButtonNamed(win, "Analyze again");
        check("Shorts UI: Analyze again is present", analyze != null);
        if (analyze != null)
        {
            ShortsUiTest.Invoke(analyze);
            bool alive = false;
            _ = win.Dispatcher.BeginInvoke(() => alive = true);
            ShortsUiTest.Wait(() => alive, 1500);
            check("Shorts UI: Analyze again leaves the window clickable", alive);
            ShortsUiTest.Wait(() => win.AnalyzeTask is { IsCompleted: true } && !win.Busy, 90_000);
            check("Shorts UI: Analyze again finishes", win.Proposals.Count > 0);
        }

        // Esc closes.
        win.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(win), 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
        ShortsUiTest.Wait(() => !win.IsVisible, 2000);
        check("Shorts UI: Esc closes the window", !win.IsVisible);
        if (win.IsVisible) win.RequestClose();

        // Cancel closes.
        OpenShorts();
        ShortsUiTest.Pump(150);
        win = Application.Current.Windows.OfType<ShortsWindow>().FirstOrDefault();
        check("Shorts UI: window opens for Cancel", win is { IsVisible: true });
        if (win != null)
        {
            ShortsUiTest.Invoke(win.CancelButton);
            ShortsUiTest.Wait(() => !win.IsVisible, 2000);
            check("Shorts UI: Cancel closes the window", !win.IsVisible);
        }

        // Planner still works when scene hits and loudness are unavailable (ffmpeg / Whisper missing).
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
    }
}
