using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>Month view of the upload queue, with scheduling for YouTube and Facebook.</summary>
sealed class PostCalendarWindow : Window
{
    readonly MainWindow main;
    DateTime month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    DateTime selected = DateTime.Today;
    readonly TextBlock title = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly UniformGrid grid = new() { Columns = 7 };
    readonly StackPanel dayList = new();
    readonly TextBlock hint = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBox whenBox = new() { Margin = new Thickness(0, 4, 0, 0) };

    public PostCalendarWindow(MainWindow main)
    {
        this.main = main;
        Title = "Posting calendar"; Width = 720; Height = 640; MinWidth = 560; MinHeight = 480;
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

        var dock = new DockPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var close = WindowFit.CloseButton(this, "Close posting calendar");
        var prev = Btn("‹", () => { month = month.AddMonths(-1); Draw(); });
        var next = Btn("›", () => { month = month.AddMonths(1); Draw(); });
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(prev, Dock.Right);
        title.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg");
        head.Children.Add(close); head.Children.Add(next); head.Children.Add(prev); head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);

        hint.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        hint.Text = "YouTube and Facebook can schedule. Other platforms upload immediately. Queued jobs can be moved to a new time.";
        DockPanel.SetDock(hint, Dock.Bottom); dock.Children.Add(hint);

        var foot = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(foot, Dock.Bottom);
        foot.Children.Add(Dim("Schedule selected queued post (local time)"));
        foot.Children.Add(whenBox);
        var apply = new Button { Content = "Set schedule", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        apply.SetResourceReference(StyleProperty, "Primary");
        apply.Click += (_, _) => ApplySchedule();
        foot.Children.Add(apply);
        dock.Children.Add(foot);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        var left = new DockPanel();
        var dow = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var d in new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" })
            dow.Children.Add(Dim(d));
        DockPanel.SetDock(dow, Dock.Top); left.Children.Add(dow);
        left.Children.Add(grid);
        body.Children.Add(left);
        var right = new DockPanel { Margin = new Thickness(12, 0, 0, 0) };
        var rh = Head("That day"); DockPanel.SetDock(rh, Dock.Top); right.Children.Add(rh);
        right.Children.Add(new ScrollViewer { Content = dayList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(right, 1); body.Children.Add(right);
        dock.Children.Add(body);
        root.Child = dock;

        UploadQueue.Changed += OnQueue;
        Closed += (_, _) => UploadQueue.Changed -= OnQueue;
        Loaded += (_, _) => Draw();
    }

    void OnQueue() => Dispatcher.BeginInvoke(Draw);

    Button Btn(string t, Action a) { var b = new Button { Content = t, Width = 32, Margin = new Thickness(4, 0, 0, 0) }; b.Click += (_, _) => a(); return b; }
    TextBlock Dim(string s) { var t = new TextBlock { Text = s, FontSize = 11.5, TextWrapping = TextWrapping.Wrap }; t.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim"); return t; }
    TextBlock Head(string s) { var t = new TextBlock { Text = s, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) }; t.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg"); return t; }

    List<CalendarPost> Posts()
    {
        var list = new List<CalendarPost>();
        foreach (var j in UploadQueue.Jobs)
        {
            var when = UploadQueue.WhenOf(j) ?? j.Added;
            string title = j.Values.GetValueOrDefault("title") ?? j.Values.GetValueOrDefault("caption") ?? System.IO.Path.GetFileName(j.File);
            list.Add(new CalendarPost(j.Id, j.PlatformId, j.PlatformName, title, when, j.ManualShare ? XShare.ManualShare : j.Status.ToString()));
        }
        return list;
    }

    void Draw()
    {
        title.Text = month.ToString("MMMM yyyy");
        grid.Children.Clear();
        var posts = Posts();
        foreach (var day in PostCalendar.MonthCells(month.Year, month.Month))
        {
            var cell = new Border { Margin = new Thickness(2), Padding = new Thickness(4), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), MinHeight = 52, Cursor = Cursors.Hand, Tag = day };
            bool inMonth = day.Month == month.Month;
            bool sel = day.Date == selected.Date;
            cell.SetResourceReference(Border.BackgroundProperty, sel ? "B.Selected" : "B.Input.Bg");
            cell.SetResourceReference(Border.BorderBrushProperty, "B.Input.Border");
            var sp = new StackPanel();
            var n = new TextBlock { Text = day.Day.ToString(), FontWeight = sel ? FontWeights.Bold : FontWeights.Normal, Opacity = inMonth ? 1 : 0.4 };
            n.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg");
            sp.Children.Add(n);
            int count = PostCalendar.OnDay(posts, day).Count;
            if (count > 0) sp.Children.Add(Dim(count + " post" + (count == 1 ? "" : "s")));
            cell.Child = sp;
            var captured = day;
            cell.MouseLeftButtonUp += (_, _) => { selected = captured; Draw(); };
            grid.Children.Add(cell);
        }
        dayList.Children.Clear();
        var today = PostCalendar.OnDay(posts, selected);
        if (today.Count == 0) dayList.Children.Add(Dim("No posts on this day."));
        foreach (var p in today)
        {
            var card = new Border { Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Tag = p.Id, Cursor = Cursors.Hand };
            card.SetResourceReference(Border.BackgroundProperty, "B.Input.Bg");
            card.SetResourceReference(Border.BorderBrushProperty, "B.Input.Border");
            var col = new StackPanel();
            var h = new TextBlock { Text = p.PlatformName + " · " + p.Status, FontWeight = FontWeights.SemiBold };
            h.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg");
            col.Children.Add(h);
            col.Children.Add(Dim(p.Title));
            col.Children.Add(Dim(p.When.ToString("HH:mm") + (PostCalendar.CanSchedule(p.PlatformId) ? " · can schedule" : " · posts on upload")));
            card.Child = col;
            card.MouseLeftButtonUp += (_, _) => { whenBox.Text = PostCalendar.FormatWhen(p.When); whenBox.Tag = p.Id; };
            dayList.Children.Add(card);
        }
        whenBox.Text = PostCalendar.FormatWhen(selected.Date.AddHours(18));
    }

    void ApplySchedule()
    {
        if (whenBox.Tag is not string id) { hint.Text = "Pick a post on the right first."; return; }
        var job = UploadQueue.Jobs.FirstOrDefault(j => j.Id == id);
        if (job == null) { hint.Text = "That job is gone."; return; }
        if (!PostCalendar.CanSchedule(job.PlatformId)) { hint.Text = job.PlatformName + " cannot schedule through its API."; return; }
        if (!DateTime.TryParse(whenBox.Text, out var when)) { hint.Text = "Enter a date and time."; return; }
        if (!UploadQueue.Reschedule(job, when)) { hint.Text = "Only queued jobs can be rescheduled."; return; }
        hint.Text = $"Scheduled {job.PlatformName} for {PostCalendar.FormatWhen(when)}.";
        selected = when.Date;
        month = new DateTime(when.Year, when.Month, 1);
        Draw();
    }
}

public partial class MainWindow
{
    PostCalendarWindow? calendarWin;
    internal void OpenPostCalendar()
    {
        if (calendarWin is { IsLoaded: true }) { calendarWin.Activate(); return; }
        calendarWin = new PostCalendarWindow(this) { Owner = this };
        calendarWin.Closed += (_, _) => calendarWin = null;
        calendarWin.Show();
    }

    /// <summary>Queues every Short sequence (taller than wide, or named Short) into the render queue with the YouTube Shorts preset.</summary>
    internal int ExportAllShorts()
    {
        var home = ed.Seq;
        var shorts = ed.Sequences.Where(s => s.SeqH > s.SeqW || s.Name.StartsWith("Short", StringComparison.OrdinalIgnoreCase)).ToList();
        if (shorts.Count == 0) { SetTask("No Short sequences to export — create some with Auto-create Shorts first", 4000); return 0; }
        var preset = ExportSettings.Presets.First(p => p.Name == "YouTube Shorts").Clone();
        string dir = ProjectFolder() ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "V-Edit Shorts");
        try { System.IO.Directory.CreateDirectory(dir); }
        catch (Exception ex)
        {
            Alert.Show(this, "The Shorts folder could not be created.\n\n" + ex.Message, "Export all Shorts", AlertKind.Error);
            return 0;
        }
        int n = 0;
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var sq in shorts)
            {
                ed.Activate(sq);
                string name = string.Concat(sq.Name.Split(System.IO.Path.GetInvalidFileNameChars()));
                string path = UniqueShortPath(dir, name, taken);
                taken.Add(path);
                RenderQueue.Add(ed, preset, path);
                n++;
            }
        }
        finally { ed.Activate(home); }
        ShowDock("Queue");
        SetTask($"Queued {n} Short{(n == 1 ? "" : "s")} for export", 4000);
        return n;
    }

    /// <summary>A free .mp4 path. Two Shorts with the same name, or a file already on disk, must not overwrite each other.</summary>
    internal static string UniqueShortPath(string dir, string name, ISet<string>? taken = null)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Short";
        string path = System.IO.Path.Combine(dir, name + ".mp4");
        for (int i = 2; System.IO.File.Exists(path) || taken?.Contains(path) == true
             || RenderQueue.Jobs.Any(j => string.Equals(j.Output, path, StringComparison.OrdinalIgnoreCase)); i++)
            path = System.IO.Path.Combine(dir, name + " " + i + ".mp4");
        return path;
    }
}
