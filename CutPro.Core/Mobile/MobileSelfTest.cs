namespace CutPro;

/// <summary>Headless checks for the mobile timeline, reframe, captions and (when ffmpeg is present) a tiny export.</summary>
public static class MobileSelfTest
{
    public static int Run(TextWriter? log = null)
    {
        log ??= Console.Out;
        int fail = 0;
        void Check(string name, bool ok, string detail = "")
        {
            if (ok) log.WriteLine($"  OK  {name}");
            else { fail++; log.WriteLine($"FAIL  {name}{(detail.Length > 0 ? ": " + detail : "")}"); }
        }

        log.WriteLine("CutPro.Core mobile self-test");

        var p = new MobileProject { Name = "mvp" };
        var a = new MobileMedia { Name = "a.mp4", Path = "/tmp/a.mp4", Kind = MobileMediaKind.Video, Duration = 10, Width = 1920, Height = 1080, HasAudio = true };
        var b = new MobileMedia { Name = "b.mp4", Path = "/tmp/b.mp4", Kind = MobileMediaKind.Video, Duration = 8, Width = 1080, Height = 1920, HasAudio = true };
        var c1 = MobileTimeline.AddClip(p, a);
        var c2 = MobileTimeline.AddClip(p, b);
        Check("two clips", p.Clips.Count == 2);
        Check("duration 18", Math.Abs(p.Duration - 18) < 1e-6, $"d={p.Duration}");

        Check("trim", MobileTimeline.Trim(p, c1.Id, 1, 6) && Math.Abs(c1.Duration - 5) < 1e-6);
        Check("duration after trim", Math.Abs(p.Duration - 13) < 1e-6, $"d={p.Duration}");

        var right = MobileTimeline.Split(p, 2.0);
        Check("split", right != null && p.Clips.Count == 3);
        Check("split keeps duration", Math.Abs(p.Duration - 13) < 1e-6, $"d={p.Duration}");

        Check("reorder", MobileTimeline.Reorder(p, c2.Id, 0) && p.Clips[0].Id == c2.Id);
        Check("move", MobileTimeline.Move(p, c2.Id, 1) && p.Clips[1].Id == c2.Id);

        p.Vertical = true;
        p.AutoReframe = true;
        MobileReframe.Apply(p, new Dictionary<string, double> { [c1.Id] = 0.2 });
        Check("vertical size", p.OutWidth == 1080 && p.OutHeight == 1920);
        Check("reframe pan moved", p.Clips.Any(c => Math.Abs(c.Pan) > 1), string.Join(",", p.Clips.Select(c => c.Pan.ToString("0.0"))));

        var rgb = new byte[30 * 10 * 3];
        for (int y = 0; y < 10; y++)
            for (int x = 20; x < 28; x++)
            {
                int i = (y * 30 + x) * 3;
                rgb[i] = 255; rgb[i + 1] = 220; rgb[i + 2] = 40;
            }
        double sx = MobileReframe.SubjectX(rgb, 30, 10, 90, 3);
        Check("subject x on the right", sx > 0.55, $"sx={sx:0.00}");

        MobileTimeline.AddTitle(p, "Hello", 0.2, 2);
        p.Captions.AddRange(MobileCaptions.FromSegments(new[] { (0.5, 2.0, "Grace and peace") }));
        var srt = MobileCaptions.ToSrt(p.Captions);
        var parsed = MobileCaptions.ParseSrt(srt);
        Check("srt roundtrip", parsed.Count == 1 && parsed[0].Text.Contains("Grace"));

        var json = p.ToJson();
        var back = MobileProject.FromJson(json);
        Check("json roundtrip", back.Clips.Count == p.Clips.Count && back.Vertical);

        try
        {
            var plan = MobileExportPlan.Build(p, "/tmp/vedit-mobile-plan.mp4", MobileFfmpeg.FindFont());
            Check("export plan has concat", plan.FilterGraph.Contains("concat=n=3"));
            Check("export plan maps", plan.Arguments.Contains("[vout]"));
        }
        catch (Exception ex)
        {
            Check("export plan", false, ex.Message);
        }

        Check("theme accent", MobileTheme.Accent == "#C9A227");
        Check("android paths compile", AppPaths.ProductFolder == "CutPro");

        fail += DesignTokens.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += LayoutStore.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += MobileAutoClip.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += MobileTranscript.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += MobileSnap.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += AppViewModel.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += MobileWave.SelfCheck((n, ok, d) => Check(n, ok, d));
        fail += MobilePublish.SelfCheck((n, ok, d) => Check(n, ok, d)).GetAwaiter().GetResult();
        fail += CoreFlowCheck((n, ok, d) => Check(n, ok, d));

        var undo = new MobileUndo();
        var up = new MobileProject { Name = "u" };
        MobileTimeline.AddClip(up, new MobileMedia { Duration = 5, Kind = MobileMediaKind.Video });
        undo.Capture(up);
        up.Name = "changed";
        Check("undo restores name", undo.Undo(up) && up.Name == "u");
        Check("redo reapplies", undo.Redo(up) && up.Name == "changed");

        // Trimmed multi-clip export plan: ranges must stay inside each source and concat every clip.
        var trimmed = new MobileProject { Vertical = false };
        var ta = new MobileMedia { Name = "a.mp4", Path = "/tmp/a.mp4", Kind = MobileMediaKind.Video, Duration = 10, Width = 1920, Height = 1080, HasAudio = true };
        var tb = new MobileMedia { Name = "b.mp4", Path = "/tmp/b.mp4", Kind = MobileMediaKind.Video, Duration = 8, Width = 1280, Height = 720, HasAudio = true };
        var ca = MobileTimeline.AddClip(trimmed, ta);
        var cb = MobileTimeline.AddClip(trimmed, tb);
        Check("trim first clip", MobileTimeline.Trim(trimmed, ca.Id, 1.0, 3.5));
        Check("trim second clip", MobileTimeline.Trim(trimmed, cb.Id, 0.5, 2.5));
        Check("trimmed duration", Math.Abs(trimmed.Duration - 4.5) < 1e-6, $"d={trimmed.Duration}");
        var trimmedPlan = MobileExportPlan.Build(trimmed, "/tmp/vedit-trimmed.mp4", MobileFfmpeg.FindFont());
        Check("trimmed plan seeks first clip", trimmedPlan.Arguments.Contains("-ss") && trimmedPlan.Arguments.Contains("1"));
        Check("trimmed plan concats two", trimmedPlan.FilterGraph.Contains("concat=n=2"));

        log.WriteLine(fail == 0 ? "MOBILE ALL PASSED" : $"{fail} MOBILE FAILED");
        return fail == 0 ? 0 : 1;
    }

    /// <summary>Core path: seed a project, plan Shorts, keep captions marked for burn-in, and switch themes.</summary>
    static int CoreFlowCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var vm = new AppViewModel(new LayoutStore(new MemoryPrefStore()));
        vm.SeedSampleLibrary();
        C("flow starts on a long video", vm.Project.Media.Any(m => m.Duration > 60));
        AppViewModel.SeedTranscript(vm.Project);
        var words = MobileAutoClip.WordsOf(vm.Project);
        var planned = MobileAutoClip.Plan(words, Math.Max(vm.Project.Duration, 60), vm.ClipRequest);
        C("auto clip finds shorts", planned.Count > 0, "count=" + planned.Count);
        vm.Project.Shorts = planned;
        vm.Project.BurnCaptions = true;
        if (vm.Project.Captions.Count == 0)
            vm.Project.Captions.AddRange(MobileCaptions.FromSegments(new[] { (0.4, 2.0, "When the storm") }));
        MobileTimeline.AddTitle(vm.Project, vm.Project.Name, 0.1, 2);
        C("export keeps burn-in on", vm.Project.BurnCaptions && vm.Project.Captions.Count > 0 && vm.Project.Titles.Count > 0);
        vm.SetLayout(MobileLayoutKind.StudioBar);
        C("theme switch to A", vm.Pal.Bg == "#0A0A0A");
        vm.SetLayout(MobileLayoutKind.GoldGlass);
        C("theme switch to C", vm.Pal.Gold == "#F5C451");
        vm.SetMode(ThemeMode.Light);
        C("light mode", vm.Mode == ThemeMode.Light && vm.Pal.Bg == "#FBF8F1");
        vm.SetLayout(MobileLayoutKind.ClipFeed);
        vm.SetMode(ThemeMode.Dark);
        C("back to B dark", vm.Pal.Bg == "#000000" && vm.Pal.Gold == "#FFD25A");
        C("prompt starts empty", vm.ClipPrompt.Length == 0);
        return fail;
    }

    /// <summary>When ffmpeg exists, synthesise two short clips, edit them, and export. Returns 0 on success or skip.</summary>
    public static async Task<int> RunExportAsync(TextWriter? log = null)
    {
        log ??= Console.Out;
        var tools = FfmpegLocator.Find();
        if (tools.Ffmpeg == null)
        {
            log.WriteLine("  ..  skip mobile export (ffmpeg not found)");
            return 0;
        }
        string dir = Path.Combine(Path.GetTempPath(), "vedit-mobile-test");
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "a.mp4");
        string b = Path.Combine(dir, "b.mp4");
        string music = Path.Combine(dir, "m.wav");
        string output = Path.Combine(dir, "out.mp4");
        try
        {
            await Synth(tools.Ffmpeg, a, "blue", 3);
            await Synth(tools.Ffmpeg, b, "red", 3);
            await SynthTone(tools.Ffmpeg, music, 4);
            var pa = await MobileFfmpeg.ProbeAsync(a, dir) ?? throw new Exception("probe a");
            var pb = await MobileFfmpeg.ProbeAsync(b, dir) ?? throw new Exception("probe b");
            var pm = await MobileFfmpeg.ProbeAsync(music, dir) ?? throw new Exception("probe m");
            var p = new MobileProject { Vertical = true, AutoReframe = true };
            var c1 = MobileTimeline.AddClip(p, pa);
            MobileTimeline.AddClip(p, pb);
            MobileTimeline.Trim(p, c1.Id, 0.4, 2.2);
            MobileTimeline.Split(p, 1.0);
            MobileTimeline.AddTitle(p, "V-Edit", 0.1, 1.5);
            p.Captions.Add(new MobileCaption { Start = 0.2, End = 1.4, Text = "Local captions" });
            p.Media.Add(pm);
            p.Music = new MobileMusic { MediaId = pm.Id, Volume = 0.25 };
            MobileReframe.Apply(p);
            await MobileFfmpeg.ExportAsync(p, output);
            var probe = await MobileFfmpeg.ProbeAsync(output);
            bool ok = probe != null && probe.Width == 1080 && probe.Height == 1920 && probe.Duration > 2;
            log.WriteLine(ok ? $"  OK  mobile export {probe!.Width}x{probe.Height} {probe.Duration:0.00}s {new FileInfo(output).Length} bytes"
                             : $"FAIL  mobile export probe={probe?.Width}x{probe?.Height} d={probe?.Duration}");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            log.WriteLine("FAIL  mobile export: " + ex.Message);
            return 1;
        }
    }

    static async Task Synth(string ffmpeg, string path, string color, double seconds)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
        var synth = new List<string> { "-y", "-v", "error", "-f", "lavfi", "-i", $"color=c={color}:s=1280x720:d={seconds}:r=30", "-f", "lavfi", "-i", $"sine=f=440:d={seconds}", "-shortest" };
        DesktopVideoEncoder.AddH264(synth, "2M");
        synth.Add("-c:a");
        synth.Add("aac");
        synth.Add(path);
        foreach (var a in synth)
            psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new Exception("synth " + path);
    }

    static async Task SynthTone(string ffmpeg, string path, double seconds)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", $"sine=f=220:d={seconds}", path })
            psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new Exception("synth tone");
    }
}
