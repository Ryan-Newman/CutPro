using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace CutPro;

/// <summary>Lets the user assign Nature theme photographs to each panel (window, title, side bar, …).</summary>
public static class NatureBgUi
{
    public static void Show(Window owner)
    {
        if (ThemeManager.Current.Name != "Nature")
            ThemeManager.Apply("Nature");

        var w = new NatureBgWindow { Owner = owner.IsLoaded ? owner : null };
        if (w.Owner == null) w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        else w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        w.ShowDialog();
    }
}

sealed class NatureBgWindow : Window
{
    string selectedRegion = "Win";
    string? categoryFilter;
    readonly StackPanel regionList = new() { Margin = new Thickness(8) };
    readonly WrapPanel gallery = new() { Margin = new Thickness(4) };
    readonly ScrollViewer galleryScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Slider dimSlider;
    readonly TextBlock dimLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    readonly TextBlock hint = new() { Opacity = 0.75, Margin = new Thickness(12, 4, 12, 8), TextWrapping = TextWrapping.Wrap };

    public NatureBgWindow()
    {
        Title = "Nature backgrounds";
        Width = 960; Height = 640; MinWidth = 560; MinHeight = 400;
        WindowFit.Attach(this);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResizeWithGrip;
        SetResourceReference(BackgroundProperty, "B.Popup.Bg");
        SetResourceReference(ForegroundProperty, "B.Fg");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 36, GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false,
        });

        dimSlider = new Slider
        {
            Minimum = 80, Maximum = 220, Value = NatureScenes.DimAmount, Width = 180,
            IsSnapToTickEnabled = true, TickFrequency = 8, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Darker backgrounds make text easier to read",
        };
        dimSlider.ValueChanged += (_, _) =>
        {
            NatureScenes.SetDim((byte)dimSlider.Value);
            UpdateDimLabel();
            ThemeManager.Apply("Nature");
            RebuildRegions();
        };

        var root = new DockPanel();
        Content = root;

        // title bar
        var title = new DockPanel { Height = 36, LastChildFill = true };
        DockPanel.SetDock(title, Dock.Top);
        title.SetResourceReference(BackgroundProperty, "B.Surf.Title");
        var close = new Button { Content = "\uE8BB", Width = 40, Style = TryFindResource("Icon") as Style };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(new TextBlock
        {
            Text = "Nature backgrounds", FontWeight = FontWeights.SemiBold, FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
        });
        root.Children.Add(title);

        // footer
        var foot = new DockPanel { Margin = new Thickness(12), LastChildFill = false };
        DockPanel.SetDock(foot, Dock.Bottom);
        var reset = new Button { Content = "Reset defaults", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        reset.Click += (_, _) =>
        {
            NatureScenes.ResetDefaults();
            dimSlider.Value = NatureScenes.DimAmount;
            ThemeManager.Apply("Nature");
            RebuildRegions();
            RebuildGallery();
        };
        var done = new Button { Content = "Done", Padding = new Thickness(16, 6, 16, 6), FontWeight = FontWeights.SemiBold };
        done.SetResourceReference(BackgroundProperty, "B.Accent");
        done.SetResourceReference(ForegroundProperty, "B.Accent.Fg");
        done.Click += (_, _) => Close();
        DockPanel.SetDock(done, Dock.Right);
        foot.Children.Add(done);
        foot.Children.Add(reset);
        UpdateDimLabel();
        var dimRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        dimRow.Children.Add(new TextBlock { Text = "Darken for text", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        dimRow.Children.Add(dimSlider);
        dimRow.Children.Add(dimLabel);
        foot.Children.Add(dimRow);
        root.Children.Add(foot);

        hint.Text = "Select a panel on the left, then click a photo to place it there. Landscapes work best; detail tiles are optional close-ups.";
        DockPanel.SetDock(hint, Dock.Bottom);
        root.Children.Add(hint);

        // body: regions | gallery
        var body = new Grid { Margin = new Thickness(8, 4, 8, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(body);

        var left = new Border { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(0, 4, 0, 4) };
        left.SetResourceReference(Border.BackgroundProperty, "B.Input.Bg");
        left.Child = new ScrollViewer { Content = regionList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(left, 0);
        body.Children.Add(left);

        var right = new DockPanel();
        Grid.SetColumn(right, 1);
        body.Children.Add(right);

        var filters = new WrapPanel { Margin = new Thickness(4, 0, 4, 8) };
        DockPanel.SetDock(filters, Dock.Top);
        void AddFilter(string? cat, string label)
        {
            var b = new ToggleButton
            {
                Content = label, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 4, 10, 4),
                IsChecked = categoryFilter == cat,
            };
            b.Click += (_, _) =>
            {
                categoryFilter = cat;
                foreach (ToggleButton t in filters.Children) t.IsChecked = ReferenceEquals(t, b);
                RebuildGallery();
            };
            filters.Children.Add(b);
        }
        AddFilter(null, "All");
        foreach (var c in NatureScenes.Categories) AddFilter(c, c);
        right.Children.Add(filters);

        galleryScroll.Content = gallery;
        right.Children.Add(galleryScroll);

        RebuildRegions();
        RebuildGallery();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
    }

    void UpdateDimLabel() => dimLabel.Text = $"{NatureScenes.DimAmount}";

    void RebuildRegions()
    {
        regionList.Children.Clear();
        regionList.Children.Add(new TextBlock
        {
            Text = "Panels", FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 4, 8, 8), Opacity = 0.85,
        });
        foreach (var (key, label) in NatureScenes.Regions)
        {
            string id = NatureScenes.IdFor(key);
            var item = NatureScenes.Of(id);
            var row = new Border
            {
                Margin = new Thickness(6, 3, 6, 3), Padding = new Thickness(6), Cursor = Cursors.Hand,
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(selectedRegion == key ? 2 : 1),
                Tag = key,
            };
            row.SetResourceReference(Border.BorderBrushProperty, selectedRegion == key ? "B.Accent" : "B.Popup.Border");
            row.SetResourceReference(Border.BackgroundProperty, "B.Button.Bg");

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var thumb = new Border
            {
                Width = 52, Height = 36, CornerRadius = new CornerRadius(4), ClipToBounds = true,
                Background = new ImageBrush(NatureScenes.Bitmap(id)) { Stretch = Stretch.UniformToFill },
            };
            Grid.SetColumn(thumb, 0);
            g.Children.Add(thumb);
            var text = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, FontSize = 12 });
            text.Children.Add(new TextBlock { Text = item?.Title ?? id, FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            row.Child = g;
            row.MouseLeftButtonUp += (_, _) => { selectedRegion = key; RebuildRegions(); RebuildGallery(); };
            regionList.Children.Add(row);
        }
    }

    void RebuildGallery()
    {
        gallery.Children.Clear();
        foreach (var item in NatureScenes.All)
        {
            if (categoryFilter != null && item.Category != categoryFilter) continue;
            bool on = NatureScenes.IdFor(selectedRegion) == item.Id;
            var card = new Border
            {
                Width = 168, Margin = new Thickness(6), Cursor = Cursors.Hand, CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(on ? 2.5 : 1), ClipToBounds = true, Tag = item.Id,
            };
            card.SetResourceReference(Border.BorderBrushProperty, on ? "B.Accent" : "B.Popup.Border");
            card.SetResourceReference(Border.BackgroundProperty, "B.Button.Bg");

            var stack = new StackPanel();
            stack.Children.Add(new Border
            {
                Height = 94,
                Background = new ImageBrush(NatureScenes.Bitmap(item.Id)) { Stretch = Stretch.UniformToFill },
                Child = new Border { Background = new SolidColorBrush(Color.FromArgb(NatureScenes.DimAmount, 6, 10, 8)) },
            });
            stack.Children.Add(new TextBlock
            {
                Text = item.Title, Margin = new Thickness(8, 6, 8, 0), FontWeight = FontWeights.SemiBold, FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(new TextBlock
            {
                Text = item.Category + (item.Detail ? " · detail" : ""), Margin = new Thickness(8, 0, 8, 8),
                FontSize = 11, Opacity = 0.65,
            });
            card.Child = stack;
            card.MouseLeftButtonUp += (_, _) =>
            {
                NatureScenes.Set(selectedRegion, item.Id);
                ThemeManager.Apply("Nature");
                RebuildRegions();
                RebuildGallery();
            };
            gallery.Children.Add(card);
        }
    }
}
