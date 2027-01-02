using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Avalonia timeline drawn in <see cref="Render"/>. Replaces the WPF <c>OnRender</c> path for the desktop shell.</summary>
sealed class TimelineControl : Control
{
    readonly EditSession session;
    readonly UiKit ui;
    readonly bool slim;
    double pxPerSec = 18;
    string? dragId;
    DragKind drag;
    double dragOrigin;
    double clipOrigin;
    bool gesture;

    enum DragKind { None, Seek, Move, TrimIn, TrimOut }

    public TimelineControl(EditSession session, UiKit ui, bool slim)
    {
        this.session = session;
        this.ui = ui;
        this.slim = slim;
        Focusable = true;
        ClipToBounds = true;
        MinHeight = slim ? 36 : 160;
        session.Changed += InvalidateVisual;
        session.PlayheadMoved += InvalidateVisual;
        PointerPressed += OnPress;
        PointerMoved += OnMove;
        PointerReleased += OnRelease;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnEffectDrag);
        AddHandler(DragDrop.DropEvent, OnEffectDrop);
    }

    void OnEffectDrag(object? sender, DragEventArgs e)
    {
        if (EffectIdOf(e) == null) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    void OnEffectDrop(object? sender, DragEventArgs e)
    {
        string? id = EffectIdOf(e);
        if (id == null) return;
        var p = e.GetPosition(this);
        double header = slim ? 0 : 72;
        double t = Math.Max(0, (p.X - header) / pxPerSec);
        var hit = Hit(p);
        session.ApplyEffect(id, hit?.Id, t);
        e.Handled = true;
    }

    static string? EffectIdOf(DragEventArgs e)
    {
        string? text = e.DataTransfer?.TryGetText();
        if (text != null && text.StartsWith(EffectsGalleryView.DragPrefix, StringComparison.Ordinal))
            return text[EffectsGalleryView.DragPrefix.Length..];
        return null;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(ui.B(ui.Mode == DesktopThemeMode.Dark ? "#080808" : ui.P.Surface), bounds);
        double header = slim ? 0 : 72;
        double ruler = slim ? 0 : 22;
        double top = ruler;
        int tracks = slim ? 1 : 2;
        double rowH = slim ? Math.Max(22, bounds.Height - 4) : Math.Max(28, (bounds.Height - ruler) / tracks);

        if (!slim)
        {
            context.FillRectangle(ui.Raised, new Rect(0, 0, bounds.Width, ruler));
            for (double t = 0; t <= Math.Max(session.End, 1); t += 5)
            {
                double x = header + t * pxPerSec;
                context.DrawLine(new Pen(ui.Border, 1), new Point(x, 0), new Point(x, ruler));
                var label = new FormattedText(Timecode(t), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(ui.MonoFont), 10, ui.Text2);
                context.DrawText(label, new Point(x + 3, 3));
            }
            DrawHeader(context, 0, top, rowH, "V1");
            DrawHeader(context, 1, top + rowH, rowH, "A1");
        }

        foreach (var clip in session.Clips)
        {
            if (slim && clip.Track != 0) continue;
            var rect = ClipRect(clip, header, top, rowH);
            bool sel = clip.Id == session.SelectedId;
            var fill = clip.Track == 0 ? ui.B("#3D5A8A") : ui.B("#2F6B4F");
            context.FillRectangle(fill, rect, 3);
            if (sel)
                context.DrawRectangle(new Pen(ui.Gold, 2), rect, 3);
            var name = new FormattedText(clip.Name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(ui.UiFont), slim ? 10 : 11, Brushes.White);
            context.DrawText(name, new Point(rect.X + 6, rect.Y + 4));
        }

        double px = header + session.Time * pxPerSec;
        context.DrawLine(new Pen(ui.Gold, 1.5), new Point(px, 0), new Point(px, bounds.Height));
    }

    void DrawHeader(DrawingContext context, int track, double y, double h, string label)
    {
        context.FillRectangle(ui.Chrome, new Rect(0, y, 72, h));
        var text = new FormattedText(label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(ui.UiFont), 12, ui.Text);
        context.DrawText(text, new Point(10, y + 8));
    }

    Rect ClipRect(EditClip clip, double header, double top, double rowH)
    {
        int row = slim ? 0 : clip.Track;
        double x = header + clip.Start * pxPerSec;
        double y = top + row * rowH + 3;
        return new Rect(x, y, Math.Max(4, clip.Dur * pxPerSec), Math.Max(8, rowH - 6));
    }

    void OnPress(object? sender, PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this);
        double header = slim ? 0 : 72;
        double t = Math.Max(0, (p.X - header) / pxPerSec);
        var hit = Hit(p);
        if (hit == null)
        {
            drag = DragKind.Seek;
            session.Seek(t);
            e.Pointer.Capture(this);
            return;
        }
        session.Select(hit.Id);
        var rect = ClipRect(hit, header, slim ? 0 : 22, RowH());
        dragId = hit.Id;
        dragOrigin = t;
        clipOrigin = hit.Start;
        if (p.X - rect.X < 7) drag = DragKind.TrimIn;
        else if (rect.Right - p.X < 7) drag = DragKind.TrimOut;
        else drag = DragKind.Move;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    void OnMove(object? sender, PointerEventArgs e)
    {
        if (drag == DragKind.None) return;
        var p = e.GetPosition(this);
        double header = slim ? 0 : 72;
        double t = Math.Max(0, (p.X - header) / pxPerSec);
        if (drag != DragKind.Seek && dragId != null && !gesture)
        {
            session.BeginGesture();
            gesture = true;
        }
        if (drag == DragKind.Seek) session.Seek(t);
        else if (dragId != null && drag == DragKind.Move) session.Move(dragId, clipOrigin + (t - dragOrigin), record: false);
        else if (dragId != null && drag == DragKind.TrimOut) session.TrimOut(dragId, t, ripple: false, record: false);
        else if (dragId != null && drag == DragKind.TrimIn) session.TrimIn(dragId, t, ripple: false, record: false);
    }

    void OnRelease(object? sender, PointerReleasedEventArgs e)
    {
        drag = DragKind.None;
        dragId = null;
        gesture = false;
        e.Pointer.Capture(null);
    }

    EditClip? Hit(Point p)
    {
        double header = slim ? 0 : 72;
        double top = slim ? 0 : 22;
        double rowH = RowH();
        foreach (var clip in session.Clips.AsEnumerable().Reverse())
        {
            if (slim && clip.Track != 0) continue;
            if (ClipRect(clip, header, top, rowH).Contains(p)) return clip;
        }
        return null;
    }

    double RowH()
    {
        if (slim) return Math.Max(22, Bounds.Height - 4);
        return Math.Max(28, (Bounds.Height - 22) / 2);
    }

    static string Timecode(double t)
    {
        int s = Math.Max(0, (int)t);
        return $"{s / 60:00}:{s % 60:00}";
    }
}
