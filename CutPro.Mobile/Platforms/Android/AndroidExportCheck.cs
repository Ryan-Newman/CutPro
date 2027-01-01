#if ANDROID
using Android.Graphics;
using Android.Media;

namespace CutPro.Mobile;

public static partial class ExportCheck
{
    private static partial Task<FramePixels> GrabFrameAsync(string video, double seconds, string pngPath)
    {
        using var retriever = new MediaMetadataRetriever();
        retriever.SetDataSource(video);
        using var bmp = retriever.GetFrameAtTime((long)(seconds * 1_000_000), Option.Closest)
            ?? throw new InvalidOperationException("Could not read an export frame.");
        using (var fs = File.Create(pngPath))
            bmp.Compress(Bitmap.CompressFormat.Png!, 100, fs);
        int w = bmp.Width, h = bmp.Height;
        var rgba = new byte[w * h * 4];
        int[] px = new int[w * h];
        bmp.GetPixels(px, 0, w, 0, 0, w, h);
        for (int i = 0; i < px.Length; i++)
        {
            int c = px[i];
            rgba[i * 4] = (byte)((c >> 16) & 0xff);
            rgba[i * 4 + 1] = (byte)((c >> 8) & 0xff);
            rgba[i * 4 + 2] = (byte)(c & 0xff);
            rgba[i * 4 + 3] = (byte)((c >> 24) & 0xff);
        }
        return Task.FromResult(new FramePixels(rgba, w, h));
    }
}
#endif
