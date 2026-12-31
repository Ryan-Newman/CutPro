using CutPro;

int code = CoreSelfTest.Run();
if (args.Contains("--mobile-export") || args.Contains("--mobile-export-android") || args.Contains("--mobile-export-ios"))
    code |= await MobileSelfTest.RunExportAsync();
return code;
