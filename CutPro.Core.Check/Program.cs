using CutPro;

int code = CoreSelfTest.Run();
if (args.Contains("--mobile-export") || args.Contains("--mobile-export-android") || args.Contains("--mobile-export-ios"))
    code |= await MobileSelfTest.RunExportAsync();
if (args.Contains("--veffect-export") || args.Contains("--veffect-export-ios") || args.Contains("--veffect-export-android"))
{
    string dir = args.SkipWhile(a => a != "--veffect-out").Skip(1).FirstOrDefault()
        ?? Path.Combine(Path.GetTempPath(), "veffect-export");
    int vfail = VEffectSelfTest.Run((name, ok, detail) =>
        Console.WriteLine(ok ? $"  OK  {name}" : $"FAIL  {name}{(detail.Length > 0 ? ": " + detail : "")}"), dir);
    code |= vfail == 0 ? 0 : 1;
}
return code;
