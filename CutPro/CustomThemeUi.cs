using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace CutPro;

/// <summary>Theme creator: mix chrome from Glass / Stone / Metals / Nature, pick panel photos, upload your own.</summary>
public static class CustomThemeUi
{
    public static void Show(Window owner)
    {
        ThemeManager.Apply("Custom");
        var w = new CustomThemeWindow { Owner = owner.IsLoaded ? owner : null };
        w.WindowStartupLocation = w.Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        w.ShowDialog();
    }
}

sealed class CustomThemeWindow : Window
{
    string selectedRegion = "Win";
    readonly StackPanel regionList = new() { Margin = new Thickness(8) };
    readonly WrapPanel gallery = new() { Margin = new Thickness(4) };
    readonly ScrollViewer galleryScroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    readonly ComboBox chromeBox = new() { Width = 160, Margin = new Thickness(0, 0, 12, 0) };
    readonly TextBox accentBox = new() { Width = 90, Margin = new Thickness(0, 0, 8, 0) };
    readonly Slider dimSlider;

    public CustomThemeWindow()
    {
        Title = "Customize Theme";
        Width = 980; Height = 660; MinWidth = 640; MinHeight = 420;
        WindowFit.Attach(this);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResizeWithGrip;
        SetResourceReference(BackgroundProperty, "B.Popup.Bg");
        SetResourceReference(ForegroundProperty, "B.Fg");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 36, GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false,
        });

        var st = CustomTheme.State;
        dimSlider = new Slider { Minimum = 80, Maximum = 220, Value = st.Dim <= 0 ? 168 : st.Dim, Width = 160, VerticalAlignment = VerticalAlignment.Center };
        dimSlider.ValueChanged += (_, _) =>
        {
            st.Dim = (byte)dimSlider.Value; CustomTheme.Save();
            NatureScenes.ClearCache(); ThemeManager.Apply("Custom"); RebuildRegions();
        };

        var root = new DockPanel(); Content = root;

        var title = new DockPanel { Height = 36 };
        DockPanel.SetDock(title, Dock.Top);
        title.SetResourceReference(BackgroundProperty, "B.Surf.Title");
        var close = new Button { Content = "\uE8BB", Width = 40, Style = TryFindResource("Icon") as Style };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = "Customize Theme", FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        root.Children.Add(title);

        var foot = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(foot, Dock.Bottom);
        var done = new Button { Content = "Done", Padding = new Thickness(16, 6, 16, 6), FontWeight = FontWeights.SemiBold };
        done.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        done.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        done.Click += (_, _) => Close();
        DockPanel.SetDock(done, Dock.Right);
        foot.Children.Add(done);
        var upload = new Button { Content = "Upload image for panel…", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        upload.Click += (_, _) =>
        {
            string? path = CustomTheme.PickImageFile(this);
            if (path == null) return;
            string spec = CustomTheme.ImportImage(path);
            st.Surfaces[selectedRegion] = spec; CustomTheme.Save();
            NatureScenes.ClearCache(); ThemeManager.Apply("Custom"); RebuildRegions(); RebuildGallery();
        };
        foot.Children.Add(upload);
        root.Children.Add(foot);

        var chromeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 8, 12, 4) };
        DockPanel.SetDock(chromeRow, Dock.Top);
        chromeRow.Children.Add(new TextBlock { Text = "Controls", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        foreach (var k in CustomTheme.ChromeKinds) chromeBox.Items.Add(k);
        chromeBox.SelectedItem = CustomTheme.ChromeKind;
        chromeBox.SelectionChanged += (_, _) =>
        {
            if (chromeBox.SelectedItem is string k) { CustomTheme.ChromeKind = k; ThemeManager.Apply("Custom"); }
        };
        chromeRow.Children.Add(chromeBox);
        chromeRow.Children.Add(new TextBlock { Text = "Accent", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) });
        accentBox.Text = st.Accent;
        accentBox.LostKeyboardFocus += (_, _) =>
        {
            try
            {
                _ = (Color)ColorConverter.ConvertFromString(accentBox.Text);
                st.Accent = accentBox.Text; CustomTheme.Save(); ThemeManager.Apply("Custom");
            }
            catch { accentBox.Text = st.Accent; }
        };
        chromeRow.Children.Add(accentBox);
        chromeRow.Children.Add(new TextBlock { Text = "Darken", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        chromeRow.Children.Add(dimSlider);
        root.Children.Add(chromeRow);

        var hint = new TextBlock
        {
            Text = "Pick a panel, then a built-in photo — or upload your own. Control chrome can be Glass, Stone, Metals, Nature, or Classic.",
            Margin = new Thickness(12, 0, 12, 6), Opacity = 0.75, TextWrapping = TextWrapping.Wrap,
        };
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(hint);

        // body fills remaining space (must be last undocked child)
        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(body);

        var left = new Border { Margin = new Thickness(0, 0, 8, 0) };
        left.SetResourceReference(Border.BackgroundProperty, "B.Input.Bg");
        left.Child = new ScrollViewer { Content = regionList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(left, 0); body.Children.Add(left);

        galleryScroll.Content = gallery;
        galleryScroll.SizeChanged += (_, _) => FitGalleryWidth();
        Grid.SetColumn(galleryScroll, 1); body.Children.Add(galleryScroll);

        RebuildRegions(); RebuildGallery();
        Loaded += (_, _) => FitGalleryWidth();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
    }

    void FitGalleryWidth()
    {
        double w = galleryScroll.ViewportWidth > 8 ? galleryScroll.ViewportWidth : galleryScroll.ActualWidth;
        if (w > 8) gallery.Width = Math.Max(140, w - 8);
    }

    void RebuildRegions()
    {
        regionList.Children.Clear();
        var st = CustomTheme.State;
        foreach (var (key, label) in CustomTheme.Regions)
        {
            string spec = st.Surfaces.GetValueOrDefault(key, "");
            var row = new Border
            {
                Margin = new Thickness(6, 3, 6, 3), Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.Hand,
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(selectedRegion == key ? 2 : 1),
            };
            row.SetResourceReference(Border.BorderBrushProperty, selectedRegion == key ? "B.Accent" : "B.Popup.Border");
            row.SetResourceReference(Border.BackgroundProperty, "B.Button.Bg");
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
            stack.Children.Add(new TextBlock { Text = Short(spec), FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Child = stack;
            row.MouseLeftButtonUp += (_, _) => { selectedRegion = key; RebuildRegions(); RebuildGallery(); };
            regionList.Children.Add(row);
        }
    }

    static string Short(string spec)
    {
        if (string.IsNullOrEmpty(spec)) return "(default)";
        if (spec.StartsWith("file:")) return "Uploaded image";
        if (spec.StartsWith("scene:")) return NatureScenes.Of(spec[6..])?.Title ?? spec[6..];
        if (spec.StartsWith("tex:") || spec.StartsWith("img:")) return NatureScenes.Of(spec[4..])?.Title ?? spec[4..];
        return NatureScenes.Of(spec)?.Title ?? spec;
    }

    void RebuildGallery()
    {
        gallery.Children.Clear();
        var st = CustomTheme.State;
        foreach (var item in NatureScenes.All)
        {
            string spec = item.Detail ? "tex:" + item.Id : "scene:" + item.Id;
            bool on = st.Surfaces.GetValueOrDefault(selectedRegion) == spec
                   || st.Surfaces.GetValueOrDefault(selectedRegion) == item.Id;
            var card = new Border
            {
                Width = 152, Margin = new Thickness(6), Cursor = Cursors.Hand, CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(on ? 2.5 : 1), ClipToBounds = true,
            };
            card.SetResourceReference(Border.BorderBrushProperty, on ? "B.Accent" : "B.Popup.Border");
            card.SetResourceReference(Border.BackgroundProperty, "B.Button.Bg");
            var stack = new StackPanel();
            stack.Children.Add(new Border
            {
                Height = 84,
                Background = new ImageBrush(NatureScenes.Bitmap(item.Id)) { Stretch = Stretch.UniformToFill },
                Child = new Border { Background = new SolidColorBrush(Color.FromArgb(st.Dim <= 0 ? (byte)168 : st.Dim, 6, 10, 8)) },
            });
            stack.Children.Add(new TextBlock { Text = item.Title, Margin = new Thickness(8, 6, 8, 0), FontWeight = FontWeights.SemiBold, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(new TextBlock { Text = item.Category, Margin = new Thickness(8, 0, 8, 8), FontSize = 11, Opacity = 0.65 });
            card.Child = stack;
            card.MouseLeftButtonUp += (_, _) =>
            {
                st.Surfaces[selectedRegion] = spec; CustomTheme.Save();
                NatureScenes.ClearCache(); ThemeManager.Apply("Custom");
                RebuildRegions(); RebuildGallery();
            };
            gallery.Children.Add(card);
        }
        FitGalleryWidth();
    }
}
