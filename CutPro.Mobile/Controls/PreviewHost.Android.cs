#if ANDROID
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;

namespace CutPro.Mobile;

public sealed partial class PreviewHost
{
    IExoPlayer? exo;
    PlayerView? view;
    bool handlerHooked;

    public partial void AttachNative(string path, double seconds, bool playing)
    {
        Release();
        var ctx = Platform.CurrentActivity ?? Android.App.Application.Context;
        exo = new ExoPlayerBuilder(ctx).Build();
        view = new PlayerView(ctx) { UseController = false };
        view.Player = exo;
        if (!handlerHooked)
        {
            handlerHooked = true;
            surface.HandlerChanged += (_, _) => Embed();
            surface.SizeChanged += (_, _) => Embed();
            HandlerChanged += (_, _) => Embed();
        }
        Embed();
        MainThread.BeginInvokeOnMainThread(Embed);
        surface.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), Embed);
        surface.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400), Embed);
        exo.SetMediaItem(MediaItem.FromUri(Android.Net.Uri.FromFile(new Java.IO.File(path))));
        exo.Prepare();
        exo.SeekTo((long)(seconds * 1000));
        if (playing) exo.Play();
    }

    void Embed()
    {
        if (view == null) return;
        // Rebuild re-parents PreviewHost. Adding PlayerView while it still belongs
        // to the previous handler throws IllegalStateException and kills the process.
        if (view.Parent is Android.Views.ViewGroup oldParent)
            oldParent.RemoveView(view);
        if (surface.Handler?.PlatformView is Android.Views.ViewGroup group)
        {
            group.RemoveAllViews();
            group.AddView(view, new Android.Views.ViewGroup.LayoutParams(
                Android.Views.ViewGroup.LayoutParams.MatchParent,
                Android.Views.ViewGroup.LayoutParams.MatchParent));
            view.RequestLayout();
            group.RequestLayout();
        }
    }

    public partial void PlayNative() => exo?.Play();
    public partial void PauseNative() => exo?.Pause();
    public partial void SeekNative(double seconds) => exo?.SeekTo((long)(seconds * 1000));
    public partial double CurrentNative() => exo == null ? -1 : exo.CurrentPosition / 1000.0;

    void Release()
    {
        if (view != null)
        {
            view.Player = null;
            if (view.Parent is Android.Views.ViewGroup oldParent)
                oldParent.RemoveView(view);
            view = null;
        }
        exo?.Release();
        exo = null;
    }
}
#endif
