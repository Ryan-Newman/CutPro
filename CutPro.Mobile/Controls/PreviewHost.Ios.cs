#if IOS
using AVFoundation;
using AVKit;
using CoreMedia;
using Foundation;
using UIKit;

namespace CutPro.Mobile;

public sealed partial class PreviewHost
{
    AVPlayer? player;
    AVPlayerViewController? controller;

    public partial void AttachNative(string path, double seconds, bool playing)
    {
        player?.Pause();
        player = new AVPlayer(NSUrl.FromFilename(path));
        controller = new AVPlayerViewController { Player = player, ShowsPlaybackControls = false };
        ApplyFillNative();
        surface.HandlerChanged += OnHandler;
        surface.Content = new ContentView(); // placeholder; native view attached below
        if (surface.Handler?.PlatformView is UIView host)
            Embed(host);
        SeekNative(seconds);
        if (playing) player.Play();
    }

    void OnHandler(object? sender, EventArgs e)
    {
        if (surface.Handler?.PlatformView is UIView host) Embed(host);
    }

    void Embed(UIView host)
    {
        if (controller?.View == null) return;
        controller.View.Frame = host.Bounds;
        controller.View.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        if (controller.View.Superview != host)
        {
            foreach (var sub in host.Subviews) sub.RemoveFromSuperview();
            host.AddSubview(controller.View);
        }
    }

    public partial void EmbedNative()
    {
        if (surface.Handler?.PlatformView is UIView host) Embed(host);
    }

    public partial void ShowPausedFrameNative(string path, double seconds) { }

    public partial void ApplyFillNative()
    {
        if (controller == null) return;
        controller.VideoGravity = FillFrame ? AVLayerVideoGravity.ResizeAspectFill : AVLayerVideoGravity.ResizeAspect;
    }

    public partial void PlayNative() => player?.Play();
    public partial void PauseNative() => player?.Pause();
    public partial void SeekNative(double seconds)
    {
        if (player == null) return;
        player.Seek(CMTime.FromSeconds(seconds, 600));
    }
    public partial double CurrentNative()
    {
        if (player == null) return -1;
        var t = player.CurrentTime;
        return t.IsInvalid || t.IsIndefinite ? -1 : t.Seconds;
    }
}
#endif
