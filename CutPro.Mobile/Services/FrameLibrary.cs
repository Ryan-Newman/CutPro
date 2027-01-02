using CutPro;

namespace CutPro.Mobile;

/// <summary>Poster frames and waveform peaks for the sample sermon and imported files.</summary>
public static class FrameLibrary
{
    static float[]? samplePeaks;

    public static ImageSource? Poster(int index, string? thumbnailPath = null, bool allowSample = true)
    {
        if (!string.IsNullOrEmpty(thumbnailPath) && File.Exists(thumbnailPath))
            return ImageSource.FromFile(thumbnailPath);
        return allowSample ? SampleMedia.Poster(index) : null;
    }

    public static ImageSource? FilmFrame(MobileProject project, int index, int count)
    {
        var media = project.Media.FirstOrDefault(m => m.Kind == MobileMediaKind.Video);
        if (media != null && !SampleMedia.IsSample(media.Path) && File.Exists(media.Path))
        {
            string? film = FilmPath(media, index, count);
            if (film != null) return ImageSource.FromFile(film);
            if (!string.IsNullOrEmpty(media.ThumbnailPath) && File.Exists(media.ThumbnailPath))
                return ImageSource.FromFile(media.ThumbnailPath);
            return null;
        }
        return SampleMedia.Poster(index);
    }

    public static string? FilmPath(MobileMedia media, int index, int count)
    {
        if (string.IsNullOrEmpty(media.ThumbnailPath)) return null;
        string dir = Path.GetDirectoryName(media.ThumbnailPath) ?? "";
        string path = Path.Combine(dir, media.Id + "_film_" + index + ".jpg");
        return File.Exists(path) ? path : null;
    }

    public static bool UsesSampleArt(MobileProject project)
    {
        var media = project.Media.FirstOrDefault(m => m.Kind == MobileMediaKind.Video);
        return media == null || string.IsNullOrWhiteSpace(media.Path) || SampleMedia.IsSample(media.Path);
    }

    public static async Task<float[]> PeaksForAsync(MobileProject project)
    {
        var media = project.Media.FirstOrDefault(m => m.Kind == MobileMediaKind.Video && File.Exists(m.Path) && !SampleMedia.IsSample(m.Path));
        if (media == null) return await PeaksAsync();
        try
        {
            var pcm = await PlatformMedia.TimelinePcm16kAsync(project);
            var floats = new float[pcm.Length];
            for (int i = 0; i < pcm.Length; i++) floats[i] = pcm[i];
            samplePeaks = MobileWave.Peaks(floats, 64);
            return samplePeaks;
        }
        catch
        {
            return Array.Empty<float>();
        }
    }

    public static async Task<float[]> PeaksAsync()
    {
        if (samplePeaks != null) return samplePeaks;
        try
        {
            await using var src = await FileSystem.OpenAppPackageFileAsync("sample-wave.txt");
            using var reader = new StreamReader(src);
            samplePeaks = MobileWave.Parse(await reader.ReadToEndAsync());
        }
        catch
        {
            samplePeaks = MobileWave.Peaks(new float[] { 0.2f, 0.8f, 0.4f, 0.6f }, 32);
        }
        return samplePeaks;
    }

    public static float[] PeaksOrEmpty() => samplePeaks ?? Array.Empty<float>();
}
