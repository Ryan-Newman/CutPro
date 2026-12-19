using System.Windows;
using System.Windows.Media;

namespace CutPro;

/// <summary>Coloured section bands behind clips on the timeline (partial TimelineView).</summary>
public partial class TimelineView
{
    internal const double CollapsedSectionBandH = 22;

    void DrawSections(DrawingContext dc)
    {
        var list = SeqSections.Normalized(Ed.Sections, Ed.End);
        if (list.Count == 0) return;
        double W = ActualWidth;
        for (int r = 0; r < Tracks.Count; r++)
        {
            double y = RowY(r), rh = RowHt(r);
            if (y > ActualHeight || y + rh < RulerH) continue;
            bool video = Tracks.IsVideo(r);
            foreach (var s in list)
            {
                double x1 = T2X(s.Start), x2 = T2X(s.End);
                if (x2 < HeaderW || x1 > W) continue;
                if (s.Collapsed && r != Tracks.V1) continue;
                var rect = s.Collapsed
                    ? new Rect(Math.Max(HeaderW, x1), RulerH + 2, Math.Max(2, x2 - x1), CollapsedSectionBandH)
                    : new Rect(Math.Max(HeaderW, x1), y + 1, Math.Max(2, x2 - x1), rh - 2);
                byte alpha = (byte)(video ? 0x48 : 0x38);
                dc.DrawRectangle(SeqSections.Fill(s.Kind, alpha), null, rect);
                if (r == Tracks.V1 && rect.Width > 44)
                {
                    string label = (s.Collapsed ? "▸ " : "") + s.DisplayLabel;
                    dc.DrawText(Txt(label, 10, Brushes.Black, true, rect.Width - 8), new Point(rect.Left + 4, rect.Top + 3));
                    dc.DrawText(Txt(label, 10, white, true, rect.Width - 8), new Point(rect.Left + 5, rect.Top + 4));
                }
            }
        }
    }

    /// <summary>Frosted strip over clips when a container is collapsed.</summary>
    void DrawCollapsedSectionOverlays(DrawingContext dc)
    {
        foreach (var s in SeqSections.Normalized(Ed.Sections, Ed.End).Where(x => x.Collapsed))
        {
            double x1 = T2X(s.Start), x2 = T2X(s.End);
            if (x2 < HeaderW) continue;
            for (int r = 0; r < Tracks.Count; r++)
            {
                if (r == Tracks.V1) continue;
                double y = RowY(r), rh = RowHt(r);
                dc.DrawRectangle(SeqSections.Fill(s.Kind, 0x88), null,
                    new Rect(Math.Max(HeaderW, x1), y + 1, Math.Max(2, x2 - x1), rh - 2));
            }
        }
    }

    void DrawSectionRuler(DrawingContext dc)
    {
        foreach (var s in SeqSections.Normalized(Ed.Sections, Ed.End))
        {
            double x1 = T2X(s.Start), x2 = T2X(s.End);
            if (x2 < HeaderW || x1 > ActualWidth) continue;
            var br = new SolidColorBrush(SeqSections.Rgb(s.Kind)); br.Freeze();
            dc.DrawRectangle(br, null, new Rect(Math.Max(HeaderW, x1), RulerH - 3, Math.Max(2, x2 - x1), 3));
        }
    }

    /// <summary>The section whose band contains this timeline point (ruler or track area).</summary>
    internal SeqSection? SectionAt(Point p)
    {
        if (p.Y < RulerH || p.X < HeaderW) return null;
        double t = X2T(p.X);
        return SeqSections.Normalized(Ed.Sections, Ed.End).FirstOrDefault(s => t >= s.Start - Eps && t <= s.End + Eps);
    }

    static double Eps => 1.0 / TimeUtil.Fps / 4;
}