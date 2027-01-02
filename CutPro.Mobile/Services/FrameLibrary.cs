using CutPro;

namespace CutPro.Mobile;

/// <summary>Poster frames and waveform peaks taken from the project's own video.</summary>
public static class FrameLibrary
{
    static float[]? peaks;

    public static ImageSource? Poster(int index, string? thumbnailPath = null)
    {
        if (!string.IsNullOrEmpty(thumbnailPath) && File.Exists(thumbnailPath))
            return ImageSource.FromFile(thumbnailPath);
        return null;
    }

    public static ImageSource? FilmFrame(MobileProject project, int index, int count)
    {
        var media = project.Media.FirstOrDefault(m => m.Kind == MobileMediaKind.Video);
        if (media == null || string.IsNullOrWhiteSpace(media.Path) || !File.Exists(media.Path) || SampleMedia.IsSample(media.Path))
            return null;
        string? film = FilmPath(media, index, count);
        if (film != null) return ImageSource.FromFile(film);
        if (!string.IsNullOrEmpty(media.ThumbnailPath) && File.Exists(media.ThumbnailPath))
            return ImageSource.FromFile(media.ThumbnailPath);
        return null;
    }

    public static string? FilmPath(MobileMedia media, int index, int count)
    {
        if (string.IsNullOrEmpty(media.ThumbnailPath)) return null;
        string dir = Path.GetDirectoryName(media.ThumbnailPath) ?? "";
        string path = Path.Combine(dir, media.Id + "_film_" + index + ".jpg");
        return File.Exists(path) ? path : null;
    }

    public static async Task<float[]> PeaksForAsync(MobileProject project)
    {
        var media = project.Media.FirstOrDefault(m => m.Kind == MobileMediaKind.Video && File.Exists(m.Path) && !SampleMedia.IsSample(m.Path));
        if (media == null)
        {
            peaks = Array.Empty<float>();
            return peaks;
        }
        try
        {
            var pcm = await PlatformMedia.TimelinePcm16kAsync(project);
            var floats = new float[pcm.Length];
            for (int i = 0; i < pcm.Length; i++) floats[i] = pcm[i];
            peaks = MobileWave.Peaks(floats, 64);
            return peaks;
        }
        catch
        {
            peaks = Array.Empty<float>();
            return peaks;
        }
    }

    public static float[] PeaksOrEmpty() => peaks ?? Array.Empty<float>();
}
