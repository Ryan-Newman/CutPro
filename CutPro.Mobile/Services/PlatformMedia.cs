using CutPro;

namespace CutPro.Mobile;

public static partial class PlatformMedia
{
    public static async Task<MobileMedia?> ProbeAsync(string path, string thumbDir)
    {
        var native = await ProbeNativeAsync(path, thumbDir);
        if (native != null) return native;
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            return MobileFfmpeg.ProbeByExtension(path);
        return await MobileFfmpeg.ProbeAsync(path, thumbDir);
    }

    public static Task<RgbFrame?> GrabRgbAsync(string path, double seconds, int width) => GrabRgbNativeAsync(path, seconds, width);

    public static Task EnsureFramesAsync(MobileMedia media, string thumbDir, int filmFrames = 8) =>
        EnsureFramesNativeAsync(media, thumbDir, filmFrames);

    public static Task<float[]> TimelinePcm16kAsync(MobileProject project) => TimelinePcmNativeAsync(project);

    private static partial Task<MobileMedia?> ProbeNativeAsync(string path, string thumbDir);
    private static partial Task EnsureFramesNativeAsync(MobileMedia media, string thumbDir, int filmFrames);
    private static partial Task<RgbFrame?> GrabRgbNativeAsync(string path, double seconds, int width);
    private static partial Task<float[]> TimelinePcmNativeAsync(MobileProject project);
}
