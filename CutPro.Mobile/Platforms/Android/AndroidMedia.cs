using Android.Graphics;
using Android.Media;
using CutPro;

namespace CutPro.Mobile;

public static partial class PlatformMedia
{
    private static partial Task<MobileMedia?> ProbeNativeAsync(string path, string thumbDir) =>
        Task.FromResult(ProbeNative(path, thumbDir));

    static MobileMedia? ProbeNative(string path, string thumbDir)
    {
        try
        {
            var media = MobileFfmpeg.ProbeByExtension(path);
            media.Path = path;
            if (media.Kind == MobileMediaKind.Image)
            {
                using var bmp = BitmapFactory.DecodeFile(path);
                if (bmp != null) { media.Width = bmp.Width; media.Height = bmp.Height; }
                media.Duration = 3;
                media.ThumbnailPath = WriteThumb(bmp, thumbDir, media.Id);
                return media;
            }

            using var retriever = new MediaMetadataRetriever();
            retriever.SetDataSource(path);
            string? dur = retriever.ExtractMetadata(MetadataKey.Duration);
            if (long.TryParse(dur, out var ms)) media.Duration = ms / 1000.0;
            string? w = retriever.ExtractMetadata(MetadataKey.VideoWidth);
            string? h = retriever.ExtractMetadata(MetadataKey.VideoHeight);
            if (int.TryParse(w, out var wi)) media.Width = wi;
            if (int.TryParse(h, out var hi)) media.Height = hi;
            media.HasAudio = retriever.ExtractMetadata(MetadataKey.HasAudio) == "yes" || media.Kind == MobileMediaKind.Audio;
            if (media.Kind != MobileMediaKind.Audio)
            {
                using var frame = retriever.GetFrameAtTime(200_000, Option.ClosestSync);
                media.ThumbnailPath = WriteThumb(frame, thumbDir, media.Id);
            }
            return media;
        }
        catch
        {
            return null;
        }
    }

    private static partial Task<RgbFrame?> GrabRgbNativeAsync(string path, double seconds, int width)
    {
        return Task.Run(() =>
        {
            try
            {
                using var retriever = new MediaMetadataRetriever();
                retriever.SetDataSource(path);
                using var frame = retriever.GetFrameAtTime((long)(seconds * 1_000_000), Option.ClosestSync);
                if (frame == null) return (RgbFrame?)null;
                int tw = Math.Max(8, width);
                int th = Math.Max(8, frame.Height * tw / Math.Max(1, frame.Width));
                using var scaled = Bitmap.CreateScaledBitmap(frame, tw, th, true)!;
                var pixels = new int[tw * th];
                scaled.GetPixels(pixels, 0, tw, 0, 0, tw, th);
                var rgb = new byte[tw * th * 3];
                for (int i = 0; i < pixels.Length; i++)
                {
                    int c = pixels[i];
                    rgb[i * 3] = (byte)((c >> 16) & 0xff);
                    rgb[i * 3 + 1] = (byte)((c >> 8) & 0xff);
                    rgb[i * 3 + 2] = (byte)(c & 0xff);
                }
                return new RgbFrame(rgb, tw, th, tw * 3, 3);
            }
            catch { return null; }
        });
    }

    private static partial async Task<float[]> TimelinePcmNativeAsync(MobileProject project)
    {
        var chunks = new List<float[]>();
        foreach (var clip in project.Clips)
        {
            var media = project.MediaOf(clip);
            if (media == null || media.Kind == MobileMediaKind.Image || !media.HasAudio)
            {
                chunks.Add(new float[Math.Max(1, (int)(clip.Duration * 16000))]);
                continue;
            }
            chunks.Add(await Task.Run(() => DecodePcm16k(media.Path, clip.SourceIn, clip.SourceOut)));
        }
        int n = chunks.Sum(c => c.Length);
        var all = new float[n];
        int o = 0;
        foreach (var c in chunks) { Buffer.BlockCopy(c, 0, all, o * 4, c.Length * 4); o += c.Length; }
        return all;
    }

    static float[] DecodePcm16k(string path, double start, double end)
    {
        var extractor = new MediaExtractor();
        extractor.SetDataSource(path);
        int track = -1;
        MediaFormat? format = null;
        for (int i = 0; i < extractor.TrackCount; i++)
        {
            var f = extractor.GetTrackFormat(i);
            var mime = f.GetString(MediaFormat.KeyMime) ?? "";
            if (mime.StartsWith("audio/")) { track = i; format = f; break; }
        }
        if (track < 0 || format == null) { extractor.Release(); return Array.Empty<float>(); }
        extractor.SelectTrack(track);
        extractor.SeekTo((long)(start * 1_000_000), MediaExtractorSeekTo.PreviousSync);
        var mimeType = format.GetString(MediaFormat.KeyMime)!;
        var codec = MediaCodec.CreateDecoderByType(mimeType);
        codec.Configure(format, null, null, MediaCodecConfigFlags.None);
        codec.Start();
        int srcRate = format.ContainsKey(MediaFormat.KeySampleRate) ? format.GetInteger(MediaFormat.KeySampleRate) : 44100;
        int channels = format.ContainsKey(MediaFormat.KeyChannelCount) ? format.GetInteger(MediaFormat.KeyChannelCount) : 1;
        var pcm = new List<float>();
        var info = new MediaCodec.BufferInfo();
        bool inputDone = false, outputDone = false;
        long endUs = (long)(end * 1_000_000);
        while (!outputDone)
        {
            if (!inputDone)
            {
                int ix = codec.DequeueInputBuffer(10_000);
                if (ix >= 0)
                {
                    var buf = codec.GetInputBuffer(ix)!;
                    int sample = extractor.ReadSampleData(buf, 0);
                    long ts = extractor.SampleTime;
                    if (sample < 0 || ts > endUs)
                    {
                        codec.QueueInputBuffer(ix, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                        inputDone = true;
                    }
                    else
                    {
                        codec.QueueInputBuffer(ix, 0, sample, ts, MediaCodecBufferFlags.None);
                        extractor.Advance();
                    }
                }
            }
            int ox = codec.DequeueOutputBuffer(info, 10_000);
            if (ox >= 0)
            {
                if (info.PresentationTimeUs >= (long)(start * 1_000_000) && info.Size > 0)
                {
                    var outBuf = codec.GetOutputBuffer(ox)!;
                    var bytes = new byte[info.Size];
                    outBuf.Position(info.Offset);
                    outBuf.Get(bytes);
                    for (int i = 0; i + 1 < bytes.Length; i += 2 * channels)
                    {
                        short s = (short)(bytes[i] | (bytes[i + 1] << 8));
                        pcm.Add(s / 32768f);
                    }
                }
                codec.ReleaseOutputBuffer(ox, false);
                if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) outputDone = true;
            }
        }
        codec.Stop(); codec.Release(); extractor.Release();
        return Resample(pcm.ToArray(), srcRate, 16000);
    }

    static float[] Resample(float[] src, int from, int to)
    {
        if (from == to || src.Length == 0) return src;
        int n = Math.Max(1, (int)(src.Length * (to / (double)from)));
        var dst = new float[n];
        for (int i = 0; i < n; i++)
        {
            double x = i * (from / (double)to);
            int i0 = Math.Min(src.Length - 1, (int)x);
            int i1 = Math.Min(src.Length - 1, i0 + 1);
            double f = x - i0;
            dst[i] = (float)(src[i0] * (1 - f) + src[i1] * f);
        }
        return dst;
    }

    static string? WriteThumb(Bitmap? bmp, string dir, string id)
    {
        if (bmp == null) return null;
        Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, id + ".jpg");
        using var fs = File.Create(path);
        bmp.Compress(Bitmap.CompressFormat.Jpeg!, 82, fs);
        return path;
    }
}
