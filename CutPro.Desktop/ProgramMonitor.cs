using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Program monitor. Decoded frames land in a <see cref="WriteableBitmap"/>; with no media it keeps the layout placeholder.</summary>
sealed class ProgramMonitor : Panel
{
    readonly EditSession session;
    readonly PlaybackEngine playback;
    readonly Image image = new() { Stretch = Avalonia.Media.Stretch.Uniform };
    readonly Control fallback;
    WriteableBitmap? bitmap;
    string lastKey = "";
    int busy;

    public ProgramMonitor(EditSession session, PlaybackEngine playback, Control fallback)
    {
        this.session = session;
        this.playback = playback;
        this.fallback = fallback;
        Background = Avalonia.Media.Brushes.Black;
        Children.Add(fallback);
        Children.Add(image);
        image.IsVisible = false;
        session.Changed += () => Dispatcher.UIThread.Post(Refresh);
        session.PlayheadMoved += () => Dispatcher.UIThread.Post(Refresh);
        playback.Tick += () => Dispatcher.UIThread.Post(Refresh);
        AttachedToVisualTree += (_, _) => Refresh();
    }

    public void Refresh()
    {
        var clip = session.PictureAt(session.Time);
        if (clip == null || clip.Path.Length == 0 || !File.Exists(clip.Path))
        {
            image.IsVisible = false;
            fallback.IsVisible = true;
            return;
        }
        string key = clip.Path + "|" + session.Time.ToString("0.00") + "|" + (clip.EffectId ?? "");
        if (key == lastKey || Interlocked.Exchange(ref busy, 1) == 1) return;
        lastKey = key;
        double src = clip.In + (session.Time - clip.Start);
        if (clip.MediaDuration > 0.05) src %= clip.MediaDuration;
        string path = clip.Path;
        string? effectId = clip.EffectId;
        Task.Run(() =>
        {
            byte[]? bgra = null;
            if (effectId != null && EffectLibrary.Find(effectId) is { } item)
                bgra = EffectPreview.Bgra(item, path, src, 640, 360);
            bgra ??= FrameGrab.Bgra(path, src, 640, 360);
            Dispatcher.UIThread.Post(() =>
            {
                busy = 0;
                if (bgra == null) return;
                Show(bgra, 640, 360);
            });
        });
    }

    void Show(byte[] bgra, int w, int h)
    {
        if (bitmap == null || bitmap.PixelSize.Width != w || bitmap.PixelSize.Height != h)
            bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = bitmap.Lock())
            Marshal.Copy(bgra, 0, fb.Address, bgra.Length);
        image.Source = bitmap;
        image.IsVisible = true;
        fallback.IsVisible = false;
    }
}
