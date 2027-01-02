using CutPro;

int code = CoreSelfTest.Run();
if (args.Contains("--mobile-export") || args.Contains("--mobile-export-android") || args.Contains("--mobile-export-ios"))
    code |= await MobileSelfTest.RunExportAsync();
if (args.Contains("--effects-render"))
{
    string? clipArg = args.SkipWhile(a => a != "--effects-render").Skip(1).FirstOrDefault(a => !a.StartsWith("--"));
    string clip = clipArg != null && File.Exists(clipArg) ? Path.GetFullPath(clipArg) : FindClip();
    static string FindClip()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "tests", "effects", "short-portrait.mp4");
                if (File.Exists(p)) return p;
                dir = dir.Parent;
            }
        }
        throw new FileNotFoundException("tests/effects/short-portrait.mp4");
    }
    string work = Path.Combine(Path.GetTempPath(), "vedit-effects-render");
    string? ffmpeg = Environment.GetEnvironmentVariable("VEDIT_FFMPEG");
    Console.WriteLine("effects render clip=" + clip + " ffmpeg=" + (ffmpeg ?? "(locator)"));
    int fail = EffectRenderCheck.Run(clip, work, Console.Out, ffmpeg);
    code |= fail == 0 ? 0 : 1;
}
return code;
