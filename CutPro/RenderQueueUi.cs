using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CutPro;

/// <summary>The Queue panel (partial MainWindow, left side bar): render exports and publish uploads with progress, cancel / retry /
/// clear; Pause / Resume for each queue. The status bar shows the active job. Closing CutPro while jobs remain asks first.</summary>
public partial class MainWindow
{
    DockPanel QueueView = null!;
    StackPanel queueList = null!;
    TextBlock queueHead = null!;
    Button queuePause = null!, uploadPause = null!;
    bool queueStale = true;

    void BuildQueueView()
    {
        QueueView = new DockPanel { Background = Brushes.Transparent };
        var head = new Grid { Height = 35 };                                  // (first child: the docking's drag handle)
        var title = new TextBlock { Text = "QUEUE" }; title.SetResourceReference(StyleProperty, "PaneHeader");
        head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top); QueueView.Children.Add(head);
        var bar = new DockPanel { Margin = new Thickness(8, 0, 8, 6) };
        queuePause = new Button { Content = "Pause renders", Padding = new Thickness(10, 3, 10, 3), ToolTip = "Pause the render queue after the current export finishes" };
        queuePause.Click += (_, _) => RenderQueue.Paused = !RenderQueue.Paused;
        uploadPause = new Button { Content = "Pause uploads", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Pause the upload queue after the current upload finishes" };
        uploadPause.Click += (_, _) => UploadQueue.Paused = !UploadQueue.Paused;
        var clear = new Button { Content = "Clear Finished", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
        clear.Click += (_, _) => { RenderQueue.ClearFinished(); UploadQueue.ClearFinished(); };
        var calendar = new Button { Content = "Calendar", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Posting calendar for the upload queue (YouTube and Facebook can schedule)" };
        calendar.Click += (_, _) => OpenPostCalendar();
        DockPanel.SetDock(queuePause, Dock.Left); DockPanel.SetDock(uploadPause, Dock.Left); DockPanel.SetDock(clear, Dock.Left); DockPanel.SetDock(calendar, Dock.Left);
        bar.Children.Add(queuePause); bar.Children.Add(uploadPause); bar.Children.Add(clear); bar.Children.Add(calendar);
        queueHead = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        queueHead.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        bar.Children.Add(queueHead);
        DockPanel.SetDock(bar, Dock.Top); QueueView.Children.Add(bar);
        queueList = new StackPanel { Margin = new Thickness(6, 0, 6, 6) };
        QueueView.Children.Add(new ScrollViewer { Content = queueList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        LeftHost.Children.Add(QueueView);
        QueueView.IsVisibleChanged += (_, _) => { if (QueueView.IsVisible) RefreshQueue(); };
        RenderQueue.Changed += () => { queueStale = true; Dispatcher.BeginInvoke(QueueTick, System.Windows.Threading.DispatcherPriority.Background); };
        UploadQueue.Changed += () => { queueStale = true; Dispatcher.BeginInvoke(QueueTick, System.Windows.Threading.DispatcherPriority.Background); };
        RefreshQueue();
    }

    long queueDrawn;
    /// <summary>Throttled (≤ 5 per second): the panel while it shows, the status bar task while a job runs.</summary>
    void QueueTick()
    {
        if (!queueStale) return;
        long now = Environment.TickCount64;
        if (now - queueDrawn < 200) { Dispatcher.BeginInvoke(async () => { await Task.Delay(220); QueueTick(); }); return; }
        queueDrawn = now;
        RefreshQueue();
        var curR = RenderQueue.Current;
        var curU = UploadQueue.Current;
        int leftR = RenderQueue.Jobs.Count(j => j.Status == RenderQueue.State.Queued);
        int leftU = UploadQueue.Jobs.Count(j => j.Status == UploadQueue.State.Queued);
        if (curU != null) SetTask($"Upload: {curU.PlatformName} {curU.Progress * 100:0}%" + (leftU > 0 ? $" · {leftU} waiting" : ""), 0);
        else if (curR != null) SetTask($"Render queue: “{curR.Name}” {curR.Progress * 100:0}%" + (leftR > 0 ? $" · {leftR} waiting" : ""), 0);
        else if (UploadQueue.Jobs.Any(j => j.Finished is { } f && (DateTime.Now - f).TotalSeconds < 1.5))
        {
            var last = UploadQueue.Jobs.Last(j => j.Finished != null);
            SetTask($"Upload: {last.PlatformName} {(last.Status == UploadQueue.State.Done ? "done" : last.Status.ToString().ToLowerInvariant())}", 3000);
        }
        else if (RenderQueue.Jobs.Any(j => j.Finished is { } f && (DateTime.Now - f).TotalSeconds < 1.5))
        {
            var last = RenderQueue.Jobs.Last(j => j.Finished != null);
            SetTask($"Render queue: “{last.Name}” {(last.Status == RenderQueue.State.Done ? "done" : last.Status.ToString().ToLowerInvariant())}", 3000);
        }
    }

    void RefreshQueue()
    {
        if (!Shows(QueueView) && !queueStale) return;
        queueStale = false;
        var renders = RenderQueue.Jobs;
        var uploads = UploadQueue.Jobs;
        queuePause.Content = RenderQueue.Paused ? "Resume renders" : "Pause renders";
        uploadPause.Content = UploadQueue.Paused ? "Resume uploads" : "Pause uploads";
        Loc.Apply(queuePause); Loc.Apply(uploadPause);
        int waitR = renders.Count(j => j.Status == RenderQueue.State.Queued), doneR = renders.Count(j => j.Status == RenderQueue.State.Done);
        int waitU = uploads.Count(j => j.Status == UploadQueue.State.Queued), doneU = uploads.Count(j => j.Status == UploadQueue.State.Done);
        var bits = new List<string>();
        if (renders.Count > 0) bits.Add($"renders {doneR} done · {waitR} waiting" + (RenderQueue.Paused ? " · paused" : ""));
        if (uploads.Count > 0) bits.Add($"uploads {doneU} done · {waitU} waiting" + (UploadQueue.Paused ? " · paused" : ""));
        queueHead.Text = string.Join(" · ", bits);
        queueList.Children.Clear();
        if (renders.Count == 0 && uploads.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "Nothing queued. Export ▸ Add to Queue… renders in the background. Publish queues uploads here and retries / resumes after a network drop.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 0),
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
            queueList.Children.Add(empty);
            return;
        }
        if (renders.Count > 0)
        {
            queueList.Children.Add(SectionLabel("RENDERS"));
            foreach (var j in renders) queueList.Children.Add(RenderCard(j));
        }
        if (uploads.Count > 0)
        {
            queueList.Children.Add(SectionLabel("UPLOADS"));
            foreach (var j in uploads) queueList.Children.Add(UploadCard(j));
        }
        Loc.Apply(queueList);
    }

    static TextBlock SectionLabel(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 8, 4, 4) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        return t;
    }

    Border RenderCard(RenderQueue.Job j)
    {
        var card = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        var sp = new StackPanel();
        var name = new TextBlock { Text = j.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var file = new TextBlock { Text = Path.GetFileName(j.Opts.OutputPath(j.Output)) + "  ·  " + j.Opts.Name, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = j.Output };
        file.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        sp.Children.Add(name); sp.Children.Add(file);
        sp.Children.Add(new ProgressBar { Height = 4, Maximum = 1, Value = j.Progress, Margin = new Thickness(0, 5, 0, 3) });
        string state = j.Status switch
        {
            RenderQueue.State.Queued => "Waiting",
            RenderQueue.State.Rendering => (j.Step.Length > 0 ? j.Step.TrimEnd('…', '.') + " — " : "Rendering — ") + $"{j.Progress * 100:0}%",
            RenderQueue.State.Done => $"Done in {((j.Finished ?? DateTime.Now) - (j.Started ?? DateTime.Now)).TotalSeconds:0} s",
            RenderQueue.State.Cancelled => "Cancelled",
            _ => "Failed: " + j.Error.Split('\n')[0],
        };
        var row = new DockPanel();
        var st = new TextBlock { Text = state, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = j.Error.Length > 0 ? j.Error : null };
        if (j.Status == RenderQueue.State.Failed) st.SetResourceReference(TextBlock.ForegroundProperty, "B.Error");
        void Btn(string glyph, string tip, Action a)
        {
            var b = new Button { Content = glyph, ToolTip = tip, FontSize = 11, Width = 24, Height = 22, Margin = new Thickness(2, 0, 0, 0) };
            b.SetResourceReference(StyleProperty, "Icon");
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => a();
            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
        }
        if (j.Status is RenderQueue.State.Queued or RenderQueue.State.Rendering) Btn("", "Cancel this export", () => RenderQueue.Cancel(j));
        else
        {
            Btn("", "Remove from the queue", () => RenderQueue.Remove(j));
            Btn("", "Render again (the sequence as it was queued)", () => RenderQueue.Retry(j));
            if (j.Status == RenderQueue.State.Done) Btn("", "Show in Explorer", () => RevealFile(j.Opts.ImageSequence ? Path.GetDirectoryName(j.Output)! : j.Output));
        }
        row.Children.Add(st);
        sp.Children.Add(row);
        card.Child = sp;
        return card;
    }

    Border UploadCard(UploadQueue.Job j)
    {
        var card = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        var sp = new StackPanel();
        var name = new TextBlock { Text = j.PlatformName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var file = new TextBlock { Text = Path.GetFileName(j.File), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = j.File };
        file.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        sp.Children.Add(name); sp.Children.Add(file);
        sp.Children.Add(new ProgressBar { Height = 4, Maximum = 1, Value = j.Progress, Margin = new Thickness(0, 5, 0, 3) });
        string state = j.Status switch
        {
            UploadQueue.State.Queued => "Waiting",
            UploadQueue.State.Uploading => (j.Step.Length > 0 ? j.Step : $"Uploading — {j.Progress * 100:0}%"),
            UploadQueue.State.Done => j.ManualShare ? XShare.ManualShare : j.Link.Length > 0 ? j.Link : "Done",
            UploadQueue.State.Cancelled => "Cancelled",
            _ => "Failed: " + j.Error.Split('\n')[0],
        };
        var row = new DockPanel();
        var st = new TextBlock { Text = state, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = j.Error.Length > 0 ? j.Error : (j.Link.Length > 0 ? j.Link : null) };
        if (j.Status == UploadQueue.State.Failed) st.SetResourceReference(TextBlock.ForegroundProperty, "B.Error");
        void Btn(string glyph, string tip, Action a)
        {
            var b = new Button { Content = glyph, ToolTip = tip, FontSize = 11, Width = 24, Height = 22, Margin = new Thickness(2, 0, 0, 0) };
            b.SetResourceReference(StyleProperty, "Icon");
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => a();
            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
        }
        if (j.Status is UploadQueue.State.Queued or UploadQueue.State.Uploading) Btn("", "Cancel this upload", () => UploadQueue.Cancel(j));
        else
        {
            Btn("", "Remove from the queue", () => UploadQueue.Remove(j));
            Btn("", "Upload again", () => UploadQueue.Retry(j));
            if (j.Status == UploadQueue.State.Done && j.Link.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                Btn("", "Open post", () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(j.Link) { UseShellExecute = true }); } catch { } });
            if (j.Status == UploadQueue.State.Done) Btn("", "Show file in Explorer", () => RevealFile(j.File));
        }
        row.Children.Add(st);
        sp.Children.Add(row);
        card.Child = sp;
        return card;
    }

    static void RevealFile(string path)
    {
        try { System.Diagnostics.Process.Start("explorer.exe", File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\""); } catch { }
    }

    /// <summary>Closing while a render or upload is running: ask (the jobs are lost).</summary>
    bool ConfirmQueueExit()
    {
        if (AppSettings.ReadOnly) return true;
        bool renderBusy = RenderQueue.Busy, uploadBusy = UploadQueue.Busy;
        if (!renderBusy && !uploadBusy) return true;
        int nR = RenderQueue.Jobs.Count(j => j.Status is RenderQueue.State.Queued or RenderQueue.State.Rendering);
        int nU = UploadQueue.Jobs.Count(j => j.Status is UploadQueue.State.Queued or UploadQueue.State.Uploading);
        var parts = new List<string>();
        if (nR > 0) parts.Add($"{nR} export{(nR == 1 ? "" : "s")}");
        if (nU > 0) parts.Add($"{nU} upload{(nU == 1 ? "" : "s")}");
        if (!Alert.Confirm(this, string.Join(" and ", parts) + " still in the queue. Quit and cancel them?", "Queue", "Quit", "Keep CutPro open", AlertKind.Warning)) return false;
        foreach (var j in RenderQueue.Jobs) RenderQueue.Cancel(j);
        foreach (var j in UploadQueue.Jobs) UploadQueue.Cancel(j);
        return true;
    }
}
