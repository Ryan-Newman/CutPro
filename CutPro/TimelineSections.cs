using System.Windows;
using System.Windows.Media;

namespace CutPro;

/// <summary>Coloured section bands behind clips on the timeline (partial TimelineView).</summary>
public partial class TimelineView
{
    void DrawSections(DrawingContext dc)
    {
        var list = SeqSections.Normalized(Ed.Sections, Ed.End);
        if (list.Count == 0) return;
        double W = ActualWidth, H = ActualHeight;
        double y0 = RulerH, h = Math.Max(0, H - RulerH);
        foreach (var s in list)
        {
            double x1 = T2X(s.Start), x2 = T2X(s.End);
            if (x2 < HeaderW || x1 > W) continue;
            var rect = new Rect(Math.Max(HeaderW, x1), y0, Math.Max(2, x2 - x1), h);
            dc.DrawRectangle(SeqSections.Fill(s.Kind), null, rect);
            if (rect.Width > 44)
            {
                string label = s.DisplayLabel;
                var ft = Txt(label, 10, white, true, rect.Width - 8);
                dc.DrawText(Txt(label, 10, Brushes.Black, true, rect.Width - 8), new Point(rect.Left + 5, rect.Top + 4));
                dc.DrawText(ft, new Point(rect.Left + 4, rect.Top + 3));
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
}