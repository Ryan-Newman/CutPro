namespace CutPro;

/// <summary>PCM pulled by the audio device. Return the number of stereo frames written into <paramref name="interleaved"/>.</summary>
public delegate int AudioRender(Span<short> interleaved, int frames);

/// <summary>Cross-platform audio output and the playback master clock. The Windows WPF editor still uses waveOut;
/// Avalonia and the Phase 0 spike use this surface.</summary>
public interface IAudioOutput : IDisposable
{
    bool Ok { get; }
    string Backend { get; }
    string? DeviceName { get; }
    int SampleRate { get; }
    /// <summary>Seconds of audio the device has actually played since <see cref="Start"/>.</summary>
    double Clock { get; }
    bool Running { get; }
    void Start(AudioRender render);
    void Stop();
}

/// <summary>Microphone / line input. Capture is optional on CI machines with no device.</summary>
public interface IAudioInput : IDisposable
{
    bool Ok { get; }
    string Backend { get; }
    IReadOnlyList<string> Devices { get; }
    void Start(int deviceIndex, Action<ReadOnlyMemory<short>> onBuffer);
    void Stop();
}

/// <summary>Encrypts saved logins. Windows keeps DPAPI so existing <c>accounts.dat</c> files still open.</summary>
public interface ISecretStore
{
    string Backend { get; }
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] ciphertext);
}

/// <summary>Loads a native plug-in module. Windows VST3 stays on kernel32; Mac will load <c>.vst3</c> bundles later.</summary>
public interface INativeLibrary
{
    string Backend { get; }
    nint Load(string path);
    nint Symbol(nint handle, string name);
    void Free(nint handle);
}

/// <summary>Window chrome effects. Mica / DWM on Windows, vibrancy on Mac; no-ops elsewhere.</summary>
public interface IWindowEffects
{
    string Backend { get; }
    bool ReduceTransparency { get; }
    bool ReduceMotion { get; }
    void ApplyChrome(nint windowHandle, bool dark);
}

/// <summary>Process-wide platform backends. Tests replace these; production code calls <see cref="UseDefaults"/>.</summary>
public static class PlatformServices
{
    public static ISecretStore Secrets { get; set; } = SecretStore.Create();
    public static INativeLibrary NativeLibraries { get; set; } = NativeLibraryLoader.Create();
    public static IWindowEffects WindowEffects { get; set; } = WindowEffectsFactory.Create();

    public static IAudioOutput OpenOutput() => AudioOutputFactory.Open();
    public static IAudioInput OpenInput() => AudioInputFactory.Open();

    public static void UseDefaults()
    {
        Secrets = SecretStore.Create();
        NativeLibraries = NativeLibraryLoader.Create();
        WindowEffects = WindowEffectsFactory.Create();
    }
}
