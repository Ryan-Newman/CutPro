using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>One “Clean up speech” action: fillers + pause trim, sliders, and a preview of the cuts.</summary>
sealed class SpeechCleanupWindow : Window
{
    readonly MainWindow main; readonly Editor ed;
    readonly Slider minPause = new() { Minimum = 0.3, Maximum = 2.5, Value = 0.8, TickFrequency = 0.1 };
    readonly Slider padding = new() { Minimum = 0, Maximum = 0.4, Value = 0.08, TickFrequency = 0.02 };
    readonly CheckBox repeats = new() { Content = "Flag repeated or restarted takes", IsChecked = true, Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBlock pauseLbl = new() { FontSize = 11.5 };
    readonly TextBlock padLbl = new() { FontSize = 11.5 };
    readonly StackPanel preview = new();
    readonly TextBlock status = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    List<CleanupCut> cuts = new();

    public SpeechCleanupWindow(MainWindow main, Editor ed)
    {
        this.main = main; this.ed = ed;
        Title = "Clean up speech"; Width = 560; Height = 620; MinWidth = 460; MinHeight = 420;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.Transparent;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 44, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(8), UseAeroCaptionButtons = false });
        var root = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Glass.Tint");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Glass.Edge");
        Content = root;
        SourceInitialized += (_, _) => AlertWindow.Backdrop(this, root);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        WindowFit.Attach(this);

        var stack = new DockPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var close = WindowFit.CloseButton(this, "Close clean up speech");
        DockPanel.SetDock(close, Dock.Right);
        var headText = new TextBlock { Text = "Clean up speech", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        headText.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg");
        head.Children.Add(close); head.Children.Add(headText);
        DockPanel.SetDock(head, Dock.Top); stack.Children.Add(head);
        var intro = Dim("Removes filler words (um, uh, erm…) and trims pauses longer than the minimum. Padding keeps a little air around speech. Preview the cuts, then apply — one undo step.");
        DockPanel.SetDock(intro, Dock.Top); stack.Children.Add(intro);

        var foot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(foot, Dock.Bottom);
        var apply = new Button { Content = "Apply cuts", Padding = new Thickness(14, 5, 14, 5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        apply.SetResourceReference(StyleProperty, "Primary");
        apply.Click += (_, _) => Apply();
        foot.Children.Add(apply);
        status.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        foot.Children.Add(status);
        stack.Children.Add(foot);

        var body = new StackPanel();
        body.Children.Add(Head("Minimum pause"));
        body.Children.Add(minPause);
        pauseLbl.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        body.Children.Add(pauseLbl);
        body.Children.Add(Head("Padding"));
        body.Children.Add(padding);
        padLbl.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        body.Children.Add(padLbl);
        repeats.SetResourceReference(Control.ForegroundProperty, "B.Fg");
        body.Children.Add(repeats);
        body.Children.Add(Head("Preview of the cuts"));
        body.Children.Add(new ScrollViewer { Content = preview, Height = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        stack.Children.Add(body);
        root.Child = stack;

        minPause.ValueChanged += (_, _) => Refresh();
        padding.ValueChanged += (_, _) => Refresh();
        repeats.Checked += (_, _) => Refresh();
        repeats.Unchecked += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
    }

    static TextBlock Dim(string s)
    {
        var t = new TextBlock { Text = s, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        return t;
    }
    TextBlock Head(string s)
    {
        var t = new TextBlock { Text = s, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg");
        return t;
    }

    void Refresh()
    {
        pauseLbl.Text = $"{minPause.Value:0.00} s";
        padLbl.Text = $"{padding.Value:0.00} s kept on each side";
        var words = Transcript.Of(ed).Select(w => new CleanWord(w.W, w.T0, w.T1)).ToList();
        preview.Children.Clear();
        if (words.Count == 0)
        {
            cuts = new();
            preview.Children.Add(Dim("No transcript yet — open the Transcript panel and transcribe first. Cleanup stays on this PC."));
            status.Text = "";
            return;
        }
        cuts = SpeechCleanup.Plan(words, minPause.Value, padding.Value, repeats.IsChecked == true);
        if (cuts.Count == 0) preview.Children.Add(Dim("Nothing to cut with these settings."));
        foreach (var c in cuts)
        {
            var line = Dim($"{TimeUtil.Format(c.Start, false)} – {TimeUtil.Format(c.End, false)}  ({c.Dur:0.00} s)  {c.Reason}");
            preview.Children.Add(line);
        }
        double total = cuts.Sum(c => c.Dur);
        status.Text = $"{cuts.Count} cut{(cuts.Count == 1 ? "" : "s")} · {total:0.00} s removed if applied.";
    }

    void Apply()
    {
        if (cuts.Count == 0) { status.Text = "Nothing to apply."; return; }
        ed.RemoveRanges(cuts.Select(c => (c.Start, c.End)), "Clean up speech");
        main.SetTask($"Clean up speech: {cuts.Count} cut{(cuts.Count == 1 ? "" : "s")}", 4000);
        Close();
    }
}

public partial class MainWindow
{
    internal void OpenSpeechCleanup()
    {
        Pause();
        var w = new SpeechCleanupWindow(this, ed) { Owner = this };
        Alert.Hook(w);
        w.Show();
    }
}
