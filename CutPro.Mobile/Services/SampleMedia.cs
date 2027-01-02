namespace CutPro.Mobile;

/// <summary>Export burn-in clip used only by the CI export check. Not shown in the app.</summary>
public static class SampleMedia
{
    public const double Duration = 6;
    public static string VideoPath { get; private set; } = "";
    public static string CheckPath { get; private set; } = "";

    public static async Task EnsureAsync()
    {
        CheckPath = await CopyAsync("export-check.mp4");
    }

    public static bool IsSample(string? path) =>
        !string.IsNullOrEmpty(path) && (path == CheckPath || path.EndsWith("sample-sermon.mp4", StringComparison.Ordinal) || path.EndsWith("export-check.mp4", StringComparison.Ordinal));

    public static double MapTime(string path, double seconds)
    {
        if (!IsSample(path) || Duration <= 0) return seconds;
        double t = seconds % Duration;
        return t < 0 ? 0 : t;
    }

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
