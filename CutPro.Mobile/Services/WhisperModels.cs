using CutPro;

namespace CutPro.Mobile;

public static class WhisperModels
{
    public static readonly (string file, string url)[] Files =
    {
        ("encoder_model_quantized.onnx", "https://huggingface.co/onnx-community/whisper-base/resolve/main/onnx/encoder_model_quantized.onnx"),
        ("decoder_model_quantized.onnx", "https://huggingface.co/onnx-community/whisper-base/resolve/main/onnx/decoder_model_quantized.onnx"),
        ("tokenizer.json", "https://huggingface.co/onnx-community/whisper-base/resolve/main/tokenizer.json"),
    };

    public static string Dir => Path.Combine(FileSystem.AppDataDirectory, "CutPro", "Models", "whisper-base");
    public static bool Present => Files.All(f => File.Exists(Path.Combine(Dir, f.file)));
    public const string RuntimeMissingMessage =
        "Whisper needs the ONNX Runtime native library, which is missing from this build. Type captions instead, or rebuild with Microsoft.ML.OnnxRuntime 1.24.4 so the iOS xcframework is linked.";

    public static bool RuntimeAvailable
    {
        get
        {
            try
            {
                _ = Microsoft.ML.OnnxRuntime.OrtEnv.Instance();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static async Task EnsureAsync(IProgress<double>? progress)
    {
        if (Present) return;
        Directory.CreateDirectory(Dir);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        for (int i = 0; i < Files.Length; i++)
        {
            var dst = Path.Combine(Dir, Files[i].file);
            if (File.Exists(dst)) continue;
            using var resp = await http.GetAsync(Files[i].url, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var fs = File.Create(dst + ".part");
            await src.CopyToAsync(fs);
            fs.Close();
            File.Move(dst + ".part", dst, true);
            progress?.Report((i + 1) / (double)Files.Length * 0.2);
        }
    }
}
