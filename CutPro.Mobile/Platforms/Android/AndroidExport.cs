using Android.Content;
using Android.Provider;
using CutPro;
using AndroidX.Media3.Common;
using AndroidX.Media3.Transformer;

namespace CutPro.Mobile;

public static partial class PlatformExport
{
    private static partial Task ExportNativeAsync(MobileProject project, string outputPath, IProgress<double>? progress)
    {
        var tcs = new TaskCompletionSource();
        var context = Android.App.Application.Context;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var items = new List<EditedMediaItem>();
                foreach (var clip in project.Clips)
                {
                    var media = project.MediaOf(clip) ?? throw new InvalidOperationException("Missing media");
                    var item = new MediaItem.Builder()
                        .SetUri(Android.Net.Uri.FromFile(new Java.IO.File(media.Path)))
                        .SetClippingConfiguration(new MediaItem.ClippingConfiguration.Builder()
                            .SetStartPositionMs((long)(clip.SourceIn * 1000))
                            .SetEndPositionMs((long)(clip.SourceOut * 1000))
                            .Build())
                        .Build();
                    var edited = new EditedMediaItem.Builder(item!).Build();
                    if (edited != null) items.Add(edited);
                }
                var sequence = new EditedMediaItemSequence.Builder(items).Build();
                var composition = new Composition.Builder(sequence).Build();
                var transformer = new Transformer.Builder(context).AddListener(new Listener(tcs, progress)).Build();
                transformer.Start(composition, outputPath);
            }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return tcs.Task;
    }

    private static partial Task SaveToLibraryNativeAsync(string path)
    {
        try
        {
            var values = new ContentValues();
            values.Put(MediaStore.Video.Media.InterfaceConsts.DisplayName, Path.GetFileName(path));
            values.Put(MediaStore.Video.Media.InterfaceConsts.MimeType, "video/mp4");
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
                values.Put(MediaStore.Video.Media.InterfaceConsts.RelativePath, "Movies/V-Edit");
            var resolver = Android.App.Application.Context.ContentResolver!;
            var uri = resolver.Insert(MediaStore.Video.Media.ExternalContentUri!, values);
            if (uri == null) return Task.CompletedTask;
            using var input = File.OpenRead(path);
            using var output = resolver.OpenOutputStream(uri)!;
            input.CopyTo(output);
        }
        catch
        {
            // Sharing still works if gallery insert is denied.
        }
        return Task.CompletedTask;
    }

    sealed class Listener : Java.Lang.Object, Transformer.IListener
    {
        readonly TaskCompletionSource tcs;
        readonly IProgress<double>? progress;
        public Listener(TaskCompletionSource tcs, IProgress<double>? progress) { this.tcs = tcs; this.progress = progress; }
        public void OnCompleted(Composition? composition, ExportResult? exportResult)
        {
            progress?.Report(1);
            tcs.TrySetResult();
        }
        public void OnError(Composition? composition, ExportResult? exportResult, ExportException? exception) =>
            tcs.TrySetException(new InvalidOperationException(exception?.Message ?? "Android export failed"));
    }
}
