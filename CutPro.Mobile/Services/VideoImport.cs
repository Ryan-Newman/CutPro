using CutPro;

namespace CutPro.Mobile;

/// <summary>Picks one video and copies it into app storage without loading the file into memory.</summary>
public static partial class VideoImport
{
    /// <summary>CI hook. When set, the next library pick returns this file and skips the system picker.</summary>
    public static string? TestVideoPath { get; set; }

    public static async Task<string?> PickLibraryAsync()
    {
        if (!string.IsNullOrWhiteSpace(TestVideoPath) && File.Exists(TestVideoPath))
            return TestVideoPath;
        return await PickLibraryNativeAsync();
    }

    public static async Task<string?> PickFileAsync()
    {
        if (!string.IsNullOrWhiteSpace(TestVideoPath) && File.Exists(TestVideoPath))
            return TestVideoPath;
        var file = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Choose a video",
            FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                [DevicePlatform.Android] = new[] { "video/*" },
                [DevicePlatform.iOS] = new[] { "public.movie" },
            }),
        });
        if (file == null) return null;
        string dest = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(file.FileName));
        await using var src = await file.OpenReadAsync();
        await CopyStreamAsync(src, dest, null, CancellationToken.None);
        return dest;
    }

    public static async Task CopyStreamAsync(Stream src, string dest, IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        await using var dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var buffer = new byte[1024 * 1024];
        long total = src.CanSeek ? src.Length : 0;
        long copied = 0;
        int read;
        while ((read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            copied += read;
            if (total > 0) progress?.Report(Math.Clamp(copied / (double)total, 0, 1));
        }
        progress?.Report(1);
    }

    public static async Task CopyFileAsync(string source, string dest, IProgress<double>? progress, CancellationToken ct)
    {
        await using var src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await CopyStreamAsync(src, dest, progress, ct);
    }

    private static partial Task<string?> PickLibraryNativeAsync();
}
