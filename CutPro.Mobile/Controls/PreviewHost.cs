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

    public PreviewHost()
    {
        BackgroundColor = ThemeService.C("#000000");
        Children.Add(surface);
        Children.Add(fallback);
        title.TextColor = ThemeService.C(DesignTokens.PaletteOf(MobileLayoutKind.ClipFirst, ThemeMode.Dark).Gold);
        title.FontSize = 18;
        title.FontAttributes = FontAttributes.Bold;
        title.VerticalOptions = LayoutOptions.Start;
        title.Margin = new Thickness(12, 24);
        caption.VerticalOptions = LayoutOptions.End;
        caption.Margin = new Thickness(16, 0, 16, 28);
        caption.FontAttributes = FontAttributes.Bold;
        caption.FontSize = 16;
        caption.TextColor = ThemeService.C("#FFFFFF");
        caption.Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(0, 1), Radius = 4, Opacity = 0.8f };
        Children.Add(title);
        Children.Add(caption);
        Loaded += (_, _) => StartTick();
        Unloaded += (_, _) => tick?.Stop();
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
                try { AttachNative(media.Path, local, playing); }
                catch (Exception)
                {
                    loaded = null;
                    surface.IsVisible = false;
                    fallback.IsVisible = true;
                    fallback.Source = SampleMedia.Poster(0);
                }
            }
            else
            {
                if (playing) PlayNative(); else PauseNative();
                if (!playing) SeekNative(local);
            }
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
                fallback.Source = SampleMedia.Poster(0);
            fallback.BackgroundColor = ThemeService.C("#3B2A1A");
        }

        var t = project.Titles.FirstOrDefault(x => time >= x.Start && time < x.Start + x.Duration);
        title.Text = t?.Text ?? "";
        caption.Text = CaptionText(project, time);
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

#if !IOS && !ANDROID
    public partial void AttachNative(string path, double seconds, bool playing) { }
    public partial void PlayNative() { }
    public partial void PauseNative() { }
    public partial void SeekNative(double seconds) { }
    public partial double CurrentNative() => -1;
#endif
}
