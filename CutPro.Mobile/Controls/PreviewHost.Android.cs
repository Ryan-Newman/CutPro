#if ANDROID
using Android.Views;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;

namespace CutPro.Mobile;

public sealed partial class PreviewHost
{
    IExoPlayer? exo;
    PlayerView? view;
    bool handlerHooked;
    bool wantPlay;
    bool primed;
    double pendingSeek;
    PlayerListener? listener;

    public partial void AttachNative(string path, double seconds, bool playing)
    {
        Release();
        wantPlay = playing;
        primed = false;
        pendingSeek = seconds;
        var ctx = Platform.CurrentActivity ?? Android.App.Application.Context;
        exo = new ExoPlayerBuilder(ctx).Build();
        view = InflatePlayer(ctx);
        view.UseController = false;
        view.SetShutterBackgroundColor(Android.Graphics.Color.Transparent);
        view.SetBackgroundColor(Android.Graphics.Color.Transparent);
        view.Player = exo;
        listener = new PlayerListener(this);
        exo.AddListener(listener);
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
        // Render the seeked frame even when the editor is paused.
        exo.PlayWhenReady = true;
        if (!playing)
            surface.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(1200), () =>
            {
                if (!wantPlay) exo?.Pause();
            });
    }

    static PlayerView InflatePlayer(Android.Content.Context ctx)
    {
        try
        {
            var inflated = LayoutInflater.From(ctx)?.Inflate(Resource.Layout.preview_player, null);
            if (inflated is PlayerView player) return player;
        }
        catch
        {
            // Fall through to the default SurfaceView player if the layout is missing.
        }
        return new PlayerView(ctx) { UseController = false };
    }

    public partial void EmbedNative() => Embed();

    void Embed()
    {
        if (view == null) return;
        // Rebuild re-parents PreviewHost. Adding PlayerView while it still belongs
        // to the previous handler throws IllegalStateException and kills the process.
        if (view.Parent is ViewGroup oldParent)
            oldParent.RemoveView(view);
        if (surface.Handler?.PlatformView is ViewGroup group)
        {
            if (view.Parent != group)
            {
                group.RemoveAllViews();
                group.AddView(view, new ViewGroup.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.MatchParent));
            }
            view.RequestLayout();
            group.RequestLayout();
        }
    }

    public partial void PlayNative()
    {
        wantPlay = true;
        exo?.Play();
    }

    public partial void PauseNative()
    {
        wantPlay = false;
        exo?.Pause();
    }

    public partial void SeekNative(double seconds)
    {
        pendingSeek = seconds;
        exo?.SeekTo((long)(seconds * 1000));
    }

    public partial double CurrentNative() => exo == null ? -1 : exo.CurrentPosition / 1000.0;

    void OnReady()
    {
        Embed();
        if (exo == null || primed) return;
        primed = true;
        exo.SeekTo((long)(pendingSeek * 1000));
        exo.PlayWhenReady = true;
    }

    void OnFirstFrame()
    {
        Embed();
        if (!wantPlay) exo?.Pause();
    }

    void Release()
    {
        if (exo != null && listener != null)
            exo.RemoveListener(listener);
        listener = null;
        if (view != null)
        {
            view.Player = null;
            if (view.Parent is ViewGroup oldParent)
                oldParent.RemoveView(view);
            view = null;
        }
        exo?.Release();
        exo = null;
    }

    sealed class PlayerListener : Java.Lang.Object, IPlayerListener
    {
        readonly PreviewHost host;
        public PlayerListener(PreviewHost host) => this.host = host;
        public void OnPlaybackStateChanged(int playbackState)
        {
            if (playbackState == 3) // Player.STATE_READY
                MainThread.BeginInvokeOnMainThread(host.OnReady);
        }
        public void OnRenderedFirstFrame() =>
            MainThread.BeginInvokeOnMainThread(host.OnFirstFrame);
    }
}
#endif
