namespace CutPro;

/// <summary>Headless checks for portable Core — runs on Windows, macOS, and Linux without WPF.</summary>
public static class CoreSelfTest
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

        log.WriteLine($"CutPro.Core self-test · {RuntimeHost.Summary()}");

        Check("AppInfo.Name", !string.IsNullOrWhiteSpace(AppInfo.Name));
        Check("AppInfo.Version", Version.TryParse(AppInfo.Version, out _));
        Check("AudioRates.SampleRate", AudioRates.SampleRate == 48000);
        Check("AudioRates.Db(1)", Math.Abs(AudioRates.Db(1)) < 1e-9);
        Check("AudioRates.Db(0)", double.IsNegativeInfinity(AudioRates.Db(0)));

        var (gain, limit) = Loudness.Normalize(
            new Loudness.Result(-20, -3, -3, 1), target: -14, ceiling: -1);
        Check("Loudness.Normalize gain", Math.Abs(gain - 6) < 1e-9, $"gain={gain}");
        Check("Loudness.Normalize limit", limit == true);

        var keys = new List<Keyframe>
        {
            new() { T = 0, V = 0, Out = KeyType.Linear },
            new() { T = 1, V = 100, In = KeyType.Linear },
        };
        Check("Curve.Eval mid", Math.Abs(Curve.Eval(keys, 0.5) - 50) < 1e-6, $"v={Curve.Eval(keys, 0.5)}");
        Check("Curve.Eval hold", Math.Abs(Curve.Eval(new List<Keyframe>
        {
            new() { T = 0, V = 10, Out = KeyType.Hold },
            new() { T = 1, V = 90, In = KeyType.Linear },
        }, 0.5) - 10) < 1e-6);

        var paths = AppPaths.Roaming;
        Check("AppPaths.Roaming", !string.IsNullOrWhiteSpace(paths) && paths.Contains(AppPaths.ProductFolder, StringComparison.OrdinalIgnoreCase));
        Check("AppPaths.Local", !string.IsNullOrWhiteSpace(AppPaths.Local));

        var tools = FfmpegLocator.Find();
        // ffmpeg is required for the shipping editor, but Core self-test only reports presence.
        log.WriteLine($"  ..  ffmpeg={(tools.Ffmpeg ?? "not found")} ffprobe={(tools.Ffprobe ?? "not found")}");
        if (tools.Ffmpeg != null)
            Check("discovered ffmpeg is not a WinGet Links stub", !FfmpegLocator.IsWinGetLinksPath(tools.Ffmpeg), tools.Ffmpeg);
        if (tools.Ffprobe != null)
            Check("discovered ffprobe is not a WinGet Links stub", !FfmpegLocator.IsWinGetLinksPath(tools.Ffprobe), tools.Ffprobe);
        FfmpegLocator.SelfCheck((name, ok, detail) => Check(name, ok, detail));

        ShortsScore.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        LlmClient.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        ViralCaptions.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        FaceFollow.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        SpeechCleanup.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        PostCalendar.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += SecretStore.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += CaptionIo.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += AutoClipPlan.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += PcmCache.SelfCheck((name, ok, detail) => Check(name, ok, detail));
#if PORTAUDIO
        fail += AudioSpike.SelfCheck((name, ok, detail) => Check(name, ok, detail));
#endif
        fail += DesktopTokens.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += DesktopShell.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += EditSession.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += FrameGrab.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += PlaybackEngine.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += DesktopExport.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += DesktopFeatures.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += DesktopUpdate.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        fail += MacNotary.SelfCheck((name, ok, detail) => Check(name, ok, detail));
        Check("native library backend", PlatformServices.NativeLibraries.Backend.Length > 0, PlatformServices.NativeLibraries.Backend);
        Check("window effects backend", PlatformServices.WindowEffects.Backend.Length > 0, PlatformServices.WindowEffects.Backend);
        Check("secret store backend", PlatformServices.Secrets.Backend.Length > 0, PlatformServices.Secrets.Backend);

        fail += EffectsSelfCheck.Run((name, ok, detail) => Check(name, ok, detail));
        fail += VEffectSelfTest.Run((name, ok, detail) => Check(name, ok, detail),
            Environment.GetEnvironmentVariable("VEFFECT_ARTIFACTS"));
        fail += EffectSelfCheck.Run((name, ok, detail) => Check(name, ok, detail));

        int mobile = MobileSelfTest.Run(log);
        fail += mobile;

        log.WriteLine(fail == 0 ? "ALL PASSED" : $"{fail} FAILED");
        return fail == 0 ? 0 : 1;
    }
}
