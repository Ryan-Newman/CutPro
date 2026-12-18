using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CutPro;

/// <summary>Startup: today's verse large over the program monitor, then moves into the status-bar strip.</summary>
public partial class MainWindow
{
    const int VerseHoldMs = 2000;
    const int VerseMoveMs = 520;
    const int VerseFadeMs = 140;

    FrameworkElement? verseIntroRoot;
    ScaleTransform? verseIntroScale;
    TranslateTransform? verseIntroShift;
    DispatcherTimer? verseIntroTimer;
    bool verseIntroDone;

    void InitVerseIntro()
    {
        if (AppSettings.ReadOnly) return;
        Loaded += (_, _) => Dispatcher.BeginInvoke(PlayVerseIntro, DispatcherPriority.Loaded);
    }

    void PlayVerseIntro()
    {
        if (verseIntroDone || !IsLoaded || AppSettings.ReadOnly) return;
        if (MonitorBox.ActualWidth < 8 || StatusVerseBtn.ActualWidth < 8) return;

        var v = Gospel.Daily();
        verseIntroDone = true;

        var refBlock = new TextBlock
        {
            Text = v.Ref,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("B.Accent2"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10),
        };
        var body = new TextBlock
        {
            Text = v.Text,
            FontSize = 28,
            FontStyle = FontStyles.Italic,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            LineHeight = 36,
            Foreground = (Brush)FindResource("B.Fg"),
            Opacity = 0.95,
        };

        verseIntroScale = new ScaleTransform(1, 1);
        verseIntroShift = new TranslateTransform();
        verseIntroRoot = new Border
        {
            Background = (Brush)FindResource("B.Popup.Bg"),
            BorderBrush = (Brush)FindResource("B.Popup.Border"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(28, 22, 28, 24),
            MaxWidth = Math.Min(680, MonitorBox.ActualWidth - 24),
            Child = new StackPanel { Children = { refBlock, body } },
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { verseIntroScale, verseIntroShift } },
            IsHitTestVisible = false,
        };

        VerseIntroLayer.Children.Clear();
        VerseIntroLayer.Children.Add(verseIntroRoot);
        VerseIntroLayer.Visibility = Visibility.Visible;
        StatusVerseBtn.Opacity = 0;

        verseIntroRoot.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = verseIntroRoot.DesiredSize;

        static Point CenterOf(FrameworkElement el, Visual layer)
        {
            var t = el.TransformToVisual(layer);
            return t.Transform(new Point(el.ActualWidth * 0.5, el.ActualHeight * 0.5));
        }
        var from = CenterOf(MonitorBox, VerseIntroLayer);
        var to = CenterOf(StatusVerseBtn, VerseIntroLayer);

        Canvas.SetLeft(verseIntroRoot, from.X - size.Width * 0.5);
        Canvas.SetTop(verseIntroRoot, from.Y - size.Height * 0.5);

        verseIntroRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(VerseFadeMs)));

        void Finish()
        {
            VerseIntroLayer.Children.Clear();
            VerseIntroLayer.Visibility = Visibility.Collapsed;
            verseIntroRoot = null;
            StatusVerseBtn.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(VerseFadeMs)));
        }

        void StartMove()
        {
            if (verseIntroRoot == null || verseIntroScale == null || verseIntroShift == null) return;

            double endScale = Math.Clamp(12.0 / 28.0, 0.35, 0.55);
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var dur = TimeSpan.FromMilliseconds(VerseMoveMs);

            var move = new DoubleAnimation(0, to.X - from.X, dur) { EasingFunction = ease };
            var moveY = new DoubleAnimation(0, to.Y - from.Y, dur) { EasingFunction = ease };
            var sx = new DoubleAnimation(1, endScale, dur) { EasingFunction = ease };
            var sy = new DoubleAnimation(1, endScale, dur) { EasingFunction = ease };

            sx.Completed += (_, _) => Finish();
            verseIntroShift.BeginAnimation(TranslateTransform.XProperty, move);
            verseIntroShift.BeginAnimation(TranslateTransform.YProperty, moveY);
            verseIntroScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
            verseIntroScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        verseIntroTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(VerseHoldMs) };
        verseIntroTimer.Tick += (_, _) =>
        {
            verseIntroTimer!.Stop();
            StartMove();
        };
        verseIntroTimer.Start();
    }
}