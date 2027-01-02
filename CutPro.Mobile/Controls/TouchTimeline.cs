using CutPro;

namespace CutPro.Mobile;

/// <summary>Touch timeline: pinch zoom, drag-to-trim handles, magnetic snapping, long-press reorder.</summary>
public sealed class TouchTimeline : Grid
{
    public event Action? Edited;
    public event Action<double>? Seeked;
    public event Action<string>? Selected;

    MobileProject? project;
    AppViewModel? vm;
    double pps = 28;
    double zoom = 1;
    readonly ScrollView scroller = new() { Orientation = ScrollOrientation.Horizontal };
    readonly AbsoluteLayout canvas = new();
    readonly BoxView playhead = new() { WidthRequest = 2 };
    string? dragClip;
    bool trimmingIn, trimmingOut, reordering;
    double dragStartX, dragOrig;

    public TouchTimeline()
    {
        scroller.Content = canvas;
        Children.Add(scroller);
        playhead.Color = ThemeService.C(ThemeService.Pal.GoldText);
        Children.Add(playhead);
        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += OnPinch;
        GestureRecognizers.Add(pinch);
        HeightRequest = 120;
    }

    public void Bind(AppViewModel model)
    {
        vm = model;
        project = model.Project;
        Rebuild();
    }

    void Rebuild()
    {
        if (project == null) return;
        var pal = ThemeService.Pal;
        playhead.Color = ThemeService.C(pal.GoldText);
        canvas.Children.Clear();
        double x = 8;
        double h = DesignTokens.TrackHeight(ThemeService.Store.Layout);
        int i = 0;
        foreach (var clip in project.Clips)
        {
            double w = Math.Max(44, clip.Duration * pps * zoom);
            bool sel = clip.Id == vm?.SelectedClipId;
            var body = new Border
            {
                WidthRequest = w,
                HeightRequest = h,
                BackgroundColor = ThemeService.C(pal.Raised),
                Stroke = ThemeService.C(sel ? pal.Gold : pal.Border),
                StrokeThickness = sel ? 2 : 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusClip(ThemeService.Store.Layout) },
                Content = FilmContent(project, clip, w, h),
            };
            SemanticProperties.SetDescription(body, $"Clip {i + 1} of {project.Clips.Count}, {clip.Duration:0.0} seconds{(sel ? ", selected" : "")}");
            var id = clip.Id;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => UiGuard.Run(() => Selected?.Invoke(id));
            body.GestureRecognizers.Add(tap);

            var pan = new PanGestureRecognizer();
            pan.PanUpdated += (s, e) => UiGuard.Run(() => OnClipPan(id, e));
            body.GestureRecognizers.Add(pan);

            var hold = new PointerGestureRecognizer();
            body.GestureRecognizers.Add(hold);

            AbsoluteLayout.SetLayoutBounds(body, new Rect(x, 28, w, h));
            canvas.Children.Add(body);

            if (sel)
            {
                var left = Handle(pal);
                var right = Handle(pal);
                AbsoluteLayout.SetLayoutBounds(left, new Rect(x - 6, 26, 12, h + 4));
                AbsoluteLayout.SetLayoutBounds(right, new Rect(x + w - 6, 26, 12, h + 4));
                var panL = new PanGestureRecognizer();
                panL.PanUpdated += (_, e) => UiGuard.Run(() => OnTrim(id, true, e));
                left.GestureRecognizers.Add(panL);
                var panR = new PanGestureRecognizer();
                panR.PanUpdated += (_, e) => UiGuard.Run(() => OnTrim(id, false, e));
                right.GestureRecognizers.Add(panR);
                SemanticProperties.SetDescription(left, "Trim start");
                SemanticProperties.SetDescription(right, "Trim end");
                canvas.Children.Add(left);
                canvas.Children.Add(right);
            }
            x += w + 4;
            i++;
        }

        // caption track
        double cx = 8;
        foreach (var cap in project.Captions)
        {
            double w = Math.Max(24, (cap.End - cap.Start) * pps * zoom);
            var chip = new Border
            {
                BackgroundColor = ThemeService.C(pal.Raised),
                Stroke = ThemeService.C(pal.Gold),
                StrokeThickness = 1,
                Content = new Label { Text = cap.Text, FontSize = 10, TextColor = ThemeService.C(pal.Text), Margin = 3, LineBreakMode = LineBreakMode.TailTruncation },
            };
            AbsoluteLayout.SetLayoutBounds(chip, new Rect(8 + cap.Start * pps * zoom, 28 + h + 6, w, 22));
            canvas.Children.Add(chip);
            cx += w;
        }

        canvas.WidthRequest = Math.Max(320, x + 40);
        canvas.HeightRequest = 28 + h + 40;
        double px = 8 + (vm?.Time ?? 0) * pps * zoom;
        playhead.TranslationX = px - scroller.ScrollX;
        playhead.HeightRequest = canvas.HeightRequest;
        playhead.HorizontalOptions = LayoutOptions.Start;
        playhead.VerticalOptions = LayoutOptions.Fill;
    }

    static BoxView Handle(Palette pal) => new()
    {
        Color = ThemeService.C(pal.Gold),
        WidthRequest = 12,
        CornerRadius = 3,
    };

    void OnPinch(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Running)
        {
            zoom = Math.Clamp(zoom * e.Scale, 0.4, 6);
            Rebuild();
        }
    }

    void OnClipPan(string id, PanUpdatedEventArgs e)
    {
        if (project == null || vm == null) return;
        if (e.StatusType == GestureStatus.Started)
        {
            dragClip = id;
            dragStartX = e.TotalX;
            reordering = false;
        }
        else if (e.StatusType == GestureStatus.Running && dragClip == id)
        {
            if (Math.Abs(e.TotalX) > 24) reordering = true;
        }
        else if (e.StatusType == GestureStatus.Completed && dragClip == id)
        {
            if (reordering)
            {
                int from = project.Clips.FindIndex(c => c.Id == id);
                int to = Math.Clamp(from + (e.TotalX > 0 ? 1 : -1), 0, project.Clips.Count - 1);
                vm.Edit(p => MobileTimeline.Reorder(p, id, to));
                Haptics.Play(HapticKind.Reorder);
                Edited?.Invoke();
            }
            dragClip = null;
        }
    }

    void OnTrim(string id, bool inn, PanUpdatedEventArgs e)
    {
        if (project == null || vm == null) return;
        var clip = project.Clips.FirstOrDefault(c => c.Id == id);
        if (clip == null) return;
        if (e.StatusType == GestureStatus.Started)
        {
            trimmingIn = inn; trimmingOut = !inn;
            dragOrig = inn ? clip.SourceIn : clip.SourceOut;
            Haptics.Play(HapticKind.TrimGrab);
            vm.History.Capture(project);
        }
        else if (e.StatusType == GestureStatus.Running)
        {
            double delta = e.TotalX / (pps * zoom);
            double a = clip.SourceIn, b = clip.SourceOut;
            if (inn) a = dragOrig + delta; else b = dragOrig + delta;
            var media = project.MediaOf(clip);
            double max = media?.Duration > 0 ? media.Duration : b;
            if (b > max + 0.001 || a < -0.001) Haptics.Play(HapticKind.TrimEnd);
            MobileTimeline.Trim(project, id, a, b);
            Rebuild();
        }
        else if (e.StatusType is GestureStatus.Completed or GestureStatus.Canceled)
        {
            double start = MobileTimeline.StartOf(project, id);
            var pts = MobileSnap.Points(project);
            var snap = MobileSnap.Snap(inn ? start : start + clip.Duration, pts);
            if (snap.snapped) Haptics.Play(HapticKind.Snap);
            Edited?.Invoke();
            trimmingIn = trimmingOut = false;
        }
    }

    static View FilmContent(MobileProject project, MobileClip clip, double width, double height)
    {
        var row = new HorizontalStackLayout { Spacing = 0 };
        int tiles = Math.Max(1, (int)(width / 28));
        var media = project.MediaOf(clip);
        for (int i = 0; i < tiles; i++)
        {
            var source = FrameLibrary.FilmFrame(project, i, tiles);
            if (source == null && media?.ThumbnailPath != null && File.Exists(media.ThumbnailPath))
                source = ImageSource.FromFile(media.ThumbnailPath);
            row.Add(new Image
            {
                Source = source,
                Aspect = Aspect.AspectFill,
                WidthRequest = 28,
                HeightRequest = height,
                BackgroundColor = ThemeService.C(ThemeService.Pal.Raised),
            });
        }
        return row;
    }

    public void SeekFromX(double x)
    {
        double t = Math.Max(0, (x + scroller.ScrollX - 8) / (pps * zoom));
        var pts = project == null ? new List<double>() : MobileSnap.Points(project);
        var snap = MobileSnap.Snap(t, pts);
        if (snap.snapped) Haptics.Play(HapticKind.Snap);
        Seeked?.Invoke(snap.time);
    }
}
