using CutPro;

namespace CutPro.Mobile;

public static partial class PlatformMedia
{
    public static async Task<MobileMedia?> ProbeAsync(string path, string thumbDir)
    {
        var native = ProbeNative(path, thumbDir);
        if (native != null) return native;
        return await MobileFfmpeg.ProbeAsync(path, thumbDir);
    }

    public static Task<RgbFrame?> GrabRgbAsync(string path, double seconds, int width) => GrabRgbNativeAsync(path, seconds, width);

    public static Task<float[]> TimelinePcm16kAsync(MobileProject project) => TimelinePcmNativeAsync(project);

    private static partial MobileMedia? ProbeNative(string path, string thumbDir);
    private static partial Task<RgbFrame?> GrabRgbNativeAsync(string path, double seconds, int width);
    private static partial Task<float[]> TimelinePcmNativeAsync(MobileProject project);
}
