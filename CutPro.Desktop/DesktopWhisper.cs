using CutPro;

namespace CutPro.Desktop;

/// <summary>On-device Whisper captions for the Avalonia shell. The model downloads only when the user asks.</summary>
public static class DesktopWhisper
{
    public static readonly (string file, string url)[] Files =
    [
        ("encoder_model_quantized.onnx", "https://huggingface.co/onnx-community/whisper-base/resolve/main/onnx/encoder_model_quantized.onnx"),
        ("decoder_model_quantized.onnx", "https://huggingface.co/onnx-community/whisper-base/resolve/main/onnx/decoder_model_quantized.onnx"),
        ("tokenizer.json", "https://huggingface.co/onnx-community/whisper-base/resolve/main/tokenizer.json"),
    ];

    public static string Dir => Path.Combine(AppPaths.Local, "Models", "whisper-base");
    public static bool Present => Files.All(f => File.Exists(Path.Combine(Dir, f.file)));
    // Measured from the pinned whisper-base downloads: encoder, decoder, and tokenizer.
    public const long ModelBytes = 23_201_314 + 53_310_178 + 2_480_466;
    public static string ModelSizeLabel => Math.Max(1, (int)Math.Round(ModelBytes / 1024.0 / 1024.0)) + " MB";

    public static async Task EnsureAsync(IProgress<double>? progress, CancellationToken ct)
    {
        if (Present) return;
        Directory.CreateDirectory(Dir);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        for (int i = 0; i < Files.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(Dir, Files[i].file);
            var part = dest + ".part";
            using var resp = await http.GetAsync(Files[i].url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = File.Create(part))
            {
                var buffer = new byte[81920];
                long got = 0;
                long total = resp.Content.Headers.ContentLength ?? 0;
                int n;
                while ((n = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    got += n;
                    if (total > 0)
                        progress?.Report((i + got / (double)total) / Files.Length);
                }
            }
            File.Move(part, dest, overwrite: true);
            progress?.Report((i + 1) / (double)Files.Length);
        }
    }

    public static List<CaptionCue> Transcribe(string mediaPath, double maxSeconds = 90)
    {
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null || !Present || !File.Exists(mediaPath)) return [];
        var pcm = WhisperEngine.Pcm16k(ff, mediaPath, maxSeconds);
        if (pcm.Length < 1600) return [];
        using var whisper = new WhisperEngine(Dir);
        var result = whisper.TranscribeTimed(pcm, "en", null, CancellationToken.None);
        return result.Segments
            .Where(s => s.Text.Length > 0)
            .Select(s => new CaptionCue(s.Start, Math.Max(s.Start + 0.4, s.End), s.Text))
            .ToList();
    }
}
