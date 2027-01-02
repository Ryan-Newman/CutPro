using CutPro;

namespace CutPro.Mobile;

/// <summary>Live preview: native AVPlayer / Android VideoView, with caption overlay from ViralCaptions.</summary>
public sealed partial class PreviewHost : Grid
{
    public event Action<double>? TimeChanged;
    readonly ContentView surface = new();
    readonly Image fallback = new() { Aspect = Aspect.AspectFill, IsVisible = false };
    readonly Label caption = new() { HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap };
    readonly Label title = new() { HorizontalTextAlignment = TextAlignment.Center, FontFamily = DesignTokens.WordmarkFont };
    string? loaded;
    IDispatcherTimer? tick;
    public bool ShowTitle { get; set; } = true;
    public bool FillFrame { get; set; }

    public PreviewHost()
    {
        BackgroundColor = ThemeService.C("#000000");
        surface.HorizontalOptions = LayoutOptions.Fill;
        surface.VerticalOptions = LayoutOptions.Fill;
        // An empty ContentView can measure to zero, which leaves the native player with no surface.
        surface.Content = new ContentView();
        Children.Add(surface);
        Children.Add(fallback);
        title.TextColor = ThemeService.C(DesignTokens.VideoGold);
        title.FontSize = 18;
        title.FontAttributes = FontAttributes.Bold;
        title.VerticalOptions = LayoutOptions.Start;
        title.HorizontalOptions = LayoutOptions.Fill;
        caption.VerticalOptions = LayoutOptions.Start;
        caption.HorizontalOptions = LayoutOptions.Fill;
        caption.FontAttributes = FontAttributes.Bold;
        caption.FontSize = 16;
        caption.TextColor = ThemeService.C("#FFFFFF");
        // MAUI Label shadows crash Android when the preview is resized:
        // IllegalArgumentException: Bitmap not large enough to support new configuration.
        Children.Add(title);
        Children.Add(caption);
        SizeChanged += (_, _) =>
        {
            PlaceOverlays();
            EmbedNative();

        };
        Loaded += (_, _) => StartTick();
        Unloaded += (_, _) => tick?.Stop();
        PlaceOverlays();
    }

    void PlaceOverlays()
    {
        double h = Height > 1 ? Height : HeightRequest;
        if (h < 2) return;
        if (Width > 1)
        {
            surface.WidthRequest = Width;
            surface.HeightRequest = h;
        }
        title.Margin = new Thickness(12, h * OverlayLayout.TitleTop, 12, 0);
        caption.Margin = new Thickness(16, h * OverlayLayout.CaptionTop, 16, 0);
    }

    public void Bind(MobileProject project, double time, bool playing)
    {
        var pal = ThemeService.Pal;
        title.TextColor = ThemeService.C(pal.GoldText);
        var hit = MobileTimeline.At(project, time);
        var media = hit == null ? null : project.MediaOf(hit.Value.clip);
        if (media != null && File.Exists(media.Path) && media.Kind == MobileMediaKind.Video)
        {
            fallback.IsVisible = false;
            surface.IsVisible = true;
            double local = media == null || hit == null ? 0 : hit.Value.clip.SourceIn + hit.Value.local;
            local = SampleMedia.MapTime(media!.Path, local);
            if (loaded != media.Path)
            {
                loaded = media.Path;
                AttachNative(media.Path, local, playing);
            }
            else
            {
                if (playing) PlayNative(); else PauseNative();
                if (!playing) SeekNative(local);
                EmbedNative();
            }
            if (!playing) ShowPausedFrameNative(media.Path, local);
        }
        else
        {
            surface.IsVisible = false;
            fallback.IsVisible = true;
            if (media?.ThumbnailPath != null && File.Exists(media.ThumbnailPath))
                fallback.Source = ImageSource.FromFile(media.ThumbnailPath);
            else if (media != null && media.Kind == MobileMediaKind.Image && File.Exists(media.Path))
                fallback.Source = ImageSource.FromFile(media.Path);
            else
                fallback.Source = SampleMedia.IsSample(media?.Path) ? SampleMedia.Poster(0) : null;
            fallback.BackgroundColor = ThemeService.C(ThemeService.Pal.Raised);
        }

        var t = project.Titles.FirstOrDefault(x => time >= x.Start && time < x.Start + x.Duration);
        title.IsVisible = ShowTitle;
        title.Text = ShowTitle ? t?.Text ?? "" : "";
        caption.Text = CaptionText(project, time);
        PlaceOverlays();
        ApplyFillNative();
    }

    static string CaptionText(MobileProject project, double time)
    {
        var cue = MobileCaptions.At(project.Captions, time);
        if (cue == null) return "";
        var preset = ViralCaptions.Find(project.CaptionPreset);
        if (preset == null) return cue.Text;
        var words = ViralCaptions.EvenWords(cue.Text, cue.Start, cue.End);
        int active = ViralCaptions.ActiveIndex(words, time);
        if (preset.Karaoke && active >= 0 && active < words.Count)
        {
            var parts = words.Select((w, i) => i == active ? w.W.ToUpperInvariant() : w.W);
            return string.Join(" ", parts);
        }
        return preset.Id == "outline-viral" ? cue.Text.ToUpperInvariant() : cue.Text;
    }

    public static string CaptionLine(MobileProject project, double time) => CaptionText(project, time);

    public void TogglePlay()
    {
        PlayNative();
    }

    void StartTick()
    {
        tick = Dispatcher.CreateTimer();
        tick.Interval = TimeSpan.FromMilliseconds(16);
        tick.Tick += (_, _) =>
        {
            double t = CurrentNative();
            if (t >= 0) TimeChanged?.Invoke(t);
        };
        tick.Start();
    }

    public partial void AttachNative(string path, double seconds, bool playing);
    public partial void PlayNative();
    public partial void PauseNative();
    public partial void SeekNative(double seconds);
    public partial double CurrentNative();
    public partial void EmbedNative();
    public partial void ShowPausedFrameNative(string path, double seconds);
    public partial void ApplyFillNative();

#if !IOS && !ANDROID
    public partial void AttachNative(string path, double seconds, bool playing) { }
    public partial void PlayNative() { }
    public partial void PauseNative() { }
    public partial void SeekNative(double seconds) { }
    public partial double CurrentNative() => -1;
    public partial void EmbedNative() { }
    public partial void ShowPausedFrameNative(string path, double seconds) { }
    public partial void ApplyFillNative() { }
#endif
}
