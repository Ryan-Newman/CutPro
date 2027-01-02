using CutPro;

namespace CutPro.Mobile;

/// <summary>Poster frames and waveform peaks for the sample sermon and imported files.</summary>
public static class FrameLibrary
{
    static float[]? samplePeaks;

    public static ImageSource Poster(int index, string? thumbnailPath = null)
    {
        if (!string.IsNullOrEmpty(thumbnailPath) && File.Exists(thumbnailPath))
            return ImageSource.FromFile(thumbnailPath);
        return SampleMedia.Poster(index);
    }

    public static ImageSource FilmFrame(int index) => SampleMedia.Poster(index);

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
