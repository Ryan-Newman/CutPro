using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace CutPro;

/// <summary>
/// First-run spotlight tour (Atlassian Spotlight / coach-mark style): short steps, cutout focus,
/// compact card with progress, optional “Don’t show again”. Honours <see cref="AppSettings.TutorialDone"/>.
/// </summary>
public static class Tutorial
{
    public static void MaybeStart(MainWindow win)
    {
        if (AppSettings.Current.TutorialDone || AppSettings.ReadOnly) return;
        win.Dispatcher.BeginInvoke(() => Show(win), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public static void Show(MainWindow win, bool force = false)
    {
        if (!force && AppSettings.Current.TutorialDone) return;
        new TutorialHost(win).Start();
    }

    /// <summary>Tutorial step titles (tests).</summary>
    internal static IReadOnlyList<string> StepTitles => TutorialHost.StepTitles;
}

sealed class TutorialHost
{
    readonly MainWindow win;
    readonly Canvas stage;
    readonly ShapePath dimPath = new() { IsHitTestVisible = true };
    readonly Border glow = new() { IsHitTestVisible = false, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2) };
    readonly Border card;
    readonly TextBlock stepLabel, title, body;
    readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
    readonly Button nextBtn, backBtn;
    readonly TranslateTransform cardShift = new();
    int step;
    Rect hole;
    bool dismissForever;

    // Short spotlight tour; last step points at the activity-bar Support/Donate control.
    static readonly (string Title, string Body, Func<MainWindow, FrameworkElement?>? Target)[] Steps =
    {
        ("Meet your desk",
         "Import, preview, cut, and export — all on one screen. This takes under a minute.",
         null),
        ("Bring in your media",
         "Import with Ctrl+I. Clips land here; drag them onto the timeline below.",
         w => w.SideCard),
        ("Watch and cut",
         "Space plays. J / K / L shuttle. Select (V) and Razor (C) live on the timeline.",
         w => w.EditorCard),
        ("Shape the cut",
         "Edit on the timeline. Click the Properties chip for a quick edit of the selected clip.",
         w => w.PanelCard),
        ("Make it yours",
         "Theme menu (top right) restyles the desk. Library previews effects on your selected clip. Help → Tutorial reopens this anytime.",
         w => w.StatusCard),
        ("Support / Donate",
         "Optional support lives on the left icon bar (black & gold, above Settings). First click shows a short prayer prompt; Continue or a later click opens Stripe. V-Edit stays free — support does not unlock features.",
         w => w.ActSupportDonate),
    };

    /// <summary>Tutorial step titles (tests / docs).</summary>
    internal static IReadOnlyList<string> StepTitles => Steps.Select(s => s.Title).ToList();

    public TutorialHost(MainWindow win)
    {
        this.win = win;
        stage = new Canvas { Background = Brushes.Transparent, ClipToBounds = true };
        Panel.SetZIndex(stage, 20000);
        if (win.Content is Grid root) { Grid.SetRowSpan(stage, 99); Grid.SetColumnSpan(stage, 99); root.Children.Add(stage); }
        else if (win.Content is Panel p) p.Children.Add(stage);

        dimPath.Fill = new SolidColorBrush(Color.FromArgb(152, 8, 10, 14));
        glow.BorderBrush = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
        glow.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.White, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.55,
        };
        stage.Children.Add(dimPath);
        stage.Children.Add(glow);

        card = new Border
        {
            Width = 340, Padding = new Thickness(20, 18, 20, 16), CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1), SnapsToDevicePixels = true,
            RenderTransform = cardShift,
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.38 };

        stepLabel = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 0, 0, 6) };
        title = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        body = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 18, FontSize = 13, Opacity = 0.88, Margin = new Thickness(0, 0, 0, 4) };

        nextBtn = new Button
        {
            Content = "Next", Padding = new Thickness(18, 8, 18, 8), FontWeight = FontWeights.SemiBold,
            MinWidth = 84, Cursor = Cursors.Hand,
        };
        nextBtn.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        nextBtn.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        nextBtn.Click += (_, _) => Advance();

        backBtn = new Button
        {
            Content = "Back", Padding = new Thickness(12, 8, 12, 8), MinWidth = 64, Opacity = 0.85,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
        };
        backBtn.Click += (_, _) => { if (step > 0) { step--; Paint(animate: true); } };

        var skipLink = new Button
        {
            Content = "Skip", Padding = new Thickness(8, 8, 8, 8), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Opacity = 0.55, Cursor = Cursors.Hand, FontSize = 12,
        };
        skipLink.Click += (_, _) => Finish(dismissForever);

        var neverLink = new Button
        {
            Content = "Don’t show again", Padding = new Thickness(0, 0, 0, 0), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Opacity = 0.5, Cursor = Cursors.Hand, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
        };
        neverLink.Click += (_, _) => Finish(true);

        var nav = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(nextBtn, Dock.Right);
        DockPanel.SetDock(skipLink, Dock.Left);
        nav.Children.Add(skipLink);
        nav.Children.Add(nextBtn);
        nav.Children.Add(backBtn);

        var stack = new StackPanel();
        stack.Children.Add(stepLabel);
        stack.Children.Add(dots);
        stack.Children.Add(title);
        stack.Children.Add(body);
        stack.Children.Add(nav);
        stack.Children.Add(neverLink);
        card.Child = stack;
        stage.Children.Add(card);

        BuildDots();
        stage.Focusable = true;
        stage.PreviewKeyDown += Stage_KeyDown;
        stage.SizeChanged += (_, _) => Paint(animate: false);
        win.SizeChanged += OnWinSized;
        win.LocationChanged += OnWinSized;

        stage.Opacity = 0;
        stage.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        stage.Loaded += (_, _) => { stage.Focus(); Paint(animate: false); };
        if (stage.IsLoaded) { stage.Focus(); Paint(animate: false); }
    }

    public void Start() { }

    void OnWinSized(object? s, EventArgs e) => Paint(animate: false);

    void BuildDots()
    {
        dots.Children.Clear();
        for (int i = 0; i < Steps.Length; i++)
        {
            var d = new Ellipse
            {
                Width = 7, Height = 7, Margin = new Thickness(3, 0, 3, 0),
                Fill = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            };
            dots.Children.Add(d);
        }
    }

    void Stage_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Finish(dismissForever); e.Handled = true; }
        else if (e.Key is Key.Right or Key.Enter or Key.Space) { Advance(); e.Handled = true; }
        else if (e.Key == Key.Left && step > 0) { step--; Paint(animate: true); e.Handled = true; }
    }

    void Paint(bool animate)
    {
        double sw = Math.Max(1, stage.ActualWidth), sh = Math.Max(1, stage.ActualHeight);
        var s = Steps[step];
        stepLabel.Text = $"{step + 1} of {Steps.Length}";
        title.Text = s.Title;
        body.Text = s.Body;
        bool last = step == Steps.Length - 1;
        nextBtn.Content = last ? "Done" : "Next";
        backBtn.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;

        for (int i = 0; i < dots.Children.Count; i++)
        {
            if (dots.Children[i] is Ellipse el)
                el.Fill = new SolidColorBrush(i == step ? Color.FromRgb(255, 255, 255) : Color.FromArgb(55, 255, 255, 255));
        }

        FrameworkElement? target = null;
        try { target = s.Target?.Invoke(win); } catch { }
        bool hasHole = target is { IsVisible: true, ActualWidth: > 24, ActualHeight: > 24 };
        if (hasHole)
        {
            try
            {
                hole = target!.TransformToVisual(stage).TransformBounds(new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                hole.Inflate(6, 6);
                hole = Rect.Intersect(hole, new Rect(8, 8, sw - 16, sh - 16));
                if (hole.IsEmpty) hasHole = false;
            }
            catch { hasHole = false; }
        }

        if (!hasHole)
            hole = new Rect(sw / 2 - 1, sh / 2 - 1, 2, 2); // degenerate: full dim

        // Spotlight cutout (dim everywhere except the hole)
        var full = new RectangleGeometry(new Rect(0, 0, sw, sh));
        Geometry cut = hasHole
            ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hole, 10, 10))
            : full;
        dimPath.Data = cut;
        Canvas.SetLeft(dimPath, 0); Canvas.SetTop(dimPath, 0);

        if (hasHole)
        {
            glow.Visibility = Visibility.Visible;
            glow.Width = hole.Width; glow.Height = hole.Height;
            Canvas.SetLeft(glow, hole.Left); Canvas.SetTop(glow, hole.Top);
        }
        else glow.Visibility = Visibility.Collapsed;

        PlaceCard(sw, sh, hasHole, animate);
    }

    void PlaceCard(double sw, double sh, bool hasHole, bool animate)
    {
        card.Measure(new Size(340, sh));
        double cw = 340, ch = Math.Max(160, card.DesiredSize.Height);
        double x, y;
        if (!hasHole)
        {
            x = (sw - cw) / 2; y = (sh - ch) / 2;
        }
        else
        {
            // Prefer below the hole; flip above if needed. Keep 16px margin.
            bool below = hole.Bottom + 16 + ch < sh - 16;
            x = Math.Clamp(hole.Left + hole.Width / 2 - cw / 2, 16, Math.Max(16, sw - cw - 16));
            y = below ? hole.Bottom + 14 : Math.Max(16, hole.Top - ch - 14);
            // If still overlaps badly (very tall hole), pin to opposite side of screen
            if (hole.Height > sh * 0.55)
            {
                y = hole.Top > sh * 0.4 ? 24 : sh - ch - 24;
                x = (sw - cw) / 2;
            }
        }

        if (animate)
        {
            var ax = new DoubleAnimation(x, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var ay = new DoubleAnimation(y, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            // Canvas position via Left/Top animations
            card.BeginAnimation(Canvas.LeftProperty, ax);
            card.BeginAnimation(Canvas.TopProperty, ay);
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(180)));
        }
        else
        {
            card.BeginAnimation(Canvas.LeftProperty, null);
            card.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetLeft(card, x); Canvas.SetTop(card, y);
            card.Opacity = 1;
        }
    }

    void Advance()
    {
        if (step >= Steps.Length - 1) { Finish(dismissForever); return; }
        step++;
        Paint(animate: true);
    }

    void Finish(bool saveSkip)
    {
        dismissForever = saveSkip || dismissForever;
        if (dismissForever)
        {
            AppSettings.Current.TutorialDone = true;
            AppSettings.Save();
        }
        win.SizeChanged -= OnWinSized;
        win.LocationChanged -= OnWinSized;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        fade.Completed += (_, _) =>
        {
            if (stage.Parent is Panel p) p.Children.Remove(stage);
        };
        stage.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
