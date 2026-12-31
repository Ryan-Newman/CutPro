using System.Runtime.InteropServices;
using PortAudioSharp;

namespace CutPro;

/// <summary>Loads PortAudio once per process. Safe to call from tests.</summary>
static class PortAudioEngine
{
    static readonly object Gate = new();
    static bool ready;
    static string? error;

    public static bool TryInit(out string? why)
    {
        lock (Gate)
        {
            if (ready) { why = null; return true; }
            if (error != null) { why = error; return false; }
            try
            {
                PortAudio.Initialize();
                ready = true;
                why = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                why = error;
                return false;
            }
        }
    }

    public static int DeviceCount
    {
        get
        {
            if (!TryInit(out _)) return 0;
            try { return PortAudio.DeviceCount; }
            catch { return 0; }
        }
    }
}

/// <summary>
/// PortAudio output. The callback is the mixer; <see cref="Clock"/> is samples played minus the device latency,
/// which is the same master-clock rule the WPF waveOut player uses.
/// </summary>
public sealed class PortAudioOutput : IAudioOutput
{
    public const int Rate = AudioRates.SampleRate;
    readonly object gate = new();
    PortAudioSharp.Stream? stream;
    AudioRender? render;
    long framesPlayed;
    double startedAt;
    readonly short[] scratch = new short[4096 * 2];

    public bool Ok { get; }
    public string Backend => "portaudio";
    public string? DeviceName { get; }
    public int SampleRate => Rate;
    public bool Running { get; private set; }
    public string? OpenError { get; }

    public double Clock
    {
        get
        {
            if (!Running) return 0;
            lock (gate)
            {
                if (stream != null)
                {
                    try
                    {
                        double t = stream.Time - startedAt;
                        if (t > 0) return t;
                    }
                    catch { }
                }
                return framesPlayed / (double)Rate;
            }
        }
    }

    public PortAudioOutput()
    {
        if (!PortAudioEngine.TryInit(out var why))
        {
            OpenError = why ?? "PortAudio failed to initialize";
            return;
        }
        try
        {
            int dev = PortAudio.DefaultOutputDevice;
            if (dev == PortAudio.NoDevice || PortAudio.DeviceCount <= 0)
            {
                OpenError = "no output device";
                return;
            }
            var info = PortAudio.GetDeviceInfo(dev);
            if (info.maxOutputChannels < 1)
            {
                OpenError = "default device has no outputs";
                return;
            }
            DeviceName = info.name;
            Ok = true;
        }
        catch (Exception ex)
        {
            OpenError = ex.Message;
        }
    }

    public void Start(AudioRender render)
    {
        Stop();
        if (!Ok) return;
        this.render = render;
        framesPlayed = 0;
        try
        {
            int dev = PortAudio.DefaultOutputDevice;
            var info = PortAudio.GetDeviceInfo(dev);
            var outp = new StreamParameters
            {
                device = dev,
                channelCount = Math.Min(2, Math.Max(1, info.maxOutputChannels)),
                sampleFormat = SampleFormat.Int16,
                suggestedLatency = info.defaultLowOutputLatency,
                hostApiSpecificStreamInfo = IntPtr.Zero,
            };
            stream = new PortAudioSharp.Stream(inParams: null, outParams: outp, sampleRate: Rate, framesPerBuffer: 0, streamFlags: StreamFlags.ClipOff, callback: Callback, userData: null);
            stream.Start();
            startedAt = stream.Time;
            Running = true;
        }
        catch
        {
            Stop();
        }
    }

    public void Stop()
    {
        Running = false;
        var s = stream;
        stream = null;
        if (s == null) return;
        try { if (s.IsActive) s.Stop(); } catch { }
        try { s.Close(); } catch { }
        try { s.Dispose(); } catch { }
    }

    StreamCallbackResult Callback(IntPtr input, IntPtr output, uint frameCount, ref StreamCallbackTimeInfo timeInfo, StreamCallbackFlags statusFlags, IntPtr userData)
    {
        int frames = (int)frameCount;
        var fill = render;
        if (fill == null || output == IntPtr.Zero)
        {
            if (output != IntPtr.Zero) Zero(output, frames * 2);
            return StreamCallbackResult.Continue;
        }
        if (scratch.Length < frames * 2)
        {
            // callback buffers are small (typically 64–1024); grow once if a host asks for more
            Array.Clear(scratch);
        }
        var buf = frames * 2 <= scratch.Length ? scratch.AsSpan(0, frames * 2) : new short[frames * 2];
        buf.Clear();
        try { fill(buf, frames); }
        catch { buf.Clear(); }
        Marshal.Copy(buf.ToArray(), 0, output, frames * 2);
        Interlocked.Add(ref framesPlayed, frames);
        return StreamCallbackResult.Continue;
    }

    static void Zero(IntPtr output, int samples)
    {
        unsafe
        {
            new Span<short>((void*)output, samples).Clear();
        }
    }

    public void Dispose() => Stop();
}

/// <summary>Software clock used when the machine has no audio device (CI). Pulls the same callback so the mixer still runs.</summary>
public sealed class NullAudioOutput : IAudioOutput
{
    public const int Rate = AudioRates.SampleRate;
    AudioRender? render;
    Thread? thread;
    volatile bool running;
    long framesPlayed;
    readonly short[] buf = new short[960 * 2];

    public bool Ok => true;
    public string Backend => "null-clock";
    public string? DeviceName => "null";
    public int SampleRate => Rate;
    public bool Running => running;
    public double Clock => framesPlayed / (double)Rate;

    public void Start(AudioRender render)
    {
        Stop();
        this.render = render;
        framesPlayed = 0;
        running = true;
        thread = new Thread(Loop) { IsBackground = true, Name = "vedit-null-audio" };
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        thread?.Join(500);
        thread = null;
    }

    void Loop()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (running)
        {
            Array.Clear(buf);
            try { render?.Invoke(buf, 960); } catch { }
            Interlocked.Add(ref framesPlayed, 960);
            double target = framesPlayed / (double)Rate;
            int sleep = (int)Math.Max(1, (target - sw.Elapsed.TotalSeconds) * 1000);
            Thread.Sleep(Math.Min(sleep, 20));
        }
    }

    public void Dispose() => Stop();
}

public static class AudioOutputFactory
{
    public static IAudioOutput Open()
    {
        var pa = new PortAudioOutput();
        if (pa.Ok) return pa;
        pa.Dispose();
        return new NullAudioOutput();
    }
}

/// <summary>PortAudio capture. Opens only when a default input exists.</summary>
public sealed class PortAudioInput : IAudioInput
{
    PortAudioSharp.Stream? stream;
    Action<ReadOnlyMemory<short>>? onBuffer;
    readonly List<string> devices = new();

    public bool Ok { get; }
    public string Backend => "portaudio";
    public IReadOnlyList<string> Devices => devices;
    public string? OpenError { get; }

    public PortAudioInput()
    {
        if (!PortAudioEngine.TryInit(out var why))
        {
            OpenError = why;
            return;
        }
        try
        {
            int n = PortAudio.DeviceCount;
            for (int i = 0; i < n; i++)
            {
                var info = PortAudio.GetDeviceInfo(i);
                if (info.maxInputChannels > 0) devices.Add(info.name);
            }
            Ok = PortAudio.DefaultInputDevice != PortAudio.NoDevice && devices.Count > 0;
            if (!Ok) OpenError = "no input device";
        }
        catch (Exception ex) { OpenError = ex.Message; }
    }

    public void Start(int deviceIndex, Action<ReadOnlyMemory<short>> onBuffer)
    {
        Stop();
        if (!Ok) return;
        this.onBuffer = onBuffer;
        int dev = PortAudio.DefaultInputDevice;
        var info = PortAudio.GetDeviceInfo(dev);
        var inp = new StreamParameters
        {
            device = dev,
            channelCount = 1,
            sampleFormat = SampleFormat.Int16,
            suggestedLatency = info.defaultLowInputLatency,
            hostApiSpecificStreamInfo = IntPtr.Zero,
        };
        stream = new PortAudioSharp.Stream(inParams: inp, outParams: null, sampleRate: AudioRates.SampleRate, framesPerBuffer: 0, streamFlags: StreamFlags.ClipOff, callback: Callback, userData: null);
        stream.Start();
    }

    public void Stop()
    {
        var s = stream;
        stream = null;
        if (s == null) return;
        try { if (s.IsActive) s.Stop(); } catch { }
        try { s.Close(); } catch { }
        try { s.Dispose(); } catch { }
    }

    StreamCallbackResult Callback(IntPtr input, IntPtr output, uint frameCount, ref StreamCallbackTimeInfo timeInfo, StreamCallbackFlags statusFlags, IntPtr userData)
    {
        if (input == IntPtr.Zero || onBuffer == null) return StreamCallbackResult.Continue;
        int frames = (int)frameCount;
        var buf = new short[frames];
        Marshal.Copy(input, buf, 0, frames);
        try { onBuffer(buf); } catch { }
        return StreamCallbackResult.Continue;
    }

    public void Dispose() => Stop();
}

public sealed class NullAudioInput : IAudioInput
{
    public bool Ok => false;
    public string Backend => "none";
    public IReadOnlyList<string> Devices => [];
    public void Start(int deviceIndex, Action<ReadOnlyMemory<short>> onBuffer) { }
    public void Stop() { }
    public void Dispose() { }
}

public static class AudioInputFactory
{
    public static IAudioInput Open()
    {
        var pa = new PortAudioInput();
        if (pa.Ok) return pa;
        pa.Dispose();
        return new NullAudioInput();
    }
}
