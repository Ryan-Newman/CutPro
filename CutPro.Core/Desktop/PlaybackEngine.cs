namespace CutPro;

/// <summary>
/// Plays the edit session through <see cref="IAudioOutput"/>. The device clock is the master;
/// the picture follows <see cref="Time"/>.
/// </summary>
public sealed class PlaybackEngine : IDisposable
{
    readonly EditSession session;
    IAudioOutput? output;
    double origin;
    long framesOut;
    volatile bool playing;

    public PlaybackEngine(EditSession session) => this.session = session;

    public bool Playing => playing;
    public string Backend => output?.Backend ?? "";
    public double Time => playing && output != null ? origin + output.Clock : session.Time;

    public event Action? Tick;

    public void Play()
    {
        if (playing) return;
        foreach (var c in session.Clips.Where(c => c.Path.Length > 0))
            PcmCache.Ensure(c.Path);
        output = PlatformServices.OpenOutput();
        origin = session.Time;
        framesOut = 0;
        playing = true;
        output.Start(Render);
    }

    public void Pause()
    {
        if (!playing) return;
        double t = Time;
        playing = false;
        output?.Stop();
        output?.Dispose();
        output = null;
        session.Time = Math.Clamp(t, 0, Math.Max(session.End, 0));
        Tick?.Invoke();
    }

    public void Toggle()
    {
        if (playing) Pause();
        else Play();
    }

    int Render(Span<short> interleaved, int frames)
    {
        int rate = output?.SampleRate ?? AudioRates.SampleRate;
        double t0 = origin + framesOut / (double)rate;
        interleaved[..(frames * 2)].Clear();
        foreach (var clip in session.Clips)
        {
            if (clip.Path.Length == 0 || !PcmCache.IsReady(clip.Path)) continue;
            for (int i = 0; i < frames; i++)
            {
                double t = t0 + i / (double)rate;
                if (t < clip.Start || t >= clip.End) continue;
                long src = (long)Math.Round((clip.In + (t - clip.Start)) * rate);
                short[] tmp = frameScratch;
                if (!PcmCache.Read(clip.Path, src, tmp, 1)) continue;
                int l = interleaved[i * 2] + tmp[0];
                int r = interleaved[i * 2 + 1] + tmp[1];
                interleaved[i * 2] = (short)Math.Clamp(l, short.MinValue, short.MaxValue);
                interleaved[i * 2 + 1] = (short)Math.Clamp(r, short.MinValue, short.MaxValue);
            }
        }
        framesOut += frames;
        double now = origin + (output?.Clock ?? framesOut / (double)rate);
        session.Time = now;
        if (session.End > 0 && now >= session.End)
        {
            playing = false;
        }
        Tick?.Invoke();
        return frames;
    }

    readonly short[] frameScratch = new short[2];

    public void Dispose() => Pause();

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null)
        {
            check("playback skipped (no ffmpeg)", true, "");
            return 0;
        }

        var wav = Path.Combine(Path.GetTempPath(), "vedit-play-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=0.6", "-ac", "2", wav })
                psi.ArgumentList.Add(a);
            using (var p = System.Diagnostics.Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
            PcmCache.Ensure(wav);
            PcmCache.WaitReady(wav, 15000);
            One("playback cache is ready", PcmCache.IsReady(wav));

            var session = new EditSession();
            session.Clips.Add(new EditClip { Name = "tone", Path = wav, Track = 1, Start = 0, In = 0, Dur = 0.6, MediaDuration = 0.6 });
            using var engine = new PlaybackEngine(session);
            engine.Play();
            Thread.Sleep(280);
            double t = engine.Time;
            string backend = engine.Backend;
            engine.Pause();
            One("playback clock advances", t > 0.08, $"t={t:0.000}s backend={backend}");
            One("pause writes the playhead back", session.Time > 0.08, $"time={session.Time:0.000}");
            One("playback uses a named backend", backend.Length > 0, backend);
        }
        finally { try { File.Delete(wav); } catch { } }
        return fail;
    }
}
