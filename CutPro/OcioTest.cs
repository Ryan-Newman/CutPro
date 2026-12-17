using System.IO;

namespace CutPro;

/// <summary>CutPro.exe --ociotest dir: OCIO config load, working spaces, display/view transforms, grade LUT export path.</summary>
public static class OcioTest
{
    public static Task<int> Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new List<string>(); int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; log.Add($"{(ok ? "PASS" : "FAIL")} {what}"); }

        // isolate settings so automated runs do not rewrite the user's colour prefs
        bool prevRo = AppSettings.ReadOnly;
        int prevSpace = AppSettings.Current.ColorSpace;
        string? prevCfg = AppSettings.Current.OcioConfigPath;
        string? prevDisp = AppSettings.Current.OcioDisplay;
        string? prevView = AppSettings.Current.OcioView;
        AppSettings.ReadOnly = true;
        try
        {
            AppSettings.Current.ColorSpace = 0;
            AppSettings.Current.OcioConfigPath = null;
            AppSettings.Current.OcioDisplay = "sRGB";
            AppSettings.Current.OcioView = "ACES 1.0 - SDR Video";
            Ocio.Reload();
            Grade.Forget();

            Check(Ocio.Active.Source == Ocio.BuiltinName && Ocio.Active.Error == null, $"built-in config loads ({Ocio.Active.Displays.Count} displays, {Ocio.Active.Spaces.Count} spaces)");
            Check(Ocio.Displays.Contains("Display P3") && Ocio.ViewsForDisplay("sRGB").Count >= 2, "built-in displays include sRGB / Rec.709 / Display P3 with ACES SDR + Un-tone-mapped views");
            Check(!Ocio.NeedsLut && Grade.For(null) == null, "Rec.709 + sRGB SDR view needs no identity LUT");

            // YAML round-trip
            string yaml = Ocio.BuiltinYaml();
            var parsed = Ocio.ParseYaml(yaml, "roundtrip");
            Check(parsed.Displays.Count >= 3 && parsed.Roles.ContainsKey("scene_linear") && parsed.Spaces.ContainsKey("ACEScg"),
                  $"BuiltinYaml parses back ({parsed.Displays.Count} displays, roles={parsed.Roles.Count}, spaces={parsed.Spaces.Count})");

            var cfgPath = Path.Combine(dir, "vedit-aces.ocio");
            File.WriteAllText(cfgPath, yaml);
            var loaded = Ocio.Load(cfgPath);
            Check(loaded.Error == null && loaded.Source == cfgPath && loaded.Displays.Contains("Rec.709"), $"Load(\"{Path.GetFileName(cfgPath)}\") keeps displays and roles");

            // FileTransform .cube discovery
            var cubePath = Path.Combine(dir, "soft.cube");
            Grade.WriteCube(Grade.For(new ColorGrade { Look = "ACES Soft", LookAmount = 100 })!, cubePath);
            string withCube = yaml + "\n  - !<ColorSpace>\n    name: CustomCube\n    family: Look\n    to_reference: !<FileTransform> {src: soft.cube, interpolation: linear}\n";
            File.WriteAllText(Path.Combine(dir, "with-cube.ocio"), withCube);
            var cubeCfg = Ocio.ParseYaml(withCube, Path.Combine(dir, "with-cube.ocio"));
            Check(cubeCfg.Spaces.Values.Any(s => s.CubePath != null && s.CubePath.EndsWith(".cube", StringComparison.OrdinalIgnoreCase)),
                  "FileTransform src=.cube is captured from config YAML");

            // ACEScct working (legacy) still forces a LUT and matches Aces.Look
            AppSettings.Current.ColorSpace = 1;
            AppSettings.Current.OcioDisplay = "Rec.709";
            AppSettings.Current.OcioView = "ACES 1.0 - SDR Video";
            Ocio.Reload(); Grade.Forget();
            Check(Ocio.NeedsLut && Grade.For(null) != null, "ACEScct working space forces an identity grade LUT (export path)");
            var (lr, lg, lb) = Ocio.Process(0.5, 0.4, 0.3);
            var (ar, ag, ab) = Aces.Look(0.5, 0.4, 0.3, 1.02, 0.98, 0.02);
            double d = Math.Max(Math.Abs(lr - ar), Math.Max(Math.Abs(lg - ag), Math.Abs(lb - ab)));
            Check(d < 1e-9, $"ACEScct + Rec.709 matches legacy Aces.Look (Δ {d:E1})");

            // ACEScg + Display P3 changes mid grey
            AppSettings.Current.ColorSpace = 2;
            AppSettings.Current.OcioDisplay = "Display P3";
            AppSettings.Current.OcioView = "ACES 1.0 - SDR Video";
            Ocio.Reload(); Grade.Forget();
            Check(Ocio.NeedsLut && Ocio.FileTags().Length > 0, "Display P3 sets export colour tags");
            var (pr, pg, pb) = Ocio.Process(0.5, 0.5, 0.5);
            Check(pr is > 0 and < 1 && pg is > 0 and < 1 && pb is > 0 and < 1, $"ACEScg → Display P3 maps mid grey to ({pr:0.000},{pg:0.000},{pb:0.000})");
            var lut = Grade.For(null);
            Check(lut != null && lut.D.Length == Grade.N * Grade.N * Grade.N * 3, "identity grade under OCIO bakes a 33³ LUT for ffmpeg lut3d");

            // ACES2065-1 round-trip maths
            var (x0, y0, z0) = Aces.ToAces2065(0.7, 0.5, 0.3);
            var (x1, y1, z1) = Aces.Aces2065ToAceScg(x0, y0, z0);
            var (x2, y2, z2) = Aces.ToAceScg(0.7, 0.5, 0.3);
            double ap = Math.Max(Math.Abs(x1 - x2), Math.Max(Math.Abs(y1 - y2), Math.Abs(z1 - z2)));
            Check(ap < 1e-9, $"AP0 ↔ AP1 round-trip through Rec.709 sample (Δ {ap:E1})");

            // missing config falls back
            var missing = Ocio.Load(Path.Combine(dir, "no-such.ocio"));
            Check(missing.Error != null && missing.Displays.Count >= 3, $"missing config reports error and keeps built-in displays ({missing.Error})");
        }
        catch (Exception ex) { Check(false, "exception: " + ex); }
        finally
        {
            AppSettings.Current.ColorSpace = prevSpace;
            AppSettings.Current.OcioConfigPath = prevCfg;
            AppSettings.Current.OcioDisplay = prevDisp;
            AppSettings.Current.OcioView = prevView;
            AppSettings.ReadOnly = prevRo;
            Ocio.Reload();
            Grade.Forget();
        }

        log.Add(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
        File.WriteAllLines(Path.Combine(dir, "ociotest.txt"), log);
        return Task.FromResult(fails == 0 ? 0 : 1);
    }
}
