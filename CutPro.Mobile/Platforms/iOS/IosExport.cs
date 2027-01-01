using AVFoundation;
using CoreAnimation;
using CoreGraphics;
using CoreMedia;
using CoreText;
using CutPro;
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

        var instruction = new AVMutableVideoCompositionInstruction
        {
            TimeRange = new CMTimeRange { Start = CMTime.Zero, Duration = composition.Duration },
        };
        if (layer != null)
            instruction.LayerInstructions = new AVVideoCompositionLayerInstruction[] { layer };

        var videoComposition = new AVMutableVideoComposition
        {
            RenderSize = render,
            FrameDuration = new CMTime(1, (int)Math.Max(1, Math.Round(project.Fps))),
            Instructions = new AVVideoCompositionInstruction[] { instruction },
        };

        progress?.Report(0.1);
        var preset = AVAssetExportSessionPreset.Preset1280x720.GetConstant()!;
        if (project.Vertical) preset = AVAssetExportSessionPreset.HighestQuality.GetConstant()!;
        using var exporter = new AVAssetExportSession(composition, preset)
            ?? throw new InvalidOperationException("Could not create an export session for this composition.");
        exporter.OutputUrl = NSUrl.FromFilename(outputPath);
        exporter.OutputFileType = AVFileTypes.Mpeg4.GetConstant()!;
        exporter.ShouldOptimizeForNetworkUse = true;
        BurnText(project, videoComposition, render);
        exporter.VideoComposition = videoComposition;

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

    static void BurnText(MobileProject project, AVMutableVideoComposition videoComposition, CGSize render)
    {
        var parent = new CALayer { Frame = new CGRect(0, 0, render.Width, render.Height) };
        var videoLayer = new CALayer { Frame = parent.Frame };
        parent.AddSublayer(videoLayer);

        foreach (var title in project.Titles)
            parent.AddSublayer(TextLayer(title.Text, title.Start, title.Start + title.Duration, render, title: title.Role != "caption", gold: true));

        if (project.BurnCaptions)
        {
            foreach (var cap in project.Captions)
                parent.AddSublayer(TextLayer(cap.Text, cap.Start, cap.End, render, title: false, gold: false));
        }

        videoComposition.AnimationTool = AVVideoCompositionCoreAnimationTool.FromLayer(parent, videoLayer);
    }

    static CALayer TextLayer(string text, double start, double end, CGSize render, bool title, bool gold)
    {
        // AVFoundation's animation tool uses a bottom-left origin.
        // Rasterize with UIKit so the export does not depend on CATextLayer drawing off-screen.
        nfloat height = title ? 90 : 120;
        nfloat y = title ? render.Height - height - 80 : 140;
        var size = new CGSize(render.Width - 72, height);
        var format = new UIGraphicsImageRendererFormat { Opaque = false, Scale = 2 };
        var renderer = new UIGraphicsImageRenderer(size, format);
        var image = renderer.CreateImage(_ =>
        {
            var style = new NSMutableParagraphStyle { Alignment = UITextAlignment.Center };
            var attrs = new UIStringAttributes
            {
                Font = UIFont.BoldSystemFontOfSize(title ? 52 : 44),
                ForegroundColor = gold ? UIColor.FromRGB(0.94f, 0.82f, 0.35f) : UIColor.White,
                ParagraphStyle = style,
            };
            new NSString(text ?? "").DrawString(new CGRect(0, 18, size.Width, size.Height - 18), attrs);
        });
        var layer = new CALayer
        {
            Contents = image.CGImage,
            Frame = new CGRect(36, y, size.Width, size.Height),
            ContentsGravity = CALayer.GravityResizeAspect,
            ContentsScale = 2,
            Opacity = 1,
        };
        layer.AddAnimation(OpacityAnim(start, end), "burn");
        return layer;
    }

    static CAAnimation OpacityAnim(double start, double end)
    {
        var show = CABasicAnimation.FromKeyPath("opacity");
        show.From = NSNumber.FromFloat(0);
        show.To = NSNumber.FromFloat(1);
        show.BeginTime = 1e-100 + Math.Max(0, start);
        show.Duration = 0.01;
        show.FillMode = CAFillMode.Forwards;
        show.RemovedOnCompletion = false;

        var hide = CABasicAnimation.FromKeyPath("opacity");
        hide.From = NSNumber.FromFloat(1);
        hide.To = NSNumber.FromFloat(0);
        hide.BeginTime = 1e-100 + Math.Max(start + 0.05, end);
        hide.Duration = 0.01;
        hide.FillMode = CAFillMode.Forwards;
        hide.RemovedOnCompletion = false;

        var group = new CAAnimationGroup
        {
            Animations = new[] { show, hide },
            Duration = Math.Max(end, start) + 1,
            BeginTime = 1e-100,
            FillMode = CAFillMode.Forwards,
            RemovedOnCompletion = false,
        };
        return group;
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
