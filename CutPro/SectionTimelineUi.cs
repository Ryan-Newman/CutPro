using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CutPro;

/// <summary>Section container menus on the timeline (partial TimelineView).</summary>
public partial class TimelineView
{
    /// <summary>Seek and play from section start through section end (uses In / Out marks).</summary>
    public event Action<double, double>? SectionPlayRequested;

    bool SectionMenu(Point p)
    {
        if (SectionAt(p) is not { } s) return false;
        var menu = new ContextMenu();
        AddSectionMenuItems(menu, s);
        menu.PlacementTarget = this; menu.IsOpen = true;
        return true;
    }

    /// <summary>Container commands — used by the empty-area menu and as a submenu on clip right-click.</summary>
    internal void AddSectionMenuItems(ItemsControl menu, SeqSection s)
    {
        MenuItem Item(string text, Action a, ItemsControl? into = null, bool check = false, bool enabled = true)
        {
            var mi = new MenuItem { Header = text, IsChecked = check, IsEnabled = enabled };
            mi.Click += (_, _) => a(); (into ?? menu).Items.Add(mi); return mi;
        }
        Item($"Play “{s.DisplayLabel}”", () => SectionPlayRequested?.Invoke(s.Start, s.End));
        Item(s.Collapsed ? "Expand container" : "Collapse container", () =>
            Ed.SectionEdit(() => { var x = Ed.Sections.FirstOrDefault(z => z.Id == s.Id); if (x != null) x.Collapsed = !x.Collapsed; }, "Toggle section"));
        menu.Items.Add(new Separator());
        Item("Transition after container…", () => SectionTransitionDialog.ShowFor(Ed, s));
        Item("Remove transition after container", () =>
            Ed.SectionEdit(() => { var x = Ed.Sections.FirstOrDefault(z => z.Id == s.Id); if (x != null) x.TransitionAfter = null; }, "Section transition"), enabled: s.TransitionAfter != null);
        menu.Items.Add(new Separator());
        Item("Remove container", () => Ed.RemoveSection(s.Id));
    }
}

/// <summary>Small dialog to pick or remove the transition after a timeline container.</summary>
static class SectionTransitionDialog
{
    public static void ShowFor(Editor ed, SeqSection section)
    {
        var win = new Window
        {
            Title = "Container transition",
            Width = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = System.Windows.Media.Brushes.Transparent,
        };
        var root = new Border { Padding = new Thickness(18), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = $"Transition after “{section.DisplayLabel}” at {TimeUtil.Format(section.End)}.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });
        var kind = new ComboBox { MinWidth = 220 };
        foreach (var d in Transitions.VideoDefs) kind.Items.Add(d.Name);
        kind.SelectedItem = section.TransitionAfter?.Kind ?? "Cross Dissolve";
        var dur = new Slider { Minimum = 0.15, Maximum = 2.5, Value = section.TransitionAfter?.Dur ?? 0.5, TickFrequency = 0.25, Width = 220 };
        var durLbl = new TextBlock { FontSize = 11.5, Opacity = 0.85 };
        durLbl.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        void SyncDur() => durLbl.Text = $"{dur.Value:0.##} seconds";
        dur.ValueChanged += (_, _) => SyncDur();
        SyncDur();
        stack.Children.Add(new TextBlock { Text = "Transition", FontWeight = FontWeights.SemiBold });
        stack.Children.Add(kind);
        stack.Children.Add(new TextBlock { Text = "Duration", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
        stack.Children.Add(dur);
        stack.Children.Add(durLbl);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = "Apply", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        ok.SetResourceReference(Button.StyleProperty, "Primary");
        ok.Click += (_, _) =>
        {
            var name = kind.SelectedItem as string ?? "Cross Dissolve";
            ed.SectionEdit(() =>
            {
                var x = ed.Sections.FirstOrDefault(z => z.Id == section.Id);
                if (x != null) x.TransitionAfter = new Transition { Kind = name, Dur = dur.Value };
            }, "Section transition");
            ed.ApplySectionTransitions();
            win.Close();
        };
        var rem = new Button { Content = "Remove", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        rem.Click += (_, _) =>
        {
            ed.SectionEdit(() => { var x = ed.Sections.FirstOrDefault(z => z.Id == section.Id); if (x != null) x.TransitionAfter = null; }, "Section transition");
            win.Close();
        };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 6, 12, 6) };
        cancel.Click += (_, _) => win.Close();
        row.Children.Add(ok); row.Children.Add(rem); row.Children.Add(cancel);
        stack.Children.Add(row);
        root.Child = stack;
        win.Content = root;
        win.ShowDialog();
    }
}