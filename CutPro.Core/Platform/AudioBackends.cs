namespace CutPro;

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

public sealed class NullAudioInput : IAudioInput
{
    public bool Ok => false;
    public string Backend => "none";
    public IReadOnlyList<string> Devices => [];
    public void Start(int deviceIndex, Action<ReadOnlyMemory<short>> onBuffer) { }
    public void Stop() { }
    public void Dispose() { }
}

public static class AudioOutputFactory
{
    public static IAudioOutput Open()
    {
#if PORTAUDIO
        var pa = new PortAudioOutput();
        if (pa.Ok) return pa;
        pa.Dispose();
#endif
        return new NullAudioOutput();
    }
}

public static class AudioInputFactory
{
    public static IAudioInput Open()
    {
#if PORTAUDIO
        var pa = new PortAudioInput();
        if (pa.Ok) return pa;
        pa.Dispose();
#endif
        return new NullAudioInput();
    }
}
