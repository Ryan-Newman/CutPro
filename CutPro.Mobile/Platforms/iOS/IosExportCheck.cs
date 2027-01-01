#if IOS
using AVFoundation;
using CoreGraphics;
using CoreMedia;
using Foundation;
using UIKit;

namespace CutPro.Mobile;

public static partial class ExportCheck
{
    private static partial Task<FramePixels> GrabFrameAsync(string video, double seconds, string pngPath)
    {
        var asset = new AVUrlAsset(NSUrl.FromFilename(video), new NSDictionary());
        var gen = new AVAssetImageGenerator(asset) { AppliesPreferredTrackTransform = true, RequestedTimeToleranceBefore = CMTime.Zero, RequestedTimeToleranceAfter = CMTime.Zero };
        var image = gen.CopyCGImageAtTime(CMTime.FromSeconds(seconds, 600), out _, out var err);
        if (image == null)
            throw new InvalidOperationException(err?.LocalizedDescription ?? "Could not read an export frame.");
        using var ui = new UIImage(image);
        var data = ui.AsPNG();
        data?.Save(pngPath, true);
        int w = (int)image.Width, h = (int)image.Height;
        var rgba = new byte[w * h * 4];
        using var cs = CGColorSpace.CreateDeviceRGB();
        using var ctx = new CGBitmapContext(rgba, w, h, 8, w * 4, cs, CGBitmapFlags.PremultipliedLast);
        ctx.DrawImage(new CGRect(0, 0, w, h), image);
        return Task.FromResult(new FramePixels(rgba, w, h));
    }
}
#endif
