using AVFoundation;
using CoreFoundation;
using CoreGraphics;
using CoreImage;
using CoreMedia;
using CutPro;
using SkiaSharp;
using Foundation;
using UIKit;

namespace CutPro.Mobile;

/// <summary>
/// iOS export via AVMutableComposition. AVFoundation error -11838 (Operation Not Supported For Asset)
/// happens when tracks are read before the AVURLAsset has loaded them, or when a composition has no
/// usable video segments. This path loads tracks asynchronously, inserts only loaded ranges, and
/// attaches a video composition whose instruction covers the full composition duration.
/// </summary>
public static partial class PlatformExport
{
    private static partial async Task ExportNativeAsync(MobileProject project, string outputPath, IProgress<double>? progress)
    {
        if (project.Clips.Count == 0)
            throw new InvalidOperationException("Timeline is empty.");

        var composition = new AVMutableComposition();
        var videoTrack = composition.AddMutableTrack(AVMediaTypes.Video.GetConstant()!, 0)
            ?? throw new InvalidOperationException("Could not create a composition video track.");
        var audioTrack = composition.AddMutableTrack(AVMediaTypes.Audio.GetConstant()!, 1);

        var cursor = CMTime.Zero;
        CGSize render = new(project.OutWidth, project.OutHeight);
        var layer = AVMutableVideoCompositionLayerInstruction.FromAssetTrack(videoTrack);
        bool anyVideo = false;

        foreach (var clip in project.Clips)
        {
            var media = project.MediaOf(clip) ?? throw new InvalidOperationException("Missing media");
            if (!File.Exists(media.Path))
                throw new InvalidOperationException("Media file is missing: " + media.Name);

            var asset = await LoadAssetAsync(media.Path);
            var videoTracks = await LoadTracksAsync(asset, AVMediaTypes.Video);
            var audioTracks = await LoadTracksAsync(asset, AVMediaTypes.Audio);
            var assetDuration = await LoadDurationAsync(asset);

            double start = Math.Max(0, clip.SourceIn);
            double end = clip.SourceOut;
            if (assetDuration.Seconds > 0)
                end = Math.Min(end, assetDuration.Seconds);
            if (end - start < 0.05)
                throw new InvalidOperationException($"Clip {media.Name} has an empty trim range.");

            var range = new CMTimeRange
            {
                Start = CMTime.FromSeconds(start, 600),
                Duration = CMTime.FromSeconds(end - start, 600),
            };

            if (videoTracks.Length > 0)
            {
                if (!videoTrack.InsertTimeRange(range, videoTracks[0], cursor, out var vErr) || vErr != null)
                    throw new InvalidOperationException(vErr?.LocalizedDescription ?? "Could not insert video into the composition.");
                anyVideo = true;
                if (layer != null)
                    layer.SetTransform(CoverTransform(videoTracks[0], render, clip.Pan), cursor);
            }
            else if (media.Kind != MobileMediaKind.Image)
            {
                throw new InvalidOperationException($"{media.Name} has no video track AVFoundation can read.");
            }

            if (audioTracks.Length > 0 && audioTrack != null)
            {
                if (!audioTrack.InsertTimeRange(range, audioTracks[0], cursor, out var aErr) || aErr != null)
                    throw new InvalidOperationException(aErr?.LocalizedDescription ?? "Could not insert audio into the composition.");
            }

            cursor = CMTime.Add(cursor, range.Duration);
        }

        if (!anyVideo || composition.Duration.Seconds <= 0)
            throw new InvalidOperationException("The composition has no video to export.");

        if (project.Music != null && project.MediaOf(project.Music.MediaId) is { } music && File.Exists(music.Path))
        {
            var musicAsset = await LoadAssetAsync(music.Path);
            var musicTracks = await LoadTracksAsync(musicAsset, AVMediaTypes.Audio);
            if (musicTracks.Length > 0)
            {
                var musicComp = composition.AddMutableTrack(AVMediaTypes.Audio.GetConstant()!, 2);
                if (musicComp != null)
                {
                    var musicDur = await LoadDurationAsync(musicAsset);
                    double take = Math.Min(composition.Duration.Seconds, Math.Max(0.05, musicDur.Seconds));
                    var musicRange = new CMTimeRange { Start = CMTime.Zero, Duration = CMTime.FromSeconds(take, 600) };
                    musicComp.InsertTimeRange(musicRange, musicTracks[0], CMTime.Zero, out _);
                }
            }
        }

        if (File.Exists(outputPath)) File.Delete(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        progress?.Report(0.1);
        var preset = AVAssetExportSessionPreset.Preset1280x720.GetConstant()!;
        if (project.Vertical) preset = AVAssetExportSessionPreset.HighestQuality.GetConstant()!;
        using var exporter = new AVAssetExportSession(composition, preset)
            ?? throw new InvalidOperationException("Could not create an export session for this composition.");
        exporter.OutputUrl = NSUrl.FromFilename(outputPath);
        exporter.OutputFileType = AVFileTypes.Mpeg4.GetConstant()!;
        exporter.ShouldOptimizeForNetworkUse = true;
        exporter.VideoComposition = BurnComposition(project, composition, render);

        await ExportSessionAsync(exporter);
        if (exporter.Status != AVAssetExportSessionStatus.Completed)
        {
            var err = exporter.Error;
            string detail = err == null ? exporter.Status.ToString() : $"{err.LocalizedDescription} ({err.Code})";
            throw new InvalidOperationException("iOS export failed: " + detail);
        }
        if (!File.Exists(outputPath) || new FileInfo(outputPath).Length < 32)
            throw new InvalidOperationException("iOS export produced no file.");
        progress?.Report(1);
    }

    private static partial async Task SaveToLibraryNativeAsync(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException("Export the video before saving it to Photos.");

        var auth = new TaskCompletionSource<Photos.PHAuthorizationStatus>();
        Photos.PHPhotoLibrary.RequestAuthorization(Photos.PHAccessLevel.AddOnly, s => auth.TrySetResult(s));
        var status = await auth.Task;
        if (status != Photos.PHAuthorizationStatus.Authorized && status != Photos.PHAuthorizationStatus.Limited)
            throw new InvalidOperationException("Photos access is required to save the export. You can still use Share.");

        var tcs = new TaskCompletionSource();
        Photos.PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(() =>
        {
            Photos.PHAssetChangeRequest.FromVideo(NSUrl.FromFilename(path));
        }, (ok, err) =>
        {
            if (ok) tcs.TrySetResult();
            else tcs.TrySetException(new InvalidOperationException(err?.LocalizedDescription ?? "Could not save to Photos"));
        });
        await tcs.Task;
    }

    internal static async Task<AVUrlAsset> LoadAssetAsync(string path)
    {
        var url = NSUrl.FromFilename(path);
        var asset = new AVUrlAsset(url, new NSDictionary(AVUrlAsset.PreferPreciseDurationAndTimingKey, NSNumber.FromBoolean(true)));
        await LoadKeysAsync(asset, "tracks", "duration", "playable");
        return asset;
    }

    internal static async Task<AVAssetTrack[]> LoadTracksAsync(AVAsset asset, AVMediaTypes type)
    {
        await LoadKeysAsync(asset, "tracks");
        try
        {
            var loaded = await asset.LoadTracksWithMediaTypeAsync(type.GetConstant()!);
            if (loaded != null)
            {
                var tracks = new AVAssetTrack[loaded.Count];
                for (nuint i = 0; i < loaded.Count; i++)
                    tracks[i] = loaded.GetItem<AVAssetTrack>(i)!;
                return tracks;
            }
        }
        catch (Exception)
        {
            // Older bindings: fall back after the tracks key is loaded.
        }
#pragma warning disable CA1422
        return asset.TracksWithMediaType(type.GetConstant()!) ?? Array.Empty<AVAssetTrack>();
#pragma warning restore CA1422
    }

    static async Task<CMTime> LoadDurationAsync(AVAsset asset)
    {
        await LoadKeysAsync(asset, "duration");
        return asset.Duration;
    }

    static Task LoadKeysAsync(AVAsset asset, params string[] keys)
    {
        var tcs = new TaskCompletionSource();
        asset.LoadValuesAsynchronously(keys, () =>
        {
            foreach (var key in keys)
            {
                var status = asset.StatusOfValue(key, out var error);
                if (status == AVKeyValueStatus.Failed)
                {
                    tcs.TrySetException(new InvalidOperationException(error?.LocalizedDescription ?? "Could not load " + key));
                    return;
                }
            }
            tcs.TrySetResult();
        });
        return tcs.Task;
    }

    static Task ExportSessionAsync(AVAssetExportSession exporter)
    {
        var tcs = new TaskCompletionSource();
        exporter.ExportAsynchronously(() => tcs.TrySetResult());
        return tcs.Task;
    }

    static AVMutableVideoComposition BurnComposition(MobileProject project, AVMutableComposition composition, CGSize render)
    {
        var videoComposition = AVMutableVideoComposition.GetVideoComposition(composition, request =>
        {
            try
            {
                double pan = MobileTimeline.At(project, request.CompositionTime.Seconds)?.clip.Pan ?? 0;
                var frame = FitFrame(request.SourceImage, render, pan);
                if (!string.IsNullOrWhiteSpace(project.VEffectJson))
                    frame = CompositeVEffect(project, frame, request.CompositionTime.Seconds, render) ?? frame;
                var overlay = OverlayImage(project, request.CompositionTime.Seconds, render);
                if (overlay != null)
                    frame = overlay.CreateByCompositingOverImage(frame);
                request.Finish(frame, null);
            }
            catch (Exception ex)
            {
                request.Finish(new NSError(new NSString("CutPro.Mobile"), 1, new NSDictionary(NSError.LocalizedDescriptionKey, new NSString(ex.Message))));
            }
        });
        videoComposition.RenderSize = render;
        videoComposition.FrameDuration = new CMTime(1, (int)Math.Max(1, Math.Round(project.Fps)));
        return videoComposition;
    }

    static CIImage? CompositeVEffect(MobileProject project, CIImage frame, double time, CGSize render)
    {
        try
        {
            var doc = VEffectIo.Read(project.VEffectJson!);
            string? clip = project.Clips.Select(c => project.MediaOf(c)?.Path).FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));
            if (clip == null) return frame;
            var compositor = new VEffectCompositor(new FfmpegFrameSource(), new Dictionary<string, string> { ["clip"] = clip });
            using var bmp = compositor.Render(doc, time, (int)render.Width, (int)render.Height);
            using var image = SKImage.FromBitmap(bmp);
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            using var ns = NSData.FromArray(data.ToArray());
            return CIImage.FromData(ns);
        }
        catch
        {
            return frame;
        }
    }

    static CIImage FitFrame(CIImage source, CGSize render, double pan)
    {
        var extent = source.Extent;
        if (extent.Width < 2 || extent.Height < 2) return source;
        nfloat scale = (nfloat)Math.Max(render.Width / extent.Width, render.Height / extent.Height);
        var scaled = source.ImageByApplyingTransform(CGAffineTransform.MakeScale(scale, scale));
        var box = scaled.Extent;
        nfloat maxX = (nfloat)Math.Max(0, box.Width - render.Width);
        nfloat x = box.X + maxX * (nfloat)(0.5 + pan / 200.0);
        var crop = new CGRect(
            x,
            box.Y + (box.Height - render.Height) / 2,
            render.Width,
            render.Height);
        return scaled.ImageByCroppingToRect(crop)
            .ImageByApplyingTransform(CGAffineTransform.MakeTranslation(-crop.X, -crop.Y));
    }

    static CIImage? OverlayImage(MobileProject project, double time, CGSize render)
    {
        var lines = new List<(string text, bool title, bool gold)>();
        foreach (var title in project.Titles)
        {
            if (time >= title.Start && time < title.Start + title.Duration && !string.IsNullOrWhiteSpace(title.Text))
                lines.Add((title.Text, title.Role != "caption", true));
        }
        if (project.BurnCaptions)
        {
            foreach (var cap in project.Captions)
            {
                if (time >= cap.Start && time < cap.End && !string.IsNullOrWhiteSpace(cap.Text))
                    lines.Add((cap.Text, false, false));
            }
        }
        if (lines.Count == 0) return null;

        UIImage? image = null;
        void Draw()
        {
            var format = new UIGraphicsImageRendererFormat { Opaque = false, Scale = 1 };
            var renderer = new UIGraphicsImageRenderer(render, format);
            image = renderer.CreateImage(_ =>
            {
                foreach (var line in lines)
                {
                    nfloat height = line.title ? 90 : 120;
                    // Same placement as the editor preview and the mockup: title at 12% of height, captions at 62%.
                    nfloat y = render.Height * (nfloat)(line.title ? OverlayLayout.TitleTop : OverlayLayout.CaptionTop);
                    var style = new NSMutableParagraphStyle { Alignment = UITextAlignment.Center };
                    var attrs = new UIStringAttributes
                    {
                        Font = UIFont.BoldSystemFontOfSize(line.title ? 52 : 44),
                        ForegroundColor = line.gold ? UIColor.FromRGB(0.94f, 0.82f, 0.35f) : UIColor.White,
                        ParagraphStyle = style,
                    };
                    new NSString(line.text).DrawString(new CGRect(36, y, render.Width - 72, height), attrs);
                }
            });
        }
        if (NSThread.Current.IsMainThread)
            Draw();
        else
            DispatchQueue.MainQueue.DispatchSync(Draw);

        if (image?.CGImage == null) return null;
        return CIImage.FromCGImage(image.CGImage);
    }

    static CGAffineTransform CoverTransform(AVAssetTrack track, CGSize render, double pan)
    {
        var size = track.NaturalSize;
        var preferred = track.PreferredTransform;
        var transformed = CGRect.Empty;
        transformed.Size = size;
        transformed = preferred.TransformRect(transformed);
        double srcW = Math.Abs(transformed.Width);
        double srcH = Math.Abs(transformed.Height);
        if (srcW < 2 || srcH < 2) { srcW = Math.Max(2, size.Width); srcH = Math.Max(2, size.Height); }
        double scale = Math.Max(render.Width / srcW, render.Height / srcH);
        double scaledW = srcW * scale, scaledH = srcH * scale;
        double maxX = Math.Max(0, scaledW - render.Width);
        double x = -maxX * (0.5 + pan / 200.0);
        double y = -(scaledH - render.Height) / 2.0;
        var t = CGAffineTransform.MakeScale((nfloat)scale, (nfloat)scale);
        t = CGAffineTransform.Translate(t, (nfloat)x, (nfloat)y);
        return CGAffineTransform.Multiply(preferred, t);
    }
}
