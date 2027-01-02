using CutPro;

namespace CutPro.Mobile;

public sealed class EditorSession
{
    public MobileProject Project { get; set; } = new();
    public List<MobileProject> Library { get; } = new();
    public double Time { get; set; }

    string Root => Path.Combine(FileSystem.AppDataDirectory, "CutPro");
    string MediaDir => Path.Combine(Root, "media");
    string ThumbDir => Path.Combine(Root, "thumbs");
    string ProjectPath => Path.Combine(Root, "mobile.vedit.json");
    string LibraryDir => Path.Combine(Root, "projects");
    public string ExportDir => Path.Combine(Root, "export");

    public void LoadOrNew()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(MediaDir);
        Directory.CreateDirectory(ThumbDir);
        Directory.CreateDirectory(ExportDir);
        Directory.CreateDirectory(LibraryDir);
        Project = MobileProject.Load(ProjectPath);
    }

    public void LoadLibrary()
    {
        LoadOrNew();
        Library.Clear();
        foreach (var file in Directory.GetFiles(LibraryDir, "*.json"))
        {
            try { Library.Add(MobileProject.Load(file)); } catch { }
        }
        if (Library.Count == 0 && Project.Clips.Count > 0) Library.Add(Project);
        if (Library.Count > 0) Project = Library[0];
    }

    public void Save()
    {
        Project.Save(ProjectPath);
        Directory.CreateDirectory(LibraryDir);
        string id = string.Join("_", Project.Name.Split(Path.GetInvalidFileNameChars()));
        if (string.IsNullOrWhiteSpace(id)) id = "untitled";
        Project.Save(Path.Combine(LibraryDir, id + ".json"));
        if (!Library.Contains(Project)) Library.Insert(0, Project);
    }

    public void BeginProject(string name)
    {
        Project = new MobileProject { Name = string.IsNullOrWhiteSpace(name) ? "Untitled" : name, EditedUtc = DateTime.UtcNow };
    }

    public async Task ImportAsync(string sourcePath, IProgress<double>? progress = null)
    {
        Directory.CreateDirectory(MediaDir);
        string ext = Path.GetExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(ext)) ext = ".mp4";
        string dest = Path.Combine(MediaDir, Guid.NewGuid().ToString("N") + ext);
        await VideoImport.CopyFileAsync(sourcePath, dest, progress, CancellationToken.None);
        var media = await PlatformMedia.ProbeAsync(dest, ThumbDir) ?? MobileFfmpeg.ProbeByExtension(dest);
        media.Path = dest;
        media.Name = Path.GetFileName(sourcePath);
        if (media.Kind == MobileMediaKind.Audio)
        {
            Project.Media.Add(media);
            Project.Music = new MobileMusic { MediaId = media.Id };
            return;
        }
        if (media.Duration <= 0) media.Duration = media.Kind == MobileMediaKind.Image ? 3 : 5;
        if (media.Kind == MobileMediaKind.Video)
            await PlatformMedia.EnsureFramesAsync(media, ThumbDir);
        MobileTimeline.AddClip(Project, media);
        Project.CoverThumb = media.ThumbnailPath;
    }

    public async Task SetMusicAsync(string sourcePath)
    {
        string dest = Path.Combine(MediaDir, Guid.NewGuid().ToString("N") + Path.GetExtension(sourcePath));
        File.Copy(sourcePath, dest, true);
        var media = await PlatformMedia.ProbeAsync(dest, ThumbDir) ?? MobileFfmpeg.ProbeByExtension(dest);
        media.Path = dest;
        media.Kind = MobileMediaKind.Audio;
        media.HasAudio = true;
        Project.Media.Add(media);
        Project.Music = new MobileMusic { MediaId = media.Id, Volume = 0.35, Loop = true };
    }

    public async Task AutoReframeAsync()
    {
        var subjects = new Dictionary<string, double>();
        foreach (var clip in Project.Clips)
        {
            var media = Project.MediaOf(clip);
            if (media == null) continue;
            var rgb = await PlatformMedia.GrabRgbAsync(media.Path, clip.SourceIn + clip.Duration / 2, 64);
            if (rgb is { } frame)
                subjects[clip.Id] = MobileReframe.SubjectX(frame.Pixels, frame.Width, frame.Height, frame.Stride, frame.Channels);
        }
        Project.Vertical = true;
        Project.AutoReframe = true;
        // Face-aware path: treat the subject column as a face centre so FaceFollow can smooth it.
        var samples = new List<IReadOnlyList<FaceBox>>();
        var fallback = new List<double>();
        foreach (var clip in Project.Clips)
        {
            double cx = subjects.TryGetValue(clip.Id, out var s) ? s : 0.5;
            fallback.Add(cx);
            samples.Add(new[] { new FaceBox(Math.Clamp(cx - 0.08, 0, 1), 0.25, 0.16, 0.22, 0.8) });
        }
        var path = FaceFollow.Path(samples, fallback);
        int i = 0;
        foreach (var clip in Project.Clips)
        {
            if (i < path.Length) subjects[clip.Id] = path[i];
            i++;
        }
        MobileReframe.Apply(Project, subjects);
    }

    public async Task TranscribeAsync(IProgress<double>? progress)
    {
        if (Project.Clips.Count == 0) throw new InvalidOperationException("Import a clip first.");
        await WhisperModels.EnsureAsync(progress);
        if (!WhisperModels.RuntimeAvailable)
            throw new InvalidOperationException(WhisperModels.RuntimeMissingMessage);
        var pcm = await PlatformMedia.TimelinePcm16kAsync(Project);
        if (pcm.Length < 1600)
            throw new InvalidOperationException("Could not decode speech audio from the timeline on this device.");
        using var whisper = new WhisperEngine(WhisperModels.Dir);
        var result = whisper.TranscribeTimed(pcm, null, progress, CancellationToken.None);
        var segs = result.Segments.Select(s => (s.Start, s.End, s.Text)).ToList();
        MobileAutoClip.ApplyWords(Project, segs);
    }

    public async Task<string> ExportAsync(IProgress<double>? progress)
    {
        Directory.CreateDirectory(ExportDir);
        string output = Path.Combine(ExportDir, $"vedit-{DateTime.Now:yyyyMMdd-HHmmss}.mp4");
        await PlatformExport.ExportAsync(Project, output, progress);
        return output;
    }

    /// <summary>Emulator / first-run demo: two colour clips if the timeline is empty and ffmpeg can synthesise them.</summary>
    public async Task EnsureDemoAsync()
    {
        if (Project.Clips.Count > 0) return;
#if ANDROID
        if (!IsEmulator()) return;
#endif
        try
        {
            // iOS and Android cannot spawn ffmpeg. Demo colour clips are a desktop/CI convenience only.
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) return;
            var tools = FfmpegLocator.Find();
            if (tools.Ffmpeg == null) return;
            string a = Path.Combine(MediaDir, "demo-a.mp4");
            string b = Path.Combine(MediaDir, "demo-b.mp4");
            if (!File.Exists(a)) await SynthAsync(tools.Ffmpeg, a, "0x1a3a6a", 3);
            if (!File.Exists(b)) await SynthAsync(tools.Ffmpeg, b, "0x6a4a12", 3);
            await ImportAsync(a);
            await ImportAsync(b);
            if (Project.Titles.Count == 0)
                MobileTimeline.AddTitle(Project, "V-Edit", 0.2, 2.2);
            Save();
        }
        catch
        {
            // Demo media is optional.
        }
    }

#if ANDROID
    static bool IsEmulator()
    {
        string finger = Android.OS.Build.Fingerprint ?? "";
        string model = Android.OS.Build.Model ?? "";
        return finger.Contains("generic", StringComparison.OrdinalIgnoreCase)
            || finger.Contains("emulator", StringComparison.OrdinalIgnoreCase)
            || model.Contains("sdk", StringComparison.OrdinalIgnoreCase)
            || model.Contains("Emulator", StringComparison.OrdinalIgnoreCase);
    }
#endif

    static async Task SynthAsync(string ffmpeg, string path, string color, double seconds)
    {
#if ANDROID || IOS
        await Task.CompletedTask;
        throw new PlatformNotSupportedException("ffmpeg cannot be started on this device.");
#else
        var psi = new System.Diagnostics.ProcessStartInfo(ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", $"color=c={color}:s=1280x720:d={seconds}:r=30", "-f", "lavfi", "-i", $"sine=f=440:d={seconds}", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", path })
            psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        await p.WaitForExitAsync();
#endif
    }
}

public readonly record struct RgbFrame(byte[] Pixels, int Width, int Height, int Stride, int Channels);
