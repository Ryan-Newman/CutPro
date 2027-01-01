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
    bool sawFrame;
    double pendingSeek;
    PlayerListener? listener;

    public partial void AttachNative(string path, double seconds, bool playing)
    {
        Release();
        wantPlay = playing;
        primed = false;
        sawFrame = false;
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
        // A paused ExoPlayer will not draw onto a surface that attaches later.
        // Keep decoding until the first frame is on screen, then pause if the editor is paused.
        exo.PlayWhenReady = true;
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

    public partial void ApplyFillNative()
    {
        if (view == null) return;
        view.ResizeMode = FillFrame ? 4 : 0; // 4 = zoom/fill, 0 = fit
    }

    void Embed()
    {
        if (view == null) return;
        var group = HostGroup();
        if (group == null) return;
        // Rebuild re-parents PreviewHost. Adding PlayerView while it still belongs
        // to the previous handler throws IllegalStateException and kills the process.
        // Leave it attached when it is already in the current host, or the TextureView
        // surface is destroyed and the decoder never delivers a first frame.
        if (view.Parent != group)
        {
            if (view.Parent is ViewGroup oldParent)
                oldParent.RemoveView(view);
            // Only clear the preview surface. The PreviewHost grid also owns the title and caption views.
            if (surface.Handler?.PlatformView == group)
                group.RemoveAllViews();
            group.AddView(view, new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent));
        }
        // Logcat showed PlayerView laid out at 0,0-0,0. Size it from the preview host after layout.
        group.Post(() => SizePlayer(group));
    }

    ViewGroup? HostGroup()
    {
        if (surface.Handler?.PlatformView is ViewGroup surfaceGroup && surfaceGroup.Width > 1 && surfaceGroup.Height > 1)
            return surfaceGroup;
        if (Handler?.PlatformView is ViewGroup host && host.Width > 1 && host.Height > 1)
            return host;
        return surface.Handler?.PlatformView as ViewGroup ?? Handler?.PlatformView as ViewGroup;
    }

    void SizePlayer(ViewGroup group)
    {
        if (view == null) return;
        int w = group.Width;
        int h = group.Height;
        if (w < 2 || h < 2)
        {
            float density = group.Resources?.DisplayMetrics?.Density ?? 1f;
            w = (int)Math.Max(2, Math.Round(Math.Max(Width, surface.Width) * density));
            h = (int)Math.Max(2, Math.Round(Math.Max(Height, surface.Height) * density));
        }
        if (w < 2 || h < 2) return;
        if (view.LayoutParameters == null || view.LayoutParameters.Width != w || view.LayoutParameters.Height != h)
            view.LayoutParameters = new ViewGroup.LayoutParams(w, h);
        if (view.Parent != group)
        {
            if (view.Parent is ViewGroup oldParent) oldParent.RemoveView(view);
            group.AddView(view, new ViewGroup.LayoutParams(w, h));
        }
        // MAUI's ContentViewGroup does not layout a PlayerView added beside its own children.
        int widthSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(w, MeasureSpecMode.Exactly);
        int heightSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(h, MeasureSpecMode.Exactly);
        view.Measure(widthSpec, heightSpec);
        view.Layout(0, 0, w, h);
        var surfaceView = view.VideoSurfaceView;
        if (surfaceView != null)
        {
            surfaceView.Measure(widthSpec, heightSpec);
            surfaceView.Layout(0, 0, w, h);
        }
        if (exo != null && !sawFrame)
            exo.PlayWhenReady = true;
        try
        {
            File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "preview-debug.txt"),
                $"host={Width:0}x{Height:0} surface={surface.Width:0}x{surface.Height:0} group={group.Width}x{group.Height} player={view.Width}x{view.Height} video={surfaceView?.GetType().Name} {surfaceView?.Width}x{surfaceView?.Height} parent={view.Parent?.GetType().Name} frame={sawFrame} play={exo?.PlayWhenReady}");
        }
        catch { }
    }

    public partial void PlayNative()
    {
        wantPlay = true;
        fallback.IsVisible = false;
        surface.IsVisible = true;
        exo?.Play();
    }

    public partial void PauseNative()
    {
        wantPlay = false;
        if (sawFrame) exo?.Pause();
        if (loaded != null) ShowPausedFrameNative(loaded, pendingSeek);
    }

    public partial void ShowPausedFrameNative(string path, double seconds)
    {
        try
        {
            Android.Graphics.Bitmap? bmp = null;
            if (view?.VideoSurfaceView is Android.Views.TextureView texture && texture.IsAvailable)
                bmp = texture.Bitmap;
            if (bmp == null || IsNearlyBlack(bmp))
            {
                bmp?.Dispose();
                using var retriever = new Android.Media.MediaMetadataRetriever();
                retriever.SetDataSource(path);
                bmp = retriever.GetFrameAtTime((long)(seconds * 1_000_000), Android.Media.Option.Closest);
            }
            if (bmp == null) return;
            string dest = Path.Combine(FileSystem.CacheDirectory, "preview-paused.png");
            using (var fs = File.Create(dest))
                bmp.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 90, fs);
            bmp.Dispose();
            fallback.Source = ImageSource.FromFile(dest);
            fallback.IsVisible = true;
        }
        catch
        {
            // Live playback can still start even if the paused frame cannot be drawn.
        }
    }

    static bool IsNearlyBlack(Android.Graphics.Bitmap bmp)
    {
        int w = Math.Max(1, bmp.Width), h = Math.Max(1, bmp.Height);
        int pixel = bmp.GetPixel(w / 2, h / 2);
        int r = (pixel >> 16) & 0xff, g = (pixel >> 8) & 0xff, b = pixel & 0xff;
        return r + g + b < 24;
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
        sawFrame = true;
        if (!wantPlay)
        {
            exo?.Pause();
            if (loaded != null) ShowPausedFrameNative(loaded, pendingSeek);
        }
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
