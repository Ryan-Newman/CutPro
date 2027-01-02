using Foundation;
using PhotosUI;
using UIKit;

namespace CutPro.Mobile;

public static partial class VideoImport
{
    private static partial Task<string?> PickLibraryNativeAsync() => PickWithPhotoLibraryAsync();

    static Task<string?> PickWithPhotoLibraryAsync()
    {
        var done = new TaskCompletionSource<string?>();
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var config = new PHPickerConfiguration
            {
                Filter = PHPickerFilter.VideosFilter,
                SelectionLimit = 1,
                PreferredAssetRepresentationMode = PHPickerConfigurationAssetRepresentationMode.Current,
            };
            var picker = new PHPickerViewController(config);
            var bridge = new PickerBridge(done);
            picker.Delegate = bridge;
            bridge.KeepAlive = bridge;
            var host = Platform.GetCurrentUIViewController();
            if (host == null)
            {
                done.TrySetResult(null);
                return;
            }
            host.PresentViewController(picker, true, null);
        });
        return done.Task;
    }

    sealed class PickerBridge : PHPickerViewControllerDelegate
    {
        readonly TaskCompletionSource<string?> done;
        public PickerBridge? KeepAlive;
        public PickerBridge(TaskCompletionSource<string?> done) => this.done = done;

        public override void DidFinishPicking(PHPickerViewController picker, PHPickerResult[] results)
        {
            picker.DismissViewController(true, null);
            var provider = results.FirstOrDefault()?.ItemProvider;
            if (provider == null || !provider.HasItemConformingTo("public.movie"))
            {
                done.TrySetResult(null);
                KeepAlive = null;
                return;
            }
            provider.LoadFileRepresentation("public.movie", (url, error) =>
            {
                try
                {
                    if (url == null || error != null)
                    {
                        done.TrySetResult(null);
                        return;
                    }
                    string ext = Path.GetExtension(url.Path);
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".mov";
                    string dest = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + ext);
                    File.Copy(url.Path!, dest, true);
                    done.TrySetResult(dest);
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                }
                finally { KeepAlive = null; }
            });
        }
    }
}
