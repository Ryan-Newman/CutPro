using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace CutPro;

/// <summary>“Viral Video” sequence template: coloured timeline sections, intro hook text, recurring hooks, ending CTAs.</summary>
public static class ViralTemplate
{
    public const string Name = "Viral Video";

    /// <summary>Applies the template on the active sequence (one undo step for clips; sections undo separately).</summary>
    public static void Apply(MainWindow win, Editor ed, double hookEverySeconds, string waitMessage)
    {
        if (ed.End < 3) { Alert.Show(win, "Add at least a few seconds of video to the timeline first.", Name); return; }
        hookEverySeconds = Math.Clamp(hookEverySeconds, 8, 120);
        waitMessage = waitMessage.Trim().Length > 0 ? waitMessage.Trim() : "Wait until the end — the best part is coming!";
        double end = ed.End;
        double introEnd = Math.Min(8, end * 0.12);
        double outroStart = Math.Max(introEnd + 2, end - Math.Min(12, end * 0.15));

        var sections = new List<SeqSection>
        {
            new() { Kind = SeqSectionKind.Intro, Start = 0, End = introEnd, Label = "Intro hook" },
            new() { Kind = SeqSectionKind.Footage, Start = introEnd, End = outroStart, Label = "Footage" },
            new() { Kind = SeqSectionKind.Ending, Start = outroStart, End = end, Label = "Ending + CTA" },
        };
        for (double t = introEnd + hookEverySeconds; t < outroStart - hookEverySeconds * 0.5; t += hookEverySeconds)
            sections.Add(new SeqSection { Kind = SeqSectionKind.Hook, Start = t - 0.5, End = Math.Min(outroStart, t + 2.5), Label = "Hook reminder" });

        ed.Edit(() =>
        {
            if (!ed.Clips.Any(c => c.Kind == ClipKind.Text && c.Start < 0.5 && c.Track >= Tracks.V(2)))
            {
                var (x, y) = Themes.DefaultPosition(TextRole.Caption);
                var style = Themes.Get(ed.ThemeName).For(TextRole.Caption).Clone();
                style.Align = "Center";
                style.Size = 54;
                ed.Clips.Add(new Clip
                {
                    Kind = ClipKind.Text, Role = TextRole.Caption, Track = Tracks.V(2), Start = 0, Dur = Math.Max(2, introEnd),
                    Text = waitMessage, X = x, Y = 62, Style = style,
                });
            }

            void PlaceGraphic(string templateName, double start, int track)
            {
                var tmpl = GraphicLibrary.BuiltIn.FirstOrDefault(g => g.Name == templateName);
                if (tmpl == null) return;
                if (ed.Clips.Any(c => c.Kind == ClipKind.Text && Math.Abs(c.Start - start) < 1 && c.Track == track)) return;
                var clip = GraphicLibrary.Instance(tmpl);
                clip.Track = track;
                clip.Start = start;
                clip.Dur = Math.Min(6, end - start);
                ed.Clips.Add(clip);
            }
            PlaceGraphic("Like · comment · share", Math.Max(0, outroStart), Tracks.V(2));
            PlaceGraphic("Subscribe button", Math.Max(0, outroStart + 0.4), Tracks.V(3));
        }, "Viral Video template");

        ed.MarkEdit(() =>
        {
            ed.Markers.RemoveAll(m => m.Chapter && m.T <= end + 0.01);
            var i0 = new Marker { T = 0, Name = "Intro hook", Chapter = true, Color = MarkerColor.Yellow };
            var i1 = new Marker { T = introEnd, Name = "Footage", Chapter = true, Color = MarkerColor.Green };
            var i2 = new Marker { T = outroStart, Name = "Ending", Chapter = true, Color = MarkerColor.Red };
            ed.Markers.AddRange(new[] { i0, i1, i2 });
            ed.RaiseMarkers();
        }, "Viral template markers");

        var normalized = SeqSections.Normalized(sections, ed.End);
        foreach (var s in normalized)
            s.TransitionAfter ??= new Transition { Kind = "Cross Dissolve", Dur = 0.45 };
        ed.SplitClipsAtTimes(normalized.SelectMany(s => new[] { s.Start, s.End }).Distinct(), "Viral Video: container cuts");
        ed.SetSections(normalized, "Viral Video sections");
        ed.ApplySectionTransitions();
    }
}

/// <summary>Small dialog for hook interval and wait-until-the-end copy.</summary>
sealed class ViralTemplateDialog : Window
{
    readonly MainWindow main;
    readonly Editor ed;
    readonly Slider interval = new() { Minimum = 12, Maximum = 90, Value = 30, TickFrequency = 6, IsSnapToTickEnabled = true, Width = 220 };
    readonly TextBlock intervalSec = new() { FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
    readonly TextBox message = new() { Text = "Wait until the end — the payoff is worth it!", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 52 };

    public ViralTemplateDialog(MainWindow main, Editor ed)
    {
        this.main = main; this.ed = ed;
        Title = ViralTemplate.Name; Width = 460; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = main; Background = System.Windows.Media.Brushes.Transparent;
        var root = new Border { Padding = new Thickness(18), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "Adds colour-coded Intro, Footage, Hook, and Ending regions on the timeline, an intro “wait until the end” caption, "
                 + "hook bands every N seconds, and ending Like / Subscribe graphics.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });
        stack.Children.Add(new TextBlock { Text = "Hook reminder every (seconds)", FontWeight = FontWeights.SemiBold });
        stack.Children.Add(interval);
        intervalSec.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        void SyncSec() => intervalSec.Text = $"{interval.Value:0} seconds";
        interval.ValueChanged += (_, _) => SyncSec();
        SyncSec();
        stack.Children.Add(intervalSec);
        stack.Children.Add(new TextBlock { Text = "Intro message", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        stack.Children.Add(message);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = "Apply template", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        ok.SetResourceReference(StyleProperty, "Primary");
        ok.Click += (_, _) => { ViralTemplate.Apply(main, ed, interval.Value, message.Text); DialogResult = true; Close(); };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 6, 12, 6) };
        cancel.Click += (_, _) => Close();
        row.Children.Add(ok); row.Children.Add(cancel);
        stack.Children.Add(row);
        root.Child = stack;
        Content = root;
    }
}