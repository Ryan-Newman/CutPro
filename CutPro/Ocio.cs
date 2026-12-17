using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CutPro;

/// <summary>
/// OCIO-style colour management beyond the ACEScct filmic look: load a config (built-in ACES-compatible, or a user
/// <c>.ocio</c> / YAML file), choose a working space and a display/view, and bake the transform into grade LUTs so
/// preview = export (<c>ffmpeg lut3d</c>). Not a native OpenColorIO binding — known ACES / Rec.709 / Display P3
/// spaces use MatrixTransform maths; FileTransform <c>.cube</c> paths from a config are loaded with
/// <see cref="Grade.Cube"/>. Sequence ▸ Settings → Colour.
/// </summary>
public static class Ocio
{
    public const string BuiltinName = "VEdiT ACES (built-in)";

    /// <summary>Working spaces offered in Sequence settings (indices match <see cref="AppSettings.ColorSpace"/>).</summary>
    public static readonly string[] WorkingSpaces =
    {
        "Rec.709 (display)",
        "ACEScct (filmic)",
        "ACEScg (linear AP1)",
        "ACES2065-1 (AP0)",
    };

    /// <summary>Display devices from the active config (falls back to built-in names).</summary>
    public static IReadOnlyList<string> Displays => Active.Displays.Count > 0 ? Active.Displays : Builtin.Displays;

    public sealed class Config
    {
        public string Source = BuiltinName;          // path or built-in label
        public string Version = "2";
        public readonly List<string> Displays = new();
        public readonly Dictionary<string, List<string>> Views = new(StringComparer.OrdinalIgnoreCase); // display → view names
        public readonly Dictionary<string, string> Roles = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Space> Spaces = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Looks = new();
        public string? Error;
    }

    public sealed class Space
    {
        public string Name = "";
        public string Family = "";
        public bool IsData;
        public string? CubePath;                     // FileTransform src
        public double[]? ToRef;                      // 3×3 row-major → reference (AP0)
        public double[]? FromRef;                    // 3×3 row-major ← reference
    }

    static Config? active;
    static string? activeKey;
    static Grade.CubeFile? fileCube;
    static string? fileCubePath;

    /// <summary>Active config (built-in until a user path loads).</summary>
    public static Config Active
    {
        get
        {
            string key = AppSettings.Current.OcioConfigPath?.Trim() ?? "";
            if (active != null && activeKey == key) return active;
            activeKey = key;
            active = string.IsNullOrEmpty(key) ? Builtin : Load(key);
            fileCube = null; fileCubePath = null;
            return active;
        }
    }

    public static void Reload() { active = null; activeKey = null; fileCube = null; fileCubePath = null; Grade.Forget(); }

    public static int WorkingIndex
    {
        get => Math.Clamp(AppSettings.Current.ColorSpace, 0, WorkingSpaces.Length - 1);
        set { AppSettings.Current.ColorSpace = Math.Clamp(value, 0, WorkingSpaces.Length - 1); AppSettings.Save(); }
    }

    public static string WorkingName => WorkingSpaces[WorkingIndex];

    public static string DisplayName
    {
        get
        {
            var d = AppSettings.Current.OcioDisplay?.Trim();
            var list = Displays;
            if (!string.IsNullOrEmpty(d) && list.Any(x => x.Equals(d, StringComparison.OrdinalIgnoreCase))) return list.First(x => x.Equals(d, StringComparison.OrdinalIgnoreCase));
            return list.Count > 0 ? list[0] : "sRGB";
        }
        set { AppSettings.Current.OcioDisplay = value; AppSettings.Save(); }
    }

    public static IReadOnlyList<string> ViewsForDisplay(string display)
    {
        if (Active.Views.TryGetValue(display, out var v) && v.Count > 0) return v;
        if (Builtin.Views.TryGetValue(display, out var b) && b.Count > 0) return b;
        return new[] { "ACES 1.0 - SDR Video", "Un-tone-mapped" };
    }

    public static string ViewName
    {
        get
        {
            var views = ViewsForDisplay(DisplayName);
            var v = AppSettings.Current.OcioView?.Trim();
            if (!string.IsNullOrEmpty(v) && views.Any(x => x.Equals(v, StringComparison.OrdinalIgnoreCase)))
                return views.First(x => x.Equals(v, StringComparison.OrdinalIgnoreCase));
            return views[0];
        }
        set { AppSettings.Current.OcioView = value; AppSettings.Save(); }
    }

    /// <summary>True when the working space or display/view needs a LUT on identity grades (preview = export).</summary>
    public static bool NeedsLut => WorkingIndex != 0 || !IsDefaultDisplayView;

    /// <summary>Default monitoring: sRGB / Rec.709 + ACES SDR view (or Un-tone-mapped on Rec.709 working).</summary>
    public static bool IsDefaultDisplayView
    {
        get
        {
            string d = DisplayName, v = ViewName;
            bool sdrMon = d.Equals("sRGB", StringComparison.OrdinalIgnoreCase) || d.Equals("Rec.709", StringComparison.OrdinalIgnoreCase);
            if (!sdrMon) return false;
            if (WorkingIndex == 0) return v.Contains("Un-tone", StringComparison.OrdinalIgnoreCase) || v.Contains("Raw", StringComparison.OrdinalIgnoreCase)
                || v.Equals("ACES 1.0 - SDR Video", StringComparison.OrdinalIgnoreCase); // Rec.709 working + SDR view ≈ identity
            return false;
        }
    }

    /// <summary>Signature fragment for grade LUT cache keys.</summary>
    public static string Signature =>
        $"|ocio:{WorkingIndex}|{DisplayName}|{ViewName}|{Active.Source}";

    /// <summary>ffmpeg colour tags when the chosen display is wide-gamut (empty for Rec.709 / sRGB).</summary>
    public static string[] FileTags()
    {
        string d = DisplayName;
        if (d.Contains("P3", StringComparison.OrdinalIgnoreCase))
            return new[] { "-color_primaries", "smpte432", "-color_trc", "iec61966-2-1", "-colorspace", "rgb", "-color_range", "tv" };
        return Array.Empty<string>();
    }

    /// <summary>Display-referred Rec.709 RGB (0…1) → working space → chosen display/view (still 0…1 for the SDR monitors we ship).</summary>
    public static (double r, double g, double b) Process(double r, double g, double b)
    {
        if (!NeedsLut) return (r, g, b);

        // Legacy ACEScct + SDR monitor: keep the exact filmic look that shipped with Aces.Working (preview = export unchanged).
        string d = DisplayName;
        bool sdrMon = d.Equals("sRGB", StringComparison.OrdinalIgnoreCase) || d.Equals("Rec.709", StringComparison.OrdinalIgnoreCase);
        if (WorkingIndex == 1 && sdrMon && ConfigCube() == null)
            return Aces.Look(r, g, b, 1.02, 0.98, 0.02);

        // 1. into working space (from display-referred Rec.709)
        var (wr, wg, wb) = ToWorking(r, g, b);

        // 2. optional FileTransform look cube from the config (applied in working / reference)
        if (ConfigCube() is { } cube)
        {
            var (cr, cg, cb) = cube.Sample(Clamp01(wr), Clamp01(wg), Clamp01(wb));
            wr = cr; wg = cg; wb = cb;
        }

        // 3. display / view (ODT)
        return FromWorkingToDisplay(wr, wg, wb);
    }

    // ---------------- transforms ----------------

    static (double r, double g, double b) ToWorking(double r, double g, double b) => WorkingIndex switch
    {
        1 => Aces.ToAceScct(r, g, b),                 // log AP1
        2 => Aces.ToAceScg(r, g, b),                  // linear AP1
        3 => Aces.ToAces2065(r, g, b),                // linear AP0
        _ => (r, g, b),
    };

    static (double r, double g, double b) FromWorkingToDisplay(double r, double g, double b)
    {
        string view = ViewName;
        bool raw = view.Contains("Un-tone", StringComparison.OrdinalIgnoreCase) || view.Contains("Raw", StringComparison.OrdinalIgnoreCase);
        string d = DisplayName;
        bool sdrRec = d.Equals("sRGB", StringComparison.OrdinalIgnoreCase) || d.Equals("Rec.709", StringComparison.OrdinalIgnoreCase);

        // Rec.709 working + SDR monitor: keep the legacy identity / mild filmic path (no AP1 round-trip)
        if (WorkingIndex == 0 && sdrRec)
        {
            if (raw || view.Equals("ACES 1.0 - SDR Video", StringComparison.OrdinalIgnoreCase))
                return (Clamp01(r), Clamp01(g), Clamp01(b));
            return Aces.Look(r, g, b, 1.02, 0.98, 0.02);
        }

        // into linear AP1 for the ODT
        double lr, lg, lb;
        switch (WorkingIndex)
        {
            case 1: (lr, lg, lb) = Aces.AceScctToLinear(r, g, b); break;
            case 2: lr = r; lg = g; lb = b; break;
            case 3: (lr, lg, lb) = Aces.Aces2065ToAceScg(r, g, b); break;
            default: (lr, lg, lb) = Aces.Rec709ToAp1(Aces.Lin709(r), Aces.Lin709(g), Aces.Lin709(b)); break;
        }

        if (!raw)
        {
            // ACES 1.0 SDR-video style: filmic RRT/ODT approximation in AP1, then display primaries
            (lr, lg, lb) = Aces.FilmicOdt(lr, lg, lb);
        }
        return EncodeDisplay(lr, lg, lb);
    }

    static (double r, double g, double b) EncodeDisplay(double lr, double lg, double lb)
    {
        string d = DisplayName;
        if (d.Contains("P3", StringComparison.OrdinalIgnoreCase))
        {
            var (pr, pg, pb) = Aces.Ap1ToP3(lr, lg, lb);
            return (EncSrgb(pr), EncSrgb(pg), EncSrgb(pb));
        }
        // sRGB / Rec.709 monitors share Rec.709 primaries; sRGB uses the IEC EOTF, Rec.709 approx γ2.4
        var (rr, rg, rb) = Aces.Ap1ToRec709(lr, lg, lb);
        if (d.Equals("sRGB", StringComparison.OrdinalIgnoreCase))
            return (EncSrgb(rr), EncSrgb(rg), EncSrgb(rb));
        return (Aces.Enc709(rr), Aces.Enc709(rg), Aces.Enc709(rb));
    }

    static double EncSrgb(double v)
    {
        v = Math.Max(0, v);
        return Clamp01(v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055);
    }

    static double Clamp01(double v) => Math.Clamp(v, 0, 1);

    static Grade.CubeFile? ConfigCube()
    {
        // Prefer a look / space FileTransform that matches the working role
        string? path = null;
        foreach (var s in Active.Spaces.Values)
        {
            if (string.IsNullOrEmpty(s.CubePath)) continue;
            if (WorkingIndex == 1 && s.Name.Contains("ACEScct", StringComparison.OrdinalIgnoreCase)) { path = s.CubePath; break; }
            if (WorkingIndex == 2 && s.Name.Contains("ACEScg", StringComparison.OrdinalIgnoreCase)) { path = s.CubePath; break; }
            path ??= s.CubePath;
        }
        if (path == null) return null;
        if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(AppSettings.Current.OcioConfigPath))
            path = Path.Combine(Path.GetDirectoryName(AppSettings.Current.OcioConfigPath)!, path);
        if (fileCube != null && fileCubePath == path) return fileCube;
        fileCubePath = path;
        fileCube = Grade.Cube(path);
        return fileCube;
    }

    // ---------------- config load ----------------

    static Config? builtin;
    public static Config Builtin => builtin ??= BuildBuiltin();

    static Config BuildBuiltin()
    {
        var c = new Config { Source = BuiltinName, Version = "2" };
        c.Roles["scene_linear"] = "ACEScg";
        c.Roles["color_timing"] = "ACEScct";
        c.Roles["compositing_log"] = "ACEScct";
        c.Roles["default"] = "ACES2065-1";
        c.Roles["reference"] = "ACES2065-1";
        c.Roles["data"] = "Raw";
        foreach (var name in new[] { "sRGB", "Rec.709", "Display P3" })
        {
            c.Displays.Add(name);
            c.Views[name] = new List<string> { "ACES 1.0 - SDR Video", "Un-tone-mapped" };
        }
        void Space(string name, string family)
        {
            c.Spaces[name] = new Space { Name = name, Family = family };
        }
        Space("ACES2065-1", "ACES");
        Space("ACEScg", "ACES");
        Space("ACEScct", "ACES");
        Space("sRGB", "Display");
        Space("Rec.709", "Display");
        Space("Display P3", "Display");
        Space("Raw", "Data");
        c.Spaces["Raw"].IsData = true;
        c.Looks.Add("ACES Cinema");
        c.Looks.Add("ACES Soft");
        c.Looks.Add("ACES Contrast");
        return c;
    }

    /// <summary>Load an OCIO config file (YAML / .ocio). Unknown transform ops are skipped; displays, views, roles,
    /// colorspace names and FileTransform .cube paths are kept. On failure returns built-in with <see cref="Config.Error"/> set.</summary>
    public static Config Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return Err(path, "file not found");
            string text = File.ReadAllText(path);
            if (text.Length > 8_000_000) return Err(path, "file too large");
            var c = ParseYaml(text, path);
            if (c.Displays.Count == 0)
            {
                // still useful if it only listed colorspaces — keep built-in displays
                foreach (var d in Builtin.Displays) c.Displays.Add(d);
                foreach (var kv in Builtin.Views) c.Views[kv.Key] = kv.Value.ToList();
            }
            return c;
        }
        catch (Exception ex) { return Err(path, ex.Message); }
    }

    static Config Err(string path, string msg)
    {
        var c = BuildBuiltin();
        c.Source = path;
        c.Error = msg;
        return c;
    }

    /// <summary>Minimal OCIO YAML reader: displays/views, roles, colorspace names, FileTransform src=.cube.</summary>
    public static Config ParseYaml(string text, string source = BuiltinName)
    {
        var c = new Config { Source = source };
        var ver = Regex.Match(text, @"ocio_profile_version:\s*([0-9.]+)");
        if (ver.Success) c.Version = ver.Groups[1].Value;

        // roles: name: Space
        var roles = Regex.Match(text, @"roles:\s*\n((?:[ \t]+.+\n)+)", RegexOptions.Multiline);
        if (roles.Success)
        {
            foreach (Match m in Regex.Matches(roles.Groups[1].Value, @"^\s+([A-Za-z0-9_]+):\s*(.+)$", RegexOptions.Multiline))
                c.Roles[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim().Trim('"', '\'');
        }

        // displays: Name: / - !<View> {name: X, colorspace: Y}  OR  - name / colorspace lines
        var dispBlock = Regex.Match(text, @"displays:\s*\n((?:[ \t]+.+\n?)+)", RegexOptions.Multiline);
        if (dispBlock.Success)
        {
            string cur = "";
            foreach (var raw in dispBlock.Groups[1].Value.Split('\n'))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) continue;
                var head = Regex.Match(line, @"^  ([^\s][^:]*):\s*$");
                if (head.Success)
                {
                    cur = head.Groups[1].Value.Trim();
                    if (!c.Displays.Contains(cur, StringComparer.OrdinalIgnoreCase)) c.Displays.Add(cur);
                    if (!c.Views.ContainsKey(cur)) c.Views[cur] = new List<string>();
                    continue;
                }
                if (cur == "") continue;
                var view = Regex.Match(line, @"name:\s*([^,}]+)");
                if (view.Success)
                {
                    string vn = view.Groups[1].Value.Trim().Trim('"', '\'');
                    if (!c.Views[cur].Contains(vn, StringComparer.OrdinalIgnoreCase)) c.Views[cur].Add(vn);
                }
            }
        }

        // colorspaces: !<ColorSpace> blocks + FileTransform src=.cube
        foreach (Match block in Regex.Matches(text, @"-\s*!<ColorSpace>[\s\S]*?(?=-\s*!<ColorSpace>|\z)", RegexOptions.IgnoreCase))
            AddSpaceBlock(c, block.Value);
        foreach (Match m in Regex.Matches(text, @"(?m)^\s+name:\s*(.+)$"))
        {
            string name = m.Groups[1].Value.Trim().Trim('"', '\'');
            if (name.Length == 0 || c.Spaces.ContainsKey(name)) continue;
            if (name.Contains("ACES", StringComparison.OrdinalIgnoreCase) || name.Contains("Rec.", StringComparison.OrdinalIgnoreCase)
                || name.Contains("sRGB", StringComparison.OrdinalIgnoreCase) || name.Contains("P3", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Raw", StringComparison.OrdinalIgnoreCase) || name.Contains("Linear", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Cube", StringComparison.OrdinalIgnoreCase) || name.Contains("Custom", StringComparison.OrdinalIgnoreCase))
                c.Spaces[name] = new Space { Name = name };
        }
        foreach (Match m in Regex.Matches(text, @"FileTransform\s*\{[^}]*src:\s*([^,}]+)", RegexOptions.IgnoreCase))
        {
            string src = m.Groups[1].Value.Trim().Trim('"', '\'');
            if (!src.EndsWith(".cube", StringComparison.OrdinalIgnoreCase)) continue;
            var target = c.Spaces.Values.LastOrDefault(s => s.CubePath == null) ?? c.Spaces.Values.LastOrDefault();
            if (target != null) target.CubePath = src;
            else c.Spaces["FileTransform"] = new Space { Name = "FileTransform", CubePath = src };
        }

        foreach (Match m in Regex.Matches(text, @"(?m)^\s+name:\s*(ACES.+)$"))
        {
            string n = m.Groups[1].Value.Trim().Trim('"', '\'');
            if (!c.Looks.Contains(n, StringComparer.OrdinalIgnoreCase)) c.Looks.Add(n);
        }

        if (c.Displays.Count == 0)
        {
            foreach (var d in Builtin.Displays) c.Displays.Add(d);
            foreach (var kv in Builtin.Views) c.Views[kv.Key] = kv.Value.ToList();
        }
        return c;
    }

    static void AddSpaceBlock(Config c, string block)
    {
        var nm = Regex.Match(block, @"name:\s*(.+)");
        if (!nm.Success) return;
        string name = nm.Groups[1].Value.Trim().Trim('"', '\'');
        var sp = new Space { Name = name };
        var fam = Regex.Match(block, @"family:\s*(.+)");
        if (fam.Success) sp.Family = fam.Groups[1].Value.Trim().Trim('"', '\'');
        if (Regex.IsMatch(block, @"isdata:\s*true", RegexOptions.IgnoreCase)) sp.IsData = true;
        var cube = Regex.Match(block, @"src:\s*([^\s,}]+)");
        if (cube.Success)
        {
            string src = cube.Groups[1].Value.Trim().Trim('"', '\'');
            if (src.EndsWith(".cube", StringComparison.OrdinalIgnoreCase)) sp.CubePath = src;
        }
        c.Spaces[name] = sp;
    }

    /// <summary>Write the built-in config as OCIO YAML (for Save / hand-edit / Load round-trip).</summary>
    public static string BuiltinYaml()
    {
        var sb = new StringBuilder();
        sb.AppendLine("ocio_profile_version: 2");
        sb.AppendLine();
        sb.AppendLine("search_path: \"\"");
        sb.AppendLine("strictparsing: true");
        sb.AppendLine("luma: [0.2126, 0.7152, 0.0722]");
        sb.AppendLine();
        sb.AppendLine("roles:");
        foreach (var kv in Builtin.Roles) sb.AppendLine($"  {kv.Key}: {kv.Value}");
        sb.AppendLine();
        sb.AppendLine("displays:");
        foreach (var d in Builtin.Displays)
        {
            sb.AppendLine($"  {d}:");
            foreach (var v in Builtin.Views[d])
                sb.AppendLine($"    - !<View> {{name: {v}, colorspace: {d}}}");
        }
        sb.AppendLine();
        sb.AppendLine("colorspaces:");
        foreach (var s in Builtin.Spaces.Values)
        {
            sb.AppendLine("  - !<ColorSpace>");
            sb.AppendLine($"    name: {s.Name}");
            sb.AppendLine($"    family: {s.Family}");
            sb.AppendLine($"    equalitygroup: \"\"");
            sb.AppendLine($"    bitdepth: 32f");
            sb.AppendLine($"    isdata: {(s.IsData ? "true" : "false")}");
            sb.AppendLine($"    allocation: uniform");
        }
        return sb.ToString();
    }

    /// <summary>Status line for Sequence settings / task bar.</summary>
    public static string Label =>
        Active.Error != null
            ? $"{WorkingName} · {DisplayName} / {ViewName} (config: {Active.Error})"
            : $"{WorkingName} · {DisplayName} / {ViewName}";
}
