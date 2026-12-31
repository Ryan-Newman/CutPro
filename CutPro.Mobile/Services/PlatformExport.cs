using CutPro;

namespace CutPro.Mobile;

public static partial class PlatformExport
{
    public static async Task ExportAsync(MobileProject project, string outputPath, IProgress<double>? progress)
    {
        // Phones never spawn ffmpeg: Process.Start is blocked on iOS and unreliable / disallowed for store builds.
        if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS() && FfmpegLocator.Find().Ffmpeg != null)
        {
            await MobileFfmpeg.ExportAsync(project, outputPath, progress);
            return;
        }
        await ExportNativeAsync(project, outputPath, progress);
    }

    public static Task SaveToLibraryAsync(string path) => SaveToLibraryNativeAsync(path);

    private static partial Task ExportNativeAsync(MobileProject project, string outputPath, IProgress<double>? progress);
    private static partial Task SaveToLibraryNativeAsync(string path);
}
