using AVFoundation;
using CoreMedia;
using CutPro;
using Foundation;
using Photos;

namespace CutPro.Mobile;

/// <summary>iOS export via AVMutableComposition. Titles/captions burn-in is a follow-up using Core Animation layers.</summary>
public static partial class PlatformExport
{
    private static partial Task ExportNativeAsync(MobileProject project, string outputPath, IProgress<double>? progress)
    {
        var tcs = new TaskCompletionSource();
        try
        {
            var composition = new AVMutableComposition();
            var videoTrack = composition.AddMutableTrack(AVMediaTypes.Video.GetConstant()!, 0);
            var audioTrack = composition.AddMutableTrack(AVMediaTypes.Audio.GetConstant()!, 0);
            var cursor = CMTime.Zero;
            foreach (var clip in project.Clips)
            {
                var media = project.MediaOf(clip) ?? throw new InvalidOperationException("Missing media");
                var asset = AVAsset.FromUrl(NSUrl.FromFilename(media.Path));
                var range = new CMTimeRange
                {
                    Start = CMTime.FromSeconds(clip.SourceIn, 600),
                    Duration = CMTime.FromSeconds(clip.Duration, 600),
                };
                var v = asset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()!).FirstOrDefault();
                if (v != null && videoTrack != null) videoTrack.InsertTimeRange(range, v, cursor, out _);
                var a = asset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()!).FirstOrDefault();
                if (a != null && audioTrack != null) audioTrack.InsertTimeRange(range, a, cursor, out _);
                cursor = CMTime.Add(cursor, range.Duration);
            }
            if (File.Exists(outputPath)) File.Delete(outputPath);
            var exporter = new AVAssetExportSession(composition, AVAssetExportSession.PresetHighestQuality)
            {
                OutputUrl = NSUrl.FromFilename(outputPath),
                OutputFileType = AVFileTypes.Mpeg4.GetConstant()!,
                ShouldOptimizeForNetworkUse = true,
            };
            progress?.Report(0.1);
            exporter.ExportAsynchronously(() =>
            {
                if (exporter.Status == AVAssetExportSessionStatus.Completed)
                {
                    progress?.Report(1);
                    tcs.TrySetResult();
                }
                else tcs.TrySetException(new InvalidOperationException(exporter.Error?.LocalizedDescription ?? "iOS export failed"));
            });
        }
        catch (Exception ex) { tcs.TrySetException(ex); }
        return tcs.Task;
    }

    private static partial Task SaveToLibraryNativeAsync(string path)
    {
        var tcs = new TaskCompletionSource();
        PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(() =>
        {
            PHAssetChangeRequest.FromVideo(NSUrl.FromFilename(path));
        }, (ok, err) =>
        {
            if (ok) tcs.TrySetResult();
            else tcs.TrySetException(new InvalidOperationException(err?.LocalizedDescription ?? "Could not save to Photos"));
        });
        return tcs.Task;
    }
}
