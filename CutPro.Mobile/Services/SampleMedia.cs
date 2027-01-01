namespace CutPro.Mobile;

/// <summary>Bundled sample sermon used when a project has no imported file yet.</summary>
public static class SampleMedia
{
    public const double Duration = 6;
    public static string VideoPath { get; private set; } = "";
    public static string CheckPath { get; private set; } = "";

    public static async Task EnsureAsync()
    {
        VideoPath = await CopyAsync("sample-sermon.mp4");
        CheckPath = await CopyAsync("export-check.mp4");
    }

    public static bool IsSample(string? path) =>
        !string.IsNullOrEmpty(path) && (path == VideoPath || path == CheckPath || path.EndsWith("sample-sermon.mp4", StringComparison.Ordinal));

    public static double MapTime(string path, double seconds)
    {
        if (!IsSample(path) || Duration <= 0) return seconds;
        double t = seconds % Duration;
        return t < 0 ? 0 : t;
    }

    public static string Poster(int index) => $"sample_frame_{Math.Abs(index) % 6}.png";

    static async Task<string> CopyAsync(string name)
    {
        string dest = Path.Combine(FileSystem.AppDataDirectory, name);
        if (!File.Exists(dest) || new FileInfo(dest).Length < 32)
        {
            await using var src = await FileSystem.OpenAppPackageFileAsync(name);
            await using var dst = File.Create(dest);
            await src.CopyToAsync(dst);
        }
        return dest;
    }
}
