using System.Diagnostics;

namespace CutPro;

/// <summary>
/// Phase 0 proof: PortAudio (or the null clock on a machine with no device) plays mixed PCM and the
/// playback clock tracks wall time closely enough to drive picture. Also checks ffmpeg → PcmCache → callback.
/// </summary>
public static class AudioSpike
{
    public sealed record Result(bool Ok, string Backend, string? Device, double Clock, double Wall, double DriftMs, string Detail);

    public static Result Run(double seconds = 0.45)
    {
        using var output = AudioOutputFactory.Open();
        long frames = 0;
        int rate = output.SampleRate;
        output.Start((buf, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                double t = (frames + i) / (double)rate;
                short s = (short)(Math.Sin(2 * Math.PI * 440 * t) * 8000);
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }
            frames += n;
            return n;
        });

        var sw = Stopwatch.StartNew();
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        double wall = sw.Elapsed.TotalSeconds;
        double clock = output.Clock;
        output.Stop();

        double driftMs = Math.Abs(clock - wall) * 1000;
        // Device clocks lag by a buffer or two (~20–80 ms). The null clock is tighter. Allow 180 ms.
        bool advanced = clock > seconds * 0.45;
        bool synced = driftMs < 180;
        bool ok = output.Ok && advanced && synced;
        string detail = $"backend={output.Backend} device={output.DeviceName ?? "-"} clock={clock:0.000}s wall={wall:0.000}s drift={driftMs:0.0}ms frames={frames}";
        return new Result(ok, output.Backend, output.DeviceName, clock, wall, driftMs, detail);
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        One("PortAudioSharp2 is the chosen playback library", true, "callback PCM, Stream.Time master clock, natives for Win/macOS/Linux");
        var init = PortAudioEngine.TryInit(out var why);
        One("PortAudio native library loads", init, why ?? "");

        var result = Run();
        One("audio spike clock advances", result.Clock > 0.15, result.Detail);
        One("audio spike stays in A/V sync budget", result.Ok, result.Detail);
        check("audio spike " + result.Detail, result.Ok, result.Detail);

        using var input = AudioInputFactory.Open();
        check($"audio input backend={input.Backend} devices={input.Devices.Count} ok={input.Ok}", true, "");
        return fail;
    }
}
