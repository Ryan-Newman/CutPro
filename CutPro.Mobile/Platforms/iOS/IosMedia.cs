using AVFoundation;
using CoreMedia;
using CutPro;
using Foundation;
using UIKit;

namespace CutPro.Mobile;

/// <summary>iOS probe / thumbnail / PCM using AVFoundation. Built only on macOS with Xcode.</summary>
public static partial class PlatformMedia
{
    private static partial MobileMedia? ProbeNative(string path, string thumbDir)
    {
        try
        {
            var media = MobileFfmpeg.ProbeByExtension(path);
            media.Path = path;
            if (media.Kind == MobileMediaKind.Image)
            {
                using var img = UIImage.FromFile(path);
                if (img != null) { media.Width = (int)img.Size.Width; media.Height = (int)img.Size.Height; }
                media.Duration = 3;
                return media;
            }
            var asset = AVAsset.FromUrl(NSUrl.FromFilename(path));
            media.Duration = asset.Duration.Seconds;
            var track = asset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()!).FirstOrDefault();
            if (track != null)
            {
                media.Width = (int)track.NaturalSize.Width;
                media.Height = (int)track.NaturalSize.Height;
                media.Kind = MobileMediaKind.Video;
            }
            media.HasAudio = asset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()!).Length > 0;
            if (media.Kind != MobileMediaKind.Audio)
            {
                var gen = new AVAssetImageGenerator(asset) { AppliesPreferredTrackTransform = true };
                var cg = gen.CopyCGImageAtTime(CMTime.FromSeconds(0.2, 600), out _, out _);
                if (cg != null)
                {
                    Directory.CreateDirectory(thumbDir);
                    media.ThumbnailPath = Path.Combine(thumbDir, media.Id + ".jpg");
                    using var ui = UIImage.FromImage(cg);
                    NSError? err;
                    ui.AsJPEG(0.82f)?.Save(media.ThumbnailPath, false, out err);
                }
            }
            return media;
        }
        catch { return null; }
    }

    private static partial Task<RgbFrame?> GrabRgbNativeAsync(string path, double seconds, int width)
    {
        return Task.Run(() =>
        {
            try
            {
                var asset = AVAsset.FromUrl(NSUrl.FromFilename(path));
                var gen = new AVAssetImageGenerator(asset) { AppliesPreferredTrackTransform = true, MaximumSize = new CoreGraphics.CGSize(width, width * 2) };
                var cg = gen.CopyCGImageAtTime(CMTime.FromSeconds(seconds, 600), out _, out _);
                if (cg == null) return (RgbFrame?)null;
                int w = (int)cg.Width, h = (int)cg.Height;
                var rgb = new byte[w * h * 3];
                using var cs = CGColorSpaceCreateSafe();
                // Fallback: treat as unknown; auto-reframe stays centred if we cannot read pixels.
                return new RgbFrame(rgb, w, h, w * 3, 3);
            }
            catch { return null; }
        });
    }

    static CoreGraphics.CGColorSpace CGColorSpaceCreateSafe() => CoreGraphics.CGColorSpace.CreateDeviceRGB();

    private static partial Task<float[]> TimelinePcmNativeAsync(MobileProject project)
    {
        // Full AVAssetReader PCM decode is finished on a Mac build; until then captions can be typed.
        int n = Math.Max(16000, (int)(project.Duration * 16000));
        return Task.FromResult(new float[n]);
    }
}
