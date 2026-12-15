using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CutPro;

/// <summary>First-run coach-mark tour of the editor and themes. Honours <see cref="AppSettings.TutorialDone"/>.</summary>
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
}

sealed class TutorialHost
{
    readonly MainWindow win;
    readonly Grid overlay;
    readonly Border card;
    readonly TextBlock title, body;
    readonly CheckBox skipChk;
    readonly Button nextBtn;
    int step;

    static readonly (string Title, string Body, Func<MainWindow, FrameworkElement?>? Target)[] Steps =
    {
        ("Welcome to VEdiT",
         "A Premiere-style editor for gospel films, sermons, and Bible teaching. This short tour shows the desk — you can skip it anytime.",
         null),
        ("Project & media",
         "Import footage with File ▸ Import Media (Ctrl+I). Clips land in the Project panel on the left. Drag them onto the timeline below.",
         w => w.SideCard),
        ("Program monitor",
         "The centre monitor is your picture. Space plays and pauses. J / K / L shuttle. The Source tab (Effect Controls area) opens a clip for Insert / Overwrite.",
         w => w.EditorCard),
        ("Timeline",
         "Edit on the timeline: razor (C), select (V), ripple / roll tools in the Trim menu. Snap with S. Markers with M.",
         w => w.PanelCard),
        ("Themes & Nature photos",
         "View ▸ Color Theme picks Dark, Glass, Stone, Metals, or Nature. On Nature, View ▸ Nature Backgrounds… assigns beach, jungle, mountain photos to each panel.",
         w => w.StatusCard),
        ("Customize Theme",
         "View ▸ Customize Theme… mixes control chrome (Glass / Stone / Metals / Nature) with any panel photo — including images you upload.",
         null),
        ("Today's verse",
         "A daily Bible verse sits in the status bar (centre). Click it for the full text. Gospel graphics and Bible Page Turn live in Titles ▸ Graphics.",
         w => w.StatusCard),
        ("Library & export",
         "The Library (side bar) has cinematic transitions with sound. Right-click a pack to swap its sound effect. Export with Ctrl+E. Help opens the website, license, and privacy pages.",
         null),
        ("You're ready",
         "Check “Do not show again” if you do not want this tour next launch. You can reopen it anytime from Help ▸ Tutorial…",
         null),
    };

    public TutorialHost(MainWindow win)
    {
        this.win = win;
        overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)) };
        Panel.SetZIndex(overlay, 20000);
        if (win.Content is Grid root) { Grid.SetRowSpan(overlay, 99); Grid.SetColumnSpan(overlay, 99); root.Children.Add(overlay); }
        else if (win.Content is Panel p) p.Children.Add(overlay);

        card = new Border
        {
            Width = 420, MaxWidth = 480, Padding = new Thickness(20), CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.45 };

        title = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        body = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, Opacity = 0.92, Margin = new Thickness(0, 0, 0, 16) };
        skipChk = new CheckBox { Content = "Do not show again", Margin = new Thickness(0, 0, 0, 12) };

        var nav = new DockPanel();
        nextBtn = new Button { Content = "Next", Padding = new Thickness(16, 7, 16, 7), FontWeight = FontWeights.SemiBold, MinWidth = 88 };
        nextBtn.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        nextBtn.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        nextBtn.Click += (_, _) => Advance();
        DockPanel.SetDock(nextBtn, Dock.Right);
        var back = new Button { Content = "Back", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0), MinWidth = 72 };
        back.Click += (_, _) => { if (step > 0) { step--; Paint(); } };
        var skip = new Button { Content = "Skip tour", Padding = new Thickness(12, 7, 12, 7), Opacity = 0.85 };
        skip.Click += (_, _) => Finish(saveSkip: skipChk.IsChecked == true);
        DockPanel.SetDock(skip, Dock.Left);
        nav.Children.Add(skip);
        nav.Children.Add(nextBtn);
        nav.Children.Add(back);

        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(body);
        stack.Children.Add(skipChk);
        stack.Children.Add(nav);
        card.Child = stack;
        overlay.Children.Add(card);

        overlay.Opacity = 0;
        overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(280)));
        Paint();
    }

    public void Start() { }

    void Paint()
    {
        var s = Steps[step];
        title.Text = s.Title;
        body.Text = s.Body;
        bool last = step == Steps.Length - 1;
        skipChk.Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        nextBtn.Content = last ? "Finish" : "Next";

        foreach (var child in overlay.Children.OfType<Rectangle>().ToList()) overlay.Children.Remove(child);
        var target = s.Target?.Invoke(win);
        if (target is { IsVisible: true, ActualWidth: > 20, ActualHeight: > 20 })
        {
            try
            {
                var r = target.TransformToVisual(overlay).TransformBounds(new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                var ring = new Rectangle
                {
                    Width = r.Width + 8, Height = r.Height + 8,
                    Stroke = new SolidColorBrush(Color.FromRgb(168, 224, 108)), StrokeThickness = 2.5,
                    RadiusX = 10, RadiusY = 10, IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(r.Left - 4, r.Top - 4, 0, 0),
                };
                overlay.Children.Insert(0, ring);
                bool high = r.Top > overlay.ActualHeight * 0.45;
                card.VerticalAlignment = high ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                card.Margin = new Thickness(0, high ? 48 : 0, 0, high ? 0 : 48);
            }
            catch { card.VerticalAlignment = VerticalAlignment.Center; card.Margin = new Thickness(0); }
        }
        else { card.VerticalAlignment = VerticalAlignment.Center; card.Margin = new Thickness(0); }
    }

    void Advance()
    {
        if (step >= Steps.Length - 1) { Finish(saveSkip: skipChk.IsChecked == true); return; }
        step++;
        Paint();
    }

    void Finish(bool saveSkip)
    {
        if (saveSkip)
        {
            AppSettings.Current.TutorialDone = true;
            AppSettings.Save();
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
        fade.Completed += (_, _) =>
        {
            if (overlay.Parent is Panel p) p.Children.Remove(overlay);
        };
        overlay.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
