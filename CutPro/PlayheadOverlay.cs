using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CutPro;

/// <summary>Draws just the playhead and the razor cut guide, so playback doesn't re-render the whole timeline every frame.</summary>
public class PlayheadOverlay : FrameworkElement
{
    public TimelineView Tl = null!;
    public Editor Ed = null!;
    Brush red => ThemeManager.Brush("Playhead");
    Pen redPen => new(red, 1);
    static readonly Pen razorPen = new(Brushes.White, 2);
    static readonly Pen razorShadow = new(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 4);

    public PlayheadOverlay() { IsHitTestVisible = false; ClipToBounds = true; }

    protected override void OnRender(DrawingContext dc)
    {
        if (Tl == null || Ed == null) return;
        double H = ActualHeight, hw = TimelineView.HeaderW;
        // razor guide: a solid line through each clip that the click would cut, plus left/right second counters
        if (Tl.Razor && Tl.HoverT is double ht)
        {
            double x = Tl.T2X(ht);
            if (x >= hw)
            {
                foreach (int r in Tl.HoverRows)
                {
                    double y0 = Math.Max(TimelineView.RulerH, Tl.RowY(r) + 1), y1 = Tl.RowY(r) + TimelineView.RowHt(r) - 1;
                    if (y1 <= y0) continue;
                    dc.DrawLine(razorShadow, new Point(x, y0), new Point(x, y1));
                    dc.DrawLine(razorPen, new Point(x, y0), new Point(x, y1));
                }
                foreach (var (row, left, right) in Tl.HoverLens)
                {
                    double y0 = Math.Max(TimelineView.RulerH, Tl.RowY(row) + 1), mid = y0 + Math.Max(12, TimelineView.RowHt(row) * 0.35);
                    if (mid > H) continue;
                    DrawLen(dc, TimelineView.SecLabel(left), x - 6, mid, true);
                    DrawLen(dc, TimelineView.SecLabel(right), x + 6, mid, false);
                }
            }
        }
        double px = Tl.T2X(Ed.Time);
        if (px >= hw - 1)
        {
            dc.DrawLine(redPen, new Point(px, 0), new Point(px, H));
            var tri = new StreamGeometry();
            using (var g = tri.Open()) { g.BeginFigure(new Point(px - 6, 0), true, true); g.LineTo(new Point(px + 6, 0), true, false); g.LineTo(new Point(px, 10), true, false); }
            dc.DrawGeometry(red, null, tri);
        }
    }

    static void DrawLen(DrawingContext dc, string text, double x, double y, bool leftOf)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            11, Brushes.White, 1.0);
        double tx = leftOf ? x - ft.Width : x, ty = y - ft.Height / 2;
        var bg = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)); bg.Freeze();
        dc.DrawRoundedRectangle(bg, null, new Rect(tx - 3, ty - 1, ft.Width + 6, ft.Height + 2), 3, 3);
        dc.DrawText(ft, new Point(tx, ty));
    }
}
