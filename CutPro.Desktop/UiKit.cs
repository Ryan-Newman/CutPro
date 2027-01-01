using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CutPro;

namespace CutPro.Desktop;

sealed class UiKit
{
    public DesktopPalette P { get; }
    public DesktopRadii R { get; }
    public DesktopLayoutKind Layout { get; }
    public DesktopThemeMode Mode { get; }
    public bool Mac { get; }
    public bool Compact { get; }
    public FontFamily UiFont { get; }
    public FontFamily DisplayFont { get; }
    public FontFamily MonoFont { get; }

    public UiKit(DesktopShell shell, bool mac)
    {
        Layout = shell.Layout;
        Mode = shell.Mode;
        Compact = shell.Compact;
        Mac = mac;
        P = DesktopTokens.PaletteOf(Layout, Mode);
        R = DesktopTokens.RadiiOf(Layout);
        UiFont = Layout == DesktopLayoutKind.GuidedScript
            ? new FontFamily("avares://CutPro.Desktop/Assets/Fonts#Inter")
            : new FontFamily(DesktopTokens.FontOf(Layout, mac));
        DisplayFont = new FontFamily("avares://CutPro.Desktop/Assets/Fonts#V-Edit Display");
        MonoFont = new FontFamily(DesktopTokens.MonoOf(mac));
    }

    public IBrush B(string hex) => Brush.Parse(hex);
    public Color C(string hex) => Color.Parse(hex);
    public IBrush Bg => B(P.Bg);
    public IBrush Chrome => B(P.Chrome);
    public IBrush Surface => B(P.Surface);
    public IBrush Raised => B(P.Raised);
    public IBrush Border => B(P.Border);
    public IBrush Text => B(P.Text);
    public IBrush Text2 => B(P.Text2);
    public IBrush Gold => B(P.Gold);
    public IBrush GoldText => B(P.GoldText);
    public IBrush OnGold => B(P.OnGold);

    public TextBlock T(string text, double size, IBrush? color = null, FontWeight? weight = null, FontFamily? font = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = color ?? Text,
        FontWeight = weight ?? FontWeight.Normal,
        FontFamily = font ?? UiFont,
        TextWrapping = TextWrapping.Wrap,
    };

    public Button Btn(string label, bool primary = false)
    {
        var b = new Button
        {
            Content = label,
            Height = Layout == DesktopLayoutKind.GuidedScript ? 32 : 28,
            Padding = new Thickness(11, 0),
            CornerRadius = new CornerRadius(R.Control),
            Background = primary ? Gold : Raised,
            Foreground = primary ? OnGold : Text,
            BorderBrush = primary ? Gold : Border,
            BorderThickness = new Thickness(1),
            FontFamily = UiFont,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return b;
    }

    public Border Chip(string label, bool on = false) => new()
    {
        Height = 26,
        Padding = new Thickness(10, 0),
        CornerRadius = new CornerRadius(999),
        Background = on ? B(Mode == DesktopThemeMode.Dark ? "#24F0D05A" : "#29C9A227") : Surface,
        BorderBrush = on ? Gold : Border,
        BorderThickness = new Thickness(1),
        Child = T(label, 11.5, on ? GoldText : Text, on ? FontWeight.SemiBold : FontWeight.Normal),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public Border Pane(Control child, double? width = null, double? height = null) => new()
    {
        Width = width ?? double.NaN,
        Height = height ?? double.NaN,
        Background = Surface,
        BorderBrush = Border,
        BorderThickness = Layout == DesktopLayoutKind.StudioPages ? new Thickness(0) : new Thickness(1),
        CornerRadius = new CornerRadius(R.Panel),
        ClipToBounds = true,
        Child = child,
    };

    public Border Hd(string title, Control? right = null)
    {
        var row = new DockPanel { Height = 30, LastChildFill = true };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
        var caps = Layout == DesktopLayoutKind.StudioPages;
        row.Children.Add(T(caps ? title.ToUpperInvariant() : title, caps ? 10.5 : 12, caps ? Text2 : Text, FontWeight.SemiBold));
        return new Border
        {
            BorderBrush = Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(10, 0),
            Child = row,
            Height = 30,
        };
    }

    public Border Thumb(int scene, double w, double h, double radius = 4)
    {
        var g = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(C(SampleData.Scene[scene % 6]), 0),
                new GradientStop(C("#070707"), 1),
            },
        };
        return new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(radius),
            Background = g,
            ClipToBounds = true,
        };
    }

    public Control Viewer(int scene, bool cap, bool vertical, string? label = null)
    {
        var thumb = Thumb(scene, vertical ? 180 : 420, vertical ? 320 : 236, 2);
        thumb.HorizontalAlignment = HorizontalAlignment.Center;
        thumb.VerticalAlignment = VerticalAlignment.Center;
        if (cap)
        {
            double tw = vertical ? 180 : 420, th = vertical ? 320 : 236;
            var panel = new Panel { Width = tw, Height = th };
            panel.Children.Add(thumb);
            var capRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, vertical ? 70 : 28),
            };
            capRow.Children.Add(T("BE ", vertical ? 15 : 17, Brushes.White, FontWeight.ExtraBold));
            capRow.Children.Add(T("STILL", vertical ? 15 : 17, B("#FFD25A"), FontWeight.ExtraBold));
            panel.Children.Add(capRow);
            thumb = new Border { Child = panel, Background = Brushes.Transparent, Width = tw, Height = th };
        }
        var host = new Panel { Background = Brushes.Black };
        host.Children.Add(thumb);
        if (label != null)
            host.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = B("#D9D2C0"), Margin = new Thickness(10, 8, 0, 0) });
        return host;
    }

    public Control Transport()
    {
        var row = new DockPanel { Height = 34, LastChildFill = true };
        var left = T("00:12:41:08", 13, GoldText, FontWeight.Medium, MonoFont);
        left.VerticalAlignment = VerticalAlignment.Center;
        left.Margin = new Thickness(10, 0);
        DockPanel.SetDock(left, Dock.Left);
        var right = T("00:48:12:00", 12, Text2, FontWeight.Normal, MonoFont);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(10, 0);
        DockPanel.SetDock(right, Dock.Right);
        var mid = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        mid.Children.Add(T("◀◀", 14, Text));
        mid.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Gold, Child = T("▶", 12, OnGold) });
        mid.Children.Add(T("▶▶", 14, Text));
        row.Children.Add(left);
        row.Children.Add(right);
        row.Children.Add(mid);
        return new Border { Background = Surface, BorderBrush = Border, BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
    }
}
