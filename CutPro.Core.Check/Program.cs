using CutPro;

int code = CoreSelfTest.Run();
if (args.Contains("--mobile-export"))
    code |= await MobileSelfTest.RunExportAsync();
return code;
