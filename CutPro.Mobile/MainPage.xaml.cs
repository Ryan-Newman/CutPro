using CutPro;

namespace CutPro.Mobile;

public partial class MainPage : ContentPage
{
    readonly EditorSession session = new();
    string? selectedId;
    bool sliding;
    bool started;
    string? lastExport;

    public MainPage()
    {
        InitializeComponent();
        session.LoadOrNew();
        Loaded += async (_, _) =>
        {
            if (started) return;
            started = true;
            await session.EnsureDemoAsync();
            Refresh();
        };
    }

    void Refresh()
    {
        var p = session.Project;
        Subtitle.Text = $"{MobileTheme.Name} · {(p.Vertical ? "9:16 Shorts" : "16:9")} · {p.Clips.Count} clip{(p.Clips.Count == 1 ? "" : "s")} · {p.Duration:0.0}s";
        Playhead.Maximum = Math.Max(0.1, p.Duration);
        sliding = true;
        Playhead.Value = Math.Clamp(session.Time, 0, Playhead.Maximum);
        sliding = false;
        Timecode.Text = Format(session.Time);
        Timeline.Children.Clear();
        foreach (var clip in p.Clips)
        {
            var media = p.MediaOf(clip);
            bool sel = clip.Id == selectedId;
            var card = new Border
            {
                WidthRequest = Math.Max(72, clip.Duration * 28),
                HeightRequest = 64,
                BackgroundColor = Color.FromArgb(sel ? "#C9A227" : media?.Kind == MobileMediaKind.Audio ? MobileTheme.ClipAudio : MobileTheme.ClipVideo),
                Stroke = Color.FromArgb(sel ? "#F0D05A" : "#2A2418"),
                StrokeThickness = sel ? 2 : 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                Padding = 6,
                Content = new Label
                {
                    Text = $"{media?.Name ?? "clip"}\n{clip.Duration:0.0}s",
                    TextColor = Color.FromArgb(sel ? "#1A1408" : "#E8E2D4"),
                    FontSize = 11,
                    LineBreakMode = LineBreakMode.TailTruncation,
                }
            };
            var id = clip.Id;
            card.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(() =>
                {
                    selectedId = id;
                    session.Time = MobileTimeline.StartOf(p, id);
                    Refresh();
                    _ = ShowPreviewAsync();
                })
            });
            Timeline.Children.Add(card);
        }
        PreviewHint.IsVisible = p.Clips.Count == 0;
        _ = ShowPreviewAsync();
        UpdateOverlays();
    }

    async Task ShowPreviewAsync()
    {
        var hit = MobileTimeline.At(session.Project, session.Time);
        if (hit == null) { Preview.Source = null; return; }
        var media = session.Project.MediaOf(hit.Value.clip);
        if (media?.ThumbnailPath != null && File.Exists(media.ThumbnailPath))
            Preview.Source = ImageSource.FromFile(media.ThumbnailPath);
        else if (media != null && media.Kind == MobileMediaKind.Image && File.Exists(media.Path))
            Preview.Source = ImageSource.FromFile(media.Path);
        else
            Preview.Source = null;
        await Task.CompletedTask;
    }

    void UpdateOverlays()
    {
        var title = session.Project.Titles.FirstOrDefault(t => session.Time >= t.Start && session.Time < t.Start + t.Duration);
        TitleOverlay.Text = title?.Text ?? "";
        CaptionOverlay.Text = MobileCaptions.At(session.Project.Captions, session.Time)?.Text ?? "";
    }

    void OnPlayhead(object? sender, ValueChangedEventArgs e)
    {
        if (sliding) return;
        session.Time = e.NewValue;
        Timecode.Text = Format(session.Time);
        UpdateOverlays();
        _ = ShowPreviewAsync();
    }

    async void OnImport(object? sender, EventArgs e)
    {
        try
        {
            var files = await MediaImport.PickAsync(this, imagesAndVideo: true);
            foreach (var path in files)
                await session.ImportAsync(path);
            if (session.Project.Clips.Count > 0) selectedId = session.Project.Clips[^1].Id;
            session.Save();
            Refresh();
        }
        catch (Exception ex) { await DisplayAlert("Import", ex.Message, "OK"); }
    }

    async void OnTrim(object? sender, EventArgs e)
    {
        var clip = Selected();
        if (clip == null) { await DisplayAlert("Trim", "Select a clip on the timeline.", "OK"); return; }
        string? inn = await DisplayPromptAsync("Trim", "Source in (seconds)", initialValue: clip.SourceIn.ToString("0.00"));
        if (inn == null) return;
        string? outt = await DisplayPromptAsync("Trim", "Source out (seconds)", initialValue: clip.SourceOut.ToString("0.00"));
        if (outt == null) return;
        if (!double.TryParse(inn, out var a) || !double.TryParse(outt, out var b) || !MobileTimeline.Trim(session.Project, clip.Id, a, b))
            await DisplayAlert("Trim", "Those in/out points are not valid.", "OK");
        session.Save();
        Refresh();
    }

    async void OnSplit(object? sender, EventArgs e)
    {
        var right = MobileTimeline.Split(session.Project, session.Time);
        if (right == null) await DisplayAlert("Split", "Move the playhead inside a clip, away from the edges.", "OK");
        else selectedId = right.Id;
        session.Save();
        Refresh();
    }

    void OnMoveLeft(object? sender, EventArgs e) => Move(-1);
    void OnMoveRight(object? sender, EventArgs e) => Move(1);

    void Move(int delta)
    {
        if (selectedId == null) return;
        MobileTimeline.Move(session.Project, selectedId, delta);
        session.Save();
        Refresh();
    }

    async void OnShorts(object? sender, EventArgs e)
    {
        session.Project.Vertical = !session.Project.Vertical;
        session.Project.AutoReframe = session.Project.Vertical;
        if (session.Project.Vertical)
            await session.AutoReframeAsync();
        else
            foreach (var c in session.Project.Clips) c.Pan = 0;
        session.Save();
        Refresh();
    }

    async void OnTitle(object? sender, EventArgs e)
    {
        string? text = await DisplayPromptAsync("Title", "Text shown on the picture", initialValue: "V-Edit");
        if (string.IsNullOrWhiteSpace(text)) return;
        MobileTimeline.AddTitle(session.Project, text.Trim(), session.Time, 3);
        session.Save();
        Refresh();
    }

    async void OnCaptions(object? sender, EventArgs e)
    {
        string choice = await DisplayActionSheet("Captions (on this device)", "Cancel", null, "Generate with Whisper", "Type a caption", "Clear captions");
        if (choice == "Clear captions")
        {
            session.Project.Captions.Clear();
            session.Save();
            Refresh();
            return;
        }
        if (choice == "Type a caption")
        {
            string? text = await DisplayPromptAsync("Caption", "Spoken words");
            if (string.IsNullOrWhiteSpace(text)) return;
            session.Project.Captions.Add(new MobileCaption { Start = session.Time, End = session.Time + 2.5, Text = text.Trim() });
            session.Save();
            Refresh();
            return;
        }
        if (choice != "Generate with Whisper") return;
        try
        {
            Subtitle.Text = "Listening with Whisper on this device…";
            await session.TranscribeAsync(new Progress<double>(p => MainThread.BeginInvokeOnMainThread(() => Subtitle.Text = $"Whisper {p * 100:0}%")));
            session.Save();
            Refresh();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Captions", ex.Message, "OK");
            Refresh();
        }
    }

    async void OnMusic(object? sender, EventArgs e)
    {
        try
        {
            var files = await MediaImport.PickAsync(this, imagesAndVideo: false);
            var music = files.FirstOrDefault();
            if (music == null) return;
            await session.SetMusicAsync(music);
            session.Save();
            Refresh();
            await DisplayAlert("Music", "Music will sit under the timeline on export.", "OK");
        }
        catch (Exception ex) { await DisplayAlert("Music", ex.Message, "OK"); }
    }

    async void OnExport(object? sender, EventArgs e)
    {
        if (session.Project.Clips.Count == 0) { await DisplayAlert("Export", "Import a clip first.", "OK"); return; }
        try
        {
            Subtitle.Text = "Exporting…";
            lastExport = await session.ExportAsync(new Progress<double>(p => MainThread.BeginInvokeOnMainThread(() => Subtitle.Text = $"Export {p * 100:0}%")));
            await PlatformExport.SaveToLibraryAsync(lastExport);
            Refresh();
            await DisplayAlert("Export", "Saved on this device. Use Share to send it to the camera roll or a social app.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export", ex.Message, "OK");
            Refresh();
        }
    }

    async void OnShare(object? sender, EventArgs e)
    {
        try
        {
            lastExport ??= await session.ExportAsync(null);
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Share V-Edit video",
                File = new ShareFile(lastExport)
            });
        }
        catch (Exception ex) { await DisplayAlert("Share", ex.Message, "OK"); }
    }

    MobileClip? Selected() => selectedId == null ? null : session.Project.Clips.FirstOrDefault(c => c.Id == selectedId);

    static string Format(double t)
    {
        int m = (int)(t / 60);
        return $"{m:00}:{t - m * 60:00.0}";
    }
}
