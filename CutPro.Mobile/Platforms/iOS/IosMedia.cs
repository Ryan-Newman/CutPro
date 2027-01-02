using AVFoundation;
using CoreMedia;
using CutPro;
using Foundation;
using UIKit;

namespace CutPro.Mobile;

/// <summary>iOS probe / thumbnail / PCM using AVFoundation. Tracks are loaded asynchronously before use.</summary>
public static partial class PlatformMedia
{
    private static partial Task<MobileMedia?> ProbeNativeAsync(string path, string thumbDir) =>
        ProbeNativeCoreAsync(path, thumbDir);

    static async Task<MobileMedia?> ProbeNativeCoreAsync(string path, string thumbDir)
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

            var asset = await PlatformExport.LoadAssetAsync(path);
            media.Duration = asset.Duration.Seconds;
            var videos = await PlatformExport.LoadTracksAsync(asset, AVMediaTypes.Video);
            var audios = await PlatformExport.LoadTracksAsync(asset, AVMediaTypes.Audio);
            if (videos.Length > 0)
            {
                var size = videos[0].NaturalSize;
                media.Width = (int)Math.Abs(size.Width);
                media.Height = (int)Math.Abs(size.Height);
                media.Kind = MobileMediaKind.Video;
            }
            media.HasAudio = audios.Length > 0;
            if (media.Kind != MobileMediaKind.Audio)
            {
                var gen = new AVAssetImageGenerator(asset) { AppliesPreferredTrackTransform = true };
                var cg = await CopyFrameAsync(gen, CMTime.FromSeconds(Math.Min(0.2, Math.Max(0, media.Duration / 4)), 600));
                if (cg != null)
                {
                    Directory.CreateDirectory(thumbDir);
                    media.ThumbnailPath = Path.Combine(thumbDir, media.Id + ".jpg");
                    using var ui = UIImage.FromImage(cg);
                    NSError? err;
                    ui.AsJPEG(0.82f)?.Save(media.ThumbnailPath, false, out err);
                }
            }
            await EnsureFramesNativeAsync(media, thumbDir, 8);
            return media;
        }
        catch { return null; }
    }

    private static partial Task EnsureFramesNativeAsync(MobileMedia media, string thumbDir, int filmFrames) =>
        EnsureFramesCoreAsync(media, thumbDir, filmFrames);

    static async Task EnsureFramesCoreAsync(MobileMedia media, string thumbDir, int filmFrames)
    {
        if (media.Kind != MobileMediaKind.Video || !File.Exists(media.Path)) return;
        try
        {
            var asset = await PlatformExport.LoadAssetAsync(media.Path);
            if (media.Duration <= 0) media.Duration = asset.Duration.Seconds;
            var gen = new AVAssetImageGenerator(asset)
            {
                AppliesPreferredTrackTransform = true,
                MaximumSize = new CoreGraphics.CGSize(720, 1280),
            };
            Directory.CreateDirectory(thumbDir);
            if (string.IsNullOrEmpty(media.ThumbnailPath) || !File.Exists(media.ThumbnailPath))
            {
                var cg = await CopyFrameAsync(gen, CMTime.FromSeconds(Math.Min(0.2, Math.Max(0, media.Duration / 4)), 600));
                if (cg != null)
                {
                    media.ThumbnailPath = Path.Combine(thumbDir, media.Id + ".jpg");
                    using var ui = UIImage.FromImage(cg);
                    ui.AsJPEG(0.82f)?.Save(media.ThumbnailPath, false, out _);
                }
            }
            for (int i = 0; i < filmFrames; i++)
            {
                double t = media.Duration <= 0 ? 0 : media.Duration * (i + 0.5) / filmFrames;
                var cg = await CopyFrameAsync(gen, CMTime.FromSeconds(t, 600));
                if (cg == null) continue;
                string path = Path.Combine(thumbDir, media.Id + "_film_" + i + ".jpg");
                using var ui = UIImage.FromImage(cg);
                ui.AsJPEG(0.78f)?.Save(path, false, out _);
            }
        }
        catch
        {
            // A missing frame falls back to the neutral placeholder, not the sample art.
        }
    }

    private static partial Task<RgbFrame?> GrabRgbNativeAsync(string path, double seconds, int width) =>
        GrabRgbCoreAsync(path, seconds, width);

    static async Task<RgbFrame?> GrabRgbCoreAsync(string path, double seconds, int width)
    {
        try
        {
            var asset = await PlatformExport.LoadAssetAsync(path);
            var gen = new AVAssetImageGenerator(asset)
            {
                AppliesPreferredTrackTransform = true,
                MaximumSize = new CoreGraphics.CGSize(width, width * 2),
            };
            var cg = await CopyFrameAsync(gen, CMTime.FromSeconds(seconds, 600));
            if (cg == null) return null;
            int w = (int)cg.Width, h = (int)cg.Height;
            var rgb = new byte[w * h * 3];
            using var colorSpace = CoreGraphics.CGColorSpace.CreateDeviceRGB();
            using var ctx = new CoreGraphics.CGBitmapContext(rgb, w, h, 8, w * 3, colorSpace, CoreGraphics.CGImageAlphaInfo.None);
            ctx.DrawImage(new CoreGraphics.CGRect(0, 0, w, h), cg);
            return new RgbFrame(rgb, w, h, w * 3, 3);
        }
        catch { return null; }
    }

    private static partial Task<float[]> TimelinePcmNativeAsync(MobileProject project) => DecodeTimelineAsync(project);

    static async Task<float[]> DecodeTimelineAsync(MobileProject project)
    {
        var chunks = new List<float[]>();
        foreach (var clip in project.Clips)
        {
            var media = project.MediaOf(clip);
            if (media == null || media.Kind == MobileMediaKind.Image || !media.HasAudio)
            {
                chunks.Add(new float[Math.Max(1, (int)(clip.Duration * 16000))]);
                continue;
            }
            chunks.Add(await DecodePcm16kAsync(media.Path, clip.SourceIn, clip.SourceOut));
        }
        int n = chunks.Sum(c => c.Length);
        var all = new float[Math.Max(1, n)];
        int o = 0;
        foreach (var c in chunks)
        {
            Buffer.BlockCopy(c, 0, all, o * 4, c.Length * 4);
            o += c.Length;
        }
        return all;
    }

    static async Task<float[]> DecodePcm16kAsync(string path, double start, double end)
    {
        var asset = await PlatformExport.LoadAssetAsync(path);
        var tracks = await PlatformExport.LoadTracksAsync(asset, AVMediaTypes.Audio);
        if (tracks.Length == 0) return Array.Empty<float>();

        using var reader = new AVAssetReader(asset, out var readerError);
        if (reader == null)
            throw new InvalidOperationException(readerError?.LocalizedDescription ?? "Could not open the audio reader.");

        var settings = new AudioSettings
        {
            Format = AudioToolbox.AudioFormatType.LinearPCM,
            SampleRate = 16000,
            NumberChannels = 1,
            LinearPcmBitDepth = 16,
            LinearPcmFloat = false,
            LinearPcmBigEndian = false,
            LinearPcmNonInterleaved = false,
        };
        var output = new AVAssetReaderTrackOutput(tracks[0], settings);
        reader.AddOutput(output);
        reader.TimeRange = new CMTimeRange
        {
            Start = CMTime.FromSeconds(Math.Max(0, start), 600),
            Duration = CMTime.FromSeconds(Math.Max(0.05, end - start), 600),
        };
        if (!reader.StartReading())
            throw new InvalidOperationException(reader.Error?.LocalizedDescription ?? "Could not start audio decoding.");

        var samples = new List<float>();
        while (reader.Status == AVAssetReaderStatus.Reading)
        {
            using var buffer = output.CopyNextSampleBuffer();
            if (buffer == null) break;
            var block = buffer.GetDataBuffer();
            if (block == null) continue;
            nuint lengthAtOffset, totalLength;
            IntPtr ptr = IntPtr.Zero;
            var status = block.GetDataPointer(0, out lengthAtOffset, out totalLength, ref ptr);
            if (status != 0 || ptr == IntPtr.Zero) continue;
            int len = (int)totalLength;
            if (len < 2) continue;
            var bytes = new byte[len];
            System.Runtime.InteropServices.Marshal.Copy(ptr, bytes, 0, len);
            for (int i = 0; i + 1 < bytes.Length; i += 2)
            {
                short s = (short)(bytes[i] | (bytes[i + 1] << 8));
                samples.Add(s / 32768f);
            }
        }
        return samples.ToArray();
    }

    static Task<CoreGraphics.CGImage?> CopyFrameAsync(AVAssetImageGenerator gen, CMTime time)
    {
        var tcs = new TaskCompletionSource<CoreGraphics.CGImage?>();
        gen.GenerateCGImagesAsynchronously(new[] { NSValue.FromCMTime(time) }, (_, image, _, result, error) =>
        {
            if (result == AVAssetImageGeneratorResult.Succeeded) tcs.TrySetResult(image);
            else tcs.TrySetResult(null);
            _ = error;
        });
        return tcs.Task;
    }
}
