#if ANDROID
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;

namespace CutPro.Mobile;

public sealed partial class PreviewHost
{
    IExoPlayer? exo;
    PlayerView? view;

    public partial void AttachNative(string path, double seconds, bool playing)
    {
        Release();
        var ctx = Platform.CurrentActivity ?? Android.App.Application.Context;
        exo = new ExoPlayerBuilder(ctx).Build();
        view = new PlayerView(ctx) { UseController = false };
        view.Player = exo;
        surface.HandlerChanged += (_, _) => Embed();
        Embed();
        exo.SetMediaItem(MediaItem.FromUri(Android.Net.Uri.FromFile(new Java.IO.File(path))));
        exo.Prepare();
        exo.SeekTo((long)(seconds * 1000));
        if (playing) exo.Play();
    }

    void Embed()
    {
        if (view == null) return;
        if (surface.Handler?.PlatformView is Android.Views.ViewGroup group)
        {
            group.RemoveAllViews();
            group.AddView(view, new Android.Views.ViewGroup.LayoutParams(
                Android.Views.ViewGroup.LayoutParams.MatchParent,
                Android.Views.ViewGroup.LayoutParams.MatchParent));
        }
    }

    public partial void PlayNative() => exo?.Play();
    public partial void PauseNative() => exo?.Pause();
    public partial void SeekNative(double seconds) => exo?.SeekTo((long)(seconds * 1000));
    public partial double CurrentNative() => exo == null ? -1 : exo.CurrentPosition / 1000.0;

    void Release()
    {
        exo?.Release();
        exo = null;
        view = null;
    }
}
#endif
