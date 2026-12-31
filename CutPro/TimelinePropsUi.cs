using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>Compact “layer properties” chip on the timeline; click opens a quick-edit popup above the chip.</summary>
public partial class MainWindow
{
    Border? tlPropsChip;
    internal FrameworkElement? TimelinePropsChipForTest => tlPropsChip;
    TextBlock? tlPropsTitle, tlPropsMeta;
    Popup? tlPropsPopup;
    bool tlPropsBusy;

    void InitTimelineProps()
    {
        tlPropsChip = new Border
        {
            MinWidth = 160, MaxWidth = 280, Height = 44, Margin = new Thickness(8, 0, 0, 28),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
            Padding = new Thickness(10, 6, 10, 6), Visibility = Visibility.Collapsed,
            ToolTip = "Clip / layer properties — click for quick edit",
        };
        tlPropsChip.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        tlPropsChip.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        tlPropsChip.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.3 };
        Panel.SetZIndex(tlPropsChip, 40);
        Grid.SetRow(tlPropsChip, 1);   // overlay the timeline; row 0 is the header, and this chip would stretch that Auto row

        tlPropsTitle = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        tlPropsMeta = new TextBlock { FontSize = 10, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis };
        tlPropsMeta.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        var stack = new StackPanel();
        stack.Children.Add(tlPropsTitle);
        stack.Children.Add(tlPropsMeta);
        tlPropsChip.Child = stack;
        tlPropsChip.MouseLeftButtonUp += (_, e) => { OpenTimelinePropsPopup(); e.Handled = true; };

        PanelGrid.Children.Add(tlPropsChip);
        ed.Changed += RefreshTimelinePropsChip;
        ed.PropsChanged += RefreshTimelinePropsChip;
        RefreshTimelinePropsChip();
    }

    void RefreshTimelinePropsChip()
    {
        if (tlPropsChip == null || tlPropsTitle == null || tlPropsMeta == null) return;
        var c = ed.Selected;
        if (c == null)
        {
            tlPropsChip.Visibility = Visibility.Collapsed;
            if (tlPropsPopup != null) tlPropsPopup.IsOpen = false;
            return;
        }
        var m = ed.MediaOf(c);
        string kind = c.Kind switch
        {
            ClipKind.Audio => "Audio",
            ClipKind.Text => "Title",
            ClipKind.Image => "Image",
            ClipKind.Adjustment => "Adjustment",
            _ => m?.Type == ClipKind.Video ? "Video" : "Clip",
        };
        string name = c.Kind == ClipKind.Text ? (string.IsNullOrWhiteSpace(c.Text) ? "Title" : c.Text)
            : m?.Name ?? kind;
        tlPropsTitle.Text = name.Length > 36 ? name[..34] + "…" : name;
        string extras = c.Kind == ClipKind.Audio
            ? $"Vol {c.Volume:0.#}% · Fade {c.FadeIn:0.##}/{c.FadeOut:0.##}s"
            : c.Kind == ClipKind.Text
                ? $"{TimeUtil.Format(c.Dur)} · Opacity {c.Opacity:0.#}%"
                : $"Scale {c.Scale:0.#}% · Opacity {c.Opacity:0.#}% · {c.Speed:0.#}%";
        if (c.TransIn != null || c.TransOut != null)
            extras += " · Fx";
        tlPropsMeta.Text = $"{kind} · {Tracks.Label(c.Track)} · {extras}";
        tlPropsChip.Visibility = Visibility.Visible;
        if (tlPropsPopup is { IsOpen: true }) RebuildTimelinePropsPopupBody();
    }

    void OpenTimelinePropsPopup()
    {
        if (ed.Selected == null || tlPropsChip == null) return;
        if (tlPropsPopup is { IsOpen: true }) { tlPropsPopup.IsOpen = false; return; }

        var body = new StackPanel { Width = 280, Margin = new Thickness(12) };
        var frame = new Border
        {
            Child = body, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.4 },
        };
        frame.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        frame.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        frame.SetResourceReference(Control.ForegroundProperty, "B.Fg");

        tlPropsPopup = new Popup
        {
            Child = frame, PlacementTarget = tlPropsChip, Placement = PlacementMode.Top,
            VerticalOffset = -8, StaysOpen = false, AllowsTransparency = true, IsOpen = true,
        };
        RebuildTimelinePropsPopupBody();
    }

    void RebuildTimelinePropsPopupBody()
    {
        if (tlPropsPopup?.Child is not Border { Child: StackPanel body } || ed.Selected is not { } c) return;
        body.Children.Clear();
        var m = ed.MediaOf(c);
        body.Children.Add(new TextBlock
        {
            Text = "Quick edit", FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 0, 0, 4),
        });
        body.Children.Add(new TextBlock
        {
            Text = c.Kind == ClipKind.Text ? c.Text : m?.Name ?? "Clip",
            FontSize = 11, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 8),
        });

        void Row(string label, double min, double max, double step, double val, Action<double> set, string fmt = "0.##")
        {
            var lab = new TextBlock { Text = label, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
            lab.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
            body.Children.Add(lab);
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var tb = new TextBox { Width = 52, Text = val.ToString(fmt, CultureInfo.InvariantCulture), Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(tb, Dock.Right);
            var sl = new Slider { Minimum = min, Maximum = max, Value = val, VerticalAlignment = VerticalAlignment.Center };
            if (step > 0) sl.TickFrequency = step;
            sl.ValueChanged += (_, _) =>
            {
                if (tlPropsBusy) return;
                tlPropsBusy = true;
                double v = Math.Round(sl.Value / Math.Max(step, 0.01)) * Math.Max(step, 0.01);
                set(v); tb.Text = v.ToString(fmt, CultureInfo.InvariantCulture);
                ed.Touch(); RefreshTimelinePropsChip();
                tlPropsBusy = false;
            };
            tb.LostKeyboardFocus += (_, _) =>
            {
                if (double.TryParse(tb.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                {
                    v = Math.Clamp(v, min, max);
                    tlPropsBusy = true; sl.Value = v; set(v); ed.Touch(); RefreshTimelinePropsChip(); tlPropsBusy = false;
                }
            };
            row.Children.Add(tb); row.Children.Add(sl);
            body.Children.Add(row);
        }

        if (c.Kind != ClipKind.Audio)
        {
            Row("Opacity %", 0, 100, 1, c.Opacity, v => c.Opacity = v, "0.#");
            if (c.Kind != ClipKind.Text && c.Kind != ClipKind.Adjustment)
                Row("Scale %", 1, 400, 1, c.Scale, v => c.Scale = v, "0.#");
            Row("Fade in (s)", 0, 5, 0.05, c.FadeIn, v => c.FadeIn = v);
            Row("Fade out (s)", 0, 5, 0.05, c.FadeOut, v => c.FadeOut = v);
            if (c.Kind is ClipKind.Video or ClipKind.Image)
                Row("Speed %", 1, 400, 1, c.Speed, v => c.Speed = v, "0.#");
        }
        else
        {
            Row("Volume %", 0, 200, 1, c.Volume, v => c.Volume = v, "0.#");
            Row("Fade in (s)", 0, 5, 0.05, c.FadeIn, v => c.FadeIn = v);
            Row("Fade out (s)", 0, 5, 0.05, c.FadeOut, v => c.FadeOut = v);
        }

        if (c.Kind == ClipKind.Text)
        {
            var tb = new TextBox { Text = c.Text, AcceptsReturn = false, Margin = new Thickness(0, 6, 0, 0) };
            tb.TextChanged += (_, _) => { c.Text = tb.Text; ed.Touch(); RefreshTimelinePropsChip(); };
            body.Children.Add(new TextBlock { Text = "Text", FontSize = 11, Margin = new Thickness(0, 6, 0, 2), Opacity = 0.75 });
            body.Children.Add(tb);
        }

        var open = new Button
        {
            Content = "Open Effect Controls", Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(10, 5, 10, 5),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        open.Click += (_, _) =>
        {
            if (tlPropsPopup != null) tlPropsPopup.IsOpen = false;
            ShowDock("Inspector");
            BuildInspector();
        };
        body.Children.Add(open);
    }
}
