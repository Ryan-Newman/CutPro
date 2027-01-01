using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;

namespace CutPro;

/// <summary>
/// Portable conformed audio: ffmpeg decodes a file once to 48 kHz stereo s16 PCM under <see cref="AppPaths.Local"/>,
/// then the mixer reads it through a memory map. The WPF <c>AudioCache</c> still owns clip-derived renders;
/// this store is the shared file layer the Avalonia player and the Phase 0 spike use.
/// </summary>
public static class PcmCache
{
    public const int Rate = AudioRates.SampleRate;
    sealed class Entry { public MemoryMappedViewAccessor? View; public long Frames; public volatile bool Failed; }
    static readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);

    public static string Dir => Path.Combine(AppPaths.Local, "AudioCache");

    static string MediaKey(string path)
    {
        var fi = new FileInfo(path);
        return $"{path.ToLowerInvariant()}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
    }

    public static string Hash(string s) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..20];
    public static string CacheFile(string path) => Path.Combine(Dir, Hash(MediaKey(path)) + ".pcm");

    public static void Ensure(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        Entry e;
        lock (entries)
        {
            if (entries.ContainsKey(path)) return;
            entries[path] = e = new Entry();
        }
        Task.Run(() => Conform(path, e));
    }

    public static bool IsReady(string path) { lock (entries) return entries.TryGetValue(path, out var e) && e.View != null; }
    public static bool IsDone(string path) { lock (entries) return !entries.TryGetValue(path, out var e) || e.View != null || e.Failed; }
    public static long Frames(string path) { lock (entries) return entries.TryGetValue(path, out var e) && e.View != null ? e.Frames : 0; }

    public static void WaitReady(string path, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (!IsDone(path) && sw.ElapsedMilliseconds < ms) Thread.Sleep(20);
    }

    public static bool Read(string path, long from, short[] dst, int frames)
    {
        Entry? e; lock (entries) entries.TryGetValue(path, out e);
        var v = e?.View; if (v == null) return false;
        Array.Clear(dst, 0, frames * 2);
        long a = Math.Max(0, from), b = Math.Min(e!.Frames, from + frames);
        if (b > a) v.ReadArray(a * 4, dst, (int)(a - from) * 2, (int)(b - a) * 2);
        return true;
    }

    static void Conform(string path, Entry e)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var f = CacheFile(path);
            if (!File.Exists(f) || new FileInfo(f).Length == 0)
            {
                var ff = FfmpegLocator.Find().Ffmpeg;
                if (ff == null) return;
                var tmp = f + ".part";
                var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                foreach (var a in new[] { "-y", "-v", "error", "-nostdin", "-i", path, "-vn", "-ac", "2", "-ar", Rate.ToString(), "-f", "s16le", tmp })
                    psi.ArgumentList.Add(a);
                using var p = Process.Start(psi)!;
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || !File.Exists(tmp)) return;
                File.Move(tmp, f, true);
            }
            long len = new FileInfo(f).Length;
            if (len < 4) return;
            var mmf = MemoryMappedFile.CreateFromFile(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read), null, 0,
                MemoryMappedFileAccess.Read, HandleInheritability.None, false);
            var view = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            lock (entries) { e.Frames = len / 4; e.View = view; }
        }
        catch { /* silence rather than crash */ }
        finally { if (e.View == null) e.Failed = true; }
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        One("PcmCache dir sits under AppPaths.Local", Dir.StartsWith(AppPaths.Local, StringComparison.OrdinalIgnoreCase), Dir);
        var ff = FfmpegLocator.Find().Ffmpeg;
        if (ff == null)
        {
            check("PcmCache skipped (no ffmpeg)", true, "");
            return fail;
        }

        var wav = Path.Combine(Path.GetTempPath(), "vedit-pcm-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=1000:sample_rate=48000:duration=0.25", "-ac", "2", wav })
                psi.ArgumentList.Add(a);
            using (var p = Process.Start(psi)!) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
            One("ffmpeg wrote the spike wav", File.Exists(wav) && new FileInfo(wav).Length > 44);
            Ensure(wav);
            WaitReady(wav, 15000);
            One("PcmCache conformed the wav", IsReady(wav), IsDone(wav) ? "done but not ready" : "timeout");
            if (IsReady(wav))
            {
                var buf = new short[480 * 2];
                One("PcmCache reads frames", Read(wav, 0, buf, 480) && buf.Any(s => s != 0));
                One("PcmCache length is about 0.25 s", Math.Abs(Frames(wav) - Rate / 4) < Rate / 10, $"frames={Frames(wav)}");
            }
        }
        finally { try { File.Delete(wav); } catch { } }
        return fail;
    }
}
