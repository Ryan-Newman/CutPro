using Android.Content;
using Android.Graphics;
using Android.Provider;
using Android.Text;
using CutPro;
using AndroidX.Media3.Common;
using AndroidX.Media3.Effect;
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
                var compositionBuilder = new Composition.Builder(sequence);
                var overlay = BuildOverlay(project);
                var videoEffects = new List<AndroidX.Media3.Common.IEffect>
                {
                    Presentation.CreateForWidthAndHeight(project.OutWidth, project.OutHeight, Presentation.LayoutScaleToFit),
                };
                if (overlay != null) videoEffects.Add(overlay);
                var effects = new Effects(new List<AndroidX.Media3.Common.Audio.IAudioProcessor>(), videoEffects);
                compositionBuilder.SetEffects(effects);
                var composition = compositionBuilder.Build();
                var transformer = new Transformer.Builder(context).AddListener(new Listener(tcs, progress)).Build();
                transformer.Start(composition, outputPath);
            }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return tcs.Task;
    }

    static OverlayEffect? BuildOverlay(MobileProject project)
    {
        var overlays = new List<TextureOverlay>();
        foreach (var title in project.Titles)
            overlays.Add(new TimedTextOverlay(title.Text, title.Start, title.Start + title.Duration, title: title.Role != "caption", project.OutWidth, project.OutHeight));
        if (project.BurnCaptions)
        {
            foreach (var cap in project.Captions)
                overlays.Add(new TimedTextOverlay(cap.Text, cap.Start, cap.End, title: false, project.OutWidth, project.OutHeight));
        }
        if (overlays.Count == 0) return null;
        return new OverlayEffect(overlays);
    }

    /// <summary>Draws one title or caption onto the exported frame while its time range is active.</summary>
    sealed class TimedTextOverlay : BitmapOverlay
    {
        readonly string text;
        readonly long startUs;
        readonly long endUs;
        readonly bool title;
        readonly int width;
        readonly int height;
        readonly Bitmap blank = Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888!)!;

        public TimedTextOverlay(string text, double start, double end, bool title, int width, int height)
        {
            this.text = text ?? "";
            startUs = (long)(Math.Max(0, start) * 1_000_000);
            endUs = (long)(Math.Max(start + 0.05, end) * 1_000_000);
            this.title = title;
            this.width = Math.Max(2, width);
            this.height = Math.Max(2, height);
        }

        public override Bitmap GetBitmap(long presentationTimeUs)
        {
            if (presentationTimeUs < startUs || presentationTimeUs > endUs || text.Length == 0)
                return blank;
            int w = width, h = height;
            var bmp = Bitmap.CreateBitmap(w, h, Bitmap.Config.Argb8888!)!;
            using var canvas = new Canvas(bmp);
            using var paint = new Android.Graphics.Paint { AntiAlias = true, Color = title ? Android.Graphics.Color.ParseColor("#F0D05A") : Android.Graphics.Color.White, TextSize = title ? 64 : 56 };
            paint.SetTypeface(Typeface.DefaultBold);
            paint.TextAlign = Android.Graphics.Paint.Align.Center;
            paint.SetShadowLayer(6, 0, 2, Android.Graphics.Color.Black);
            float top = h * (title ? (float)OverlayLayout.TitleTop : (float)OverlayLayout.CaptionTop);
            canvas.DrawText(text, w / 2f, top - paint.Ascent(), paint);
            return bmp;
        }
    }

    private static partial Task SaveToLibraryNativeAsync(string path)
    {
        try
        {
            var values = new ContentValues();
            values.Put(MediaStore.Video.Media.InterfaceConsts.DisplayName, System.IO.Path.GetFileName(path));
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
