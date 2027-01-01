using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;

namespace CutPro;

/// <summary>
/// Loads ONNX Runtime for Whisper, CLIP, MobileSAM, and face detection.
/// The DirectML build of onnxruntime.dll needs the Visual C++ runtime beside the app.
/// DirectML is optional: if the GPU provider cannot start, callers use the CPU provider.
/// </summary>
static class OnnxRuntimeHost
{
    public static readonly string[] RuntimeDlls =
    [
        "vcruntime140.dll",
        "vcruntime140_1.dll",
        "msvcp140.dll",
        "msvcp140_1.dll",
    ];

    static readonly object Gate = new();
    static bool ready;
    static string? failure;

    /// <summary>Throws a plain error when the native runtime cannot load. Safe to call more than once.</summary>
    public static void EnsureLoaded()
    {
        lock (Gate)
        {
            if (ready) return;
            if (failure != null) throw new InvalidOperationException(failure);
            try
            {
                ProbeCpu();
                ready = true;
            }
            catch (Exception ex)
            {
                failure = Describe(ex);
                throw new InvalidOperationException(failure, ex);
            }
        }
    }

    /// <summary>CPU session options. DirectML is not requested.</summary>
    public static SessionOptions CpuOptions()
    {
        EnsureLoaded();
        return new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
    }

    /// <summary>
    /// Session options that prefer DirectML. When the GPU provider is missing or fails to start,
    /// the returned options use the CPU provider and <paramref name="provider"/> is "CPU".
    /// </summary>
    public static SessionOptions PreferDirectMl(out string provider)
    {
        EnsureLoaded();
        try
        {
            var options = new SessionOptions { EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
            options.AppendExecutionProvider_DML(0);
            provider = "DirectML (GPU)";
            return options;
        }
        catch (Exception)
        {
            provider = "CPU";
            return new SessionOptions { EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
        }
    }

    public static void Check(Action<string, bool> check)
    {
        string dir = AppContext.BaseDirectory;
        foreach (var name in RuntimeDlls)
        {
            bool beside = File.Exists(Path.Combine(dir, name));
            bool loadable = NativeLibrary.TryLoad(name, out var handle);
            if (loadable) NativeLibrary.Free(handle);
            check($"Visual C++ runtime {name} is available to the app", beside || loadable);
        }

        bool loaded = false;
        string loadDetail = "";
        try
        {
            EnsureLoaded();
            loaded = true;
        }
        catch (Exception ex)
        {
            loadDetail = ex.Message;
        }
        check(loaded ? "ONNX Runtime loads on this PC" : "ONNX Runtime loads on this PC: " + loadDetail, loaded);
        if (!loaded) return;

        var providers = OrtEnv.Instance().GetAvailableProviders();
        check("ONNX Runtime CPU provider is available", providers.Contains("CPUExecutionProvider"));

        bool dmlStarted = false;
        string dmlDetail = "DirectML started";
        try
        {
            using var gpu = new SessionOptions();
            gpu.AppendExecutionProvider_DML(0);
            dmlStarted = true;
        }
        catch (Exception ex)
        {
            dmlDetail = ex.GetBaseException().Message;
        }

        bool cpuAfterFallback = false;
        try
        {
            using var cpu = PreferDirectMl(out var provider);
            cpuAfterFallback = provider is "CPU" or "DirectML (GPU)";
            check(dmlStarted
                    ? "ONNX Runtime uses DirectML when the GPU provider starts"
                    : "ONNX Runtime falls back to CPU when DirectML cannot start",
                  cpuAfterFallback && (dmlStarted ? provider == "DirectML (GPU)" : provider == "CPU"));
        }
        catch (Exception ex)
        {
            check("ONNX Runtime falls back to CPU when DirectML cannot start: " + ex.Message + " (" + dmlDetail + ")", false);
        }
    }

    static void ProbeCpu()
    {
        using var options = new SessionOptions();
        var providers = OrtEnv.Instance().GetAvailableProviders();
        if (!providers.Contains("CPUExecutionProvider"))
            throw new InvalidOperationException("ONNX Runtime loaded, but the CPU provider is missing.");
    }

    static string Describe(Exception ex)
    {
        var missing = RuntimeDlls.Where(name => !CanLoad(name)).ToList();
        string detail = ex.GetBaseException().Message;
        if (missing.Count > 0)
        {
            return "Speech, Auto Clip, and object selection need the Microsoft Visual C++ runtime (" +
                   string.Join(", ", missing) + "). V-Edit ships those files next to the app. " + detail;
        }
        return "Speech, Auto Clip, and object selection could not start ONNX Runtime. " + detail;
    }

    static bool CanLoad(string name)
    {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, name))) return true;
        if (!NativeLibrary.TryLoad(name, out var handle)) return false;
        NativeLibrary.Free(handle);
        return true;
    }
}
