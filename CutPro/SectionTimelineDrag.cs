using System.Windows;
using System.Windows.Input;

namespace CutPro;

/// <summary>Drag section container edges and bodies on the timeline (partial TimelineView).</summary>
public partial class TimelineView
{
    const double SectionEdgePx = 8;

    SeqSection? secDrag;
    int secEdge;   // -1 left, 0 body, 1 right
    double secMouseT0;
    List<SeqSection> secSnapshot = new();

    (SeqSection s, int edge)? SectionPick(Point p)
    {
        if (p.X < HeaderW || p.Y < RulerH || tool != TrimTool.Select || Ed.Sections.Count == 0) return null;
        int row = RowAt(p.Y);
        if (row < 0 || !Tracks.IsVideo(row)) return null;
        double t = X2T(p.X);
        var list = SeqSections.Normalized(Ed.Sections, Ed.End);
        foreach (var s in list)
        {
            if (t < s.Start - Eps || t > s.End + Eps) continue;
            double x1 = T2X(s.Start), x2 = T2X(s.End);
            if (p.X - x1 <= SectionEdgePx) return (s, -1);
            if (x2 - p.X <= SectionEdgePx) return (s, 1);
            if (row == Tracks.V1) return (s, 0);
        }
        return null;
    }

    bool BeginSectionDrag(Point p)
    {
        if (SectionPick(p) is not { } pick) return false;
        secDrag = pick.s;
        secEdge = pick.edge;
        secMouseT0 = X2T(p.X);
        secSnapshot = Ed.Sections.Select(s => s.Clone()).ToList();
        mode = pick.edge switch { < 0 => Mode.SectionL, > 0 => Mode.SectionR, _ => Mode.SectionMove };
        x0 = p.X;
        Ed.SectionBegin();
        CaptureMouse();
        return true;
    }

    void ApplySectionWorking(List<SeqSection> working)
    {
        Ed.Sections.Clear();
        Ed.Sections.AddRange(working);
        Ed.RaiseSections();
        InvalidateVisual();
    }

    void SectionDragTo(Point p)
    {
        if (secDrag == null) return;
        double t = Snap(X2T(p.X), null, 0);
        snapAt = null;
        var working = secSnapshot.Select(s => s.Clone()).ToList();
        if (mode == Mode.SectionMove)
        {
            double dt = t - secMouseT0;
            if (!SeqSections.TryMoveSection(working, secDrag.Id, dt, Ed.End)) return;
        }
        else if (mode == Mode.SectionL)
        {
            if (!SeqSections.TryResizeBoundary(working, secDrag.Id, true, t, Ed.End)) return;
        }
        else if (!SeqSections.TryResizeBoundary(working, secDrag.Id, false, t, Ed.End)) return;
        ApplySectionWorking(working);
    }

    void EndSectionDrag()
    {
        if (secDrag == null) return;
        Ed.SectionEnd("Adjust container");
        secDrag = null;
        secSnapshot.Clear();
    }

    Cursor? SectionCursor(Point p)
    {
        if (SectionPick(p) is not { } pick) return null;
        return pick.edge == 0 ? Cursors.SizeAll : Cursors.SizeWE;
    }
}