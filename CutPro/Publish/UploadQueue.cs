using System.Diagnostics;

namespace CutPro;

/// <summary>
/// Background publish queue: each job is one finished file to one platform (field values captured when queued). Jobs run one at a time
/// below normal priority so editing stays responsive; a dropped connection retries with backoff and, where the platform supports it,
/// resumes mid-file (YouTube Range query, Vimeo tus offset, Meta rupload offset). Jobs live while CutPro runs (same as the render queue).
/// </summary>
public static class UploadQueue
{
    public enum State { Queued, Uploading, Done, Failed, Cancelled }
    public sealed class Job
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string PlatformId = "";
        public string PlatformName = "";
        public string File = "";
        public Dictionary<string, string> Values = new();
        public State Status;
        public double Progress;
        public string Step = "", Error = "", Link = "";
        public int Attempts;
        /// <summary>Set when a platform was skipped because posting there is a manual share, not an API upload.</summary>
        public bool ManualShare;
        public DateTime Added = DateTime.Now; public DateTime? Started, Finished;
        internal CancellationTokenSource Cts = new();
    }

    static readonly List<Job> jobs = new();
    static readonly object gate = new();
    static Thread? worker;
    static bool paused;
    /// <summary>Something changed (queued, progressed, finished). Raised on the worker thread too.</summary>
    public static event Action? Changed;

    public static List<Job> Jobs { get { lock (gate) return jobs.ToList(); } }
    public static bool Paused { get => paused; set { paused = value; Changed?.Invoke(); if (!value) Kick(); } }
    public static bool Busy { get { lock (gate) return jobs.Any(j => j.Status is State.Queued or State.Uploading); } }
    public static Job? Current { get { lock (gate) return jobs.FirstOrDefault(j => j.Status == State.Uploading); } }

    public static Job Add(PlatformDef p, string file, IReadOnlyDictionary<string, string> values)
    {
        var j = new Job
        {
            PlatformId = p.Id, PlatformName = p.Name, File = file,
            Values = values.ToDictionary(kv => kv.Key, kv => kv.Value),
        };
        lock (gate) jobs.Add(j);
        Changed?.Invoke();
        Kick();
        return j;
    }

    /// <summary>Updates a still-queued job's schedule fields (YouTube publishAt / Facebook scheduleAt).</summary>
    public static bool Reschedule(Job j, DateTime when)
    {
        lock (gate)
        {
            if (j.Status != State.Queued) return false;
            if (!PostCalendar.CanSchedule(j.PlatformId)) return false;
            PostCalendar.ApplySchedule(j.Values, j.PlatformId, when);
        }
        Changed?.Invoke();
        return true;
    }

    public static DateTime? WhenOf(Job j) => PostCalendar.ParseWhen(j.Values, j.PlatformId);

    public static void Cancel(Job j)
    {
        lock (gate) { if (j.Status == State.Queued) j.Status = State.Cancelled; }
        try { j.Cts.Cancel(); } catch { }
        Changed?.Invoke();
    }
    public static void Remove(Job j) { if (j.Status is State.Queued or State.Uploading) Cancel(j); lock (gate) jobs.Remove(j); Changed?.Invoke(); }
    public static void ClearFinished() { lock (gate) jobs.RemoveAll(j => j.Status is State.Done or State.Failed or State.Cancelled); Changed?.Invoke(); }
    public static void Retry(Job j)
    {
        lock (gate)
        {
            if (j.Status is State.Queued or State.Uploading) return;
            j.Status = State.Queued; j.Progress = 0; j.Error = ""; j.Link = ""; j.Step = ""; j.ManualShare = false; j.Cts = new(); j.Started = j.Finished = null;
        }
        Changed?.Invoke(); Kick();
    }
    public static bool WaitIdle(int ms) { var sw = Stopwatch.StartNew(); while (Busy && sw.ElapsedMilliseconds < ms) Thread.Sleep(50); return !Busy; }

    static void Kick()
    {
        lock (gate)
        {
            if (worker is { IsAlive: true }) return;
            worker = new Thread(Work) { IsBackground = true, Name = "Upload queue", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }
    }

    static void Work()
    {
        while (true)
        {
            Job? j;
            lock (gate)
            {
                j = paused ? null : jobs.FirstOrDefault(x => x.Status == State.Queued);
                if (j == null) { worker = null; return; }
                j.Status = State.Uploading; j.Started = DateTime.Now; j.Progress = 0; j.Step = "Starting…"; j.Attempts++;
            }
            Changed?.Invoke();
            string? err = null; string link = "";
            try
            {
                var p = Platforms.Get(j.PlatformId);
                if (p.Id == "x" && !Platforms.UsesApi(p))
                {
                    link = XShare.ManualShare;
                    j.ManualShare = true;
                }
                else
                {
                    var prog = new Progress<double>(x =>
                    {
                        j.Progress = Math.Clamp(x, 0, 1);
                        j.Step = $"{j.PlatformName} — {j.Progress * 100:0}%";
                        Changed?.Invoke();
                    });
                    link = Uploaders.UploadAsync(p, j.File, j.Values, prog, j.Cts.Token).GetAwaiter().GetResult();
                }
            }
            catch (OperationCanceledException) { err = "Cancelled"; }
            catch (Exception ex) { err = ex.Message; }
            lock (gate)
            {
                j.Finished = DateTime.Now;
                j.Status = err == null ? State.Done : err == "Cancelled" || j.Cts.IsCancellationRequested ? State.Cancelled : State.Failed;
                j.Error = err == null || j.Status == State.Cancelled ? "" : err.Length > 800 ? err[^800..] : err;
                j.Link = j.Status == State.Done ? link : "";
                if (j.Status == State.Done) { j.Progress = 1; j.Step = j.ManualShare ? XShare.ManualShare : "Done"; }
            }
            Changed?.Invoke();
        }
    }
}
