using Android.App;
using Android.Content;
using Android.Provider;

namespace CutPro.Mobile;

public static partial class VideoImport
{
    const int RequestCode = 7102;
    static TaskCompletionSource<string?>? pending;

    private static partial Task<string?> PickLibraryNativeAsync()
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("The video picker needs the current screen.");
        pending = new TaskCompletionSource<string?>();
        Intent intent;
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            intent = new Intent(MediaStore.ActionPickImages);
            intent.SetType("video/*");
        }
        else
        {
            intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("video/*");
        }
        activity.StartActivityForResult(intent, RequestCode);
        return pending.Task;
    }

    public static void OnPickerResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != RequestCode || pending == null) return;
        var tcs = pending;
        pending = null;
        if (resultCode != Result.Ok || data?.Data == null)
        {
            tcs.TrySetResult(null);
            return;
        }
        try
        {
            var uri = data.Data;
            var resolver = Android.App.Application.Context.ContentResolver!;
            string name = QueryName(resolver, uri) ?? "video.mp4";
            string dest = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(name));
            using var src = resolver.OpenInputStream(uri) ?? throw new InvalidOperationException("Could not open the selected video.");
            using var dst = File.Create(dest);
            src.CopyTo(dst);
            tcs.TrySetResult(dest);
        }
        catch (Exception ex)
        {
            tcs.TrySetException(ex);
        }
    }

    static string? QueryName(Android.Content.ContentResolver resolver, Android.Net.Uri uri)
    {
        using var cursor = resolver.Query(uri, new[] { Android.Provider.OpenableColumns.DisplayName }, null, null, null);
        if (cursor == null || !cursor.MoveToFirst()) return null;
        int index = cursor.GetColumnIndex(Android.Provider.OpenableColumns.DisplayName);
        return index >= 0 ? cursor.GetString(index) : null;
    }
}
