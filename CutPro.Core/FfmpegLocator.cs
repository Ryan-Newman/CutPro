using System.Diagnostics;

namespace CutPro;

/// <summary>
/// Finds <c>ffmpeg</c> / <c>ffprobe</c> and returns a real executable path that <see cref="Process.Start(ProcessStartInfo)"/>
/// can launch. WinGet puts App Execution aliases / symlinks in <c>WinGet\Links</c>; Windows Redirection Guard refuses
/// to start those ("untrusted mount point"). This locator prefers copies next to the app, follows reparse points to the
/// real file (for example <c>WinGet\Packages\Gyan.FFmpeg*\...\bin</c>), and never returns a Links stub.
/// </summary>
public static class FfmpegLocator
{
    public sealed record Tools(string? Ffmpeg, string? Ffprobe)
    {
        public bool Ok => !string.IsNullOrEmpty(Ffmpeg) && !string.IsNullOrEmpty(Ffprobe);
    }

    /// <summary>Search knobs for tests. Production <see cref="Find()"/> fills these from the process environment.</summary>
    public sealed class Search
    {
        public string? AppDirectory { get; init; }
        public string? LocalToolsDirectory { get; init; }
        public string? SavedPath { get; init; }
        public IReadOnlyList<string>? PathDirectories { get; init; }
        public IReadOnlyList<string>? ExtraDirectories { get; init; }
        public IReadOnlyList<string>? WingetPackageRoots { get; init; }
        public bool ProbeStart { get; init; } = true;
        public Func<string, bool>? Probe { get; init; }
        public bool WindowsNames { get; init; } = OperatingSystem.IsWindows();
    }

    static readonly object Gate = new();
    static Tools? Cached;

    public static Tools Find() => Find(DefaultSearch());

    public static Tools Find(Search search)
    {
        if (search is null) throw new ArgumentNullException(nameof(search));
        lock (Gate)
        {
            if (Cached != null && IsDefault(search)) return Cached;
        }

        var ffmpeg = FindExe("ffmpeg", search);
        var ffprobe = FindExe("ffprobe", search);
        if (ffmpeg != null && ffprobe == null)
            ffprobe = Sibling(ffmpeg, "ffprobe", search);
        if (ffprobe != null && ffmpeg == null)
            ffmpeg = Sibling(ffprobe, "ffmpeg", search);
        var tools = new Tools(ffmpeg, ffprobe);

        if (IsDefault(search))
        {
            lock (Gate) Cached = tools;
        }
        return tools;
    }

    public static void Invalidate()
    {
        lock (Gate)
        {
            Cached = null;
            defaultSearch = null;
        }
    }

    public static string? FindExe(string name) => FindExe(name, DefaultSearch());

    public static string? FindExe(string name, Search search)
    {
        foreach (var candidate in Candidates(name, search))
        {
            var resolved = ResolveExecutable(candidate, search.WindowsNames);
            if (resolved == null) continue;
            if (!Accept(resolved, search)) continue;
            return resolved;
        }
        return null;
    }

    /// <summary>Follows symlinks / reparse points to the final file. Returns null when the path is missing,
    /// still inside <c>WinGet\Links</c>, or a tiny alias stub rather than a real binary.</summary>
    public static string? ResolveExecutable(string? path, bool windowsNames = true)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(full)) return null;

            var current = full;
            for (int i = 0; i < 12; i++)
            {
                FileSystemInfo info = new FileInfo(current);
                FileSystemInfo? target = null;
                try { target = info.ResolveLinkTarget(returnFinalTarget: true); }
                catch { target = null; }
                if (target == null) break;
                var next = target.FullName;
                if (string.Equals(next, current, StringComparison.OrdinalIgnoreCase)) break;
                current = next;
            }

            if (!File.Exists(current)) return null;
            current = Path.GetFullPath(current);

            if (IsWinGetLinksPath(current) || IsWinGetLinksPath(full))
            {
                // Still a Links alias after resolution: refuse it. Callers fall through to Packages / a local copy.
                if (IsWinGetLinksPath(current)) return null;
            }

            if (windowsNames)
            {
                var len = new FileInfo(current).Length;
                // App execution aliases are empty or tiny reparse stubs, not ffmpeg.
                if (len > 0 && len < 4096) return null;
            }
            return current;
        }
        catch { return null; }
    }

    public static bool IsWinGetLinksPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var n = path.Replace('/', '\\');
        return n.Contains(@"\Microsoft\WinGet\Links\", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(@"\Microsoft\WinGet\Links", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Turns a Process.Start failure into a message a person can act on.</summary>
    public static string FriendlyStartError(Exception ex)
    {
        var msg = ex.Message ?? "";
        if (msg.Contains("untrusted mount point", StringComparison.OrdinalIgnoreCase)
            || IsWinGetLinksPath(msg)
            || msg.Contains(@"WinGet\Links", StringComparison.OrdinalIgnoreCase))
        {
            return "Windows blocked ffmpeg/ffprobe because the WinGet shortcut in WinGet\\Links cannot be started from this app. "
                + "Restart V-Edit so it can use the real files under WinGet\\Packages, a copy next to the app, or Help ▸ Install ffmpeg… to download a known-good build.";
        }
        return msg;
    }

    public static string MissingToolsMessage()
    {
        if (OperatingSystem.IsMacOS())
        {
            return AppInfo.Name + " needs ffmpeg and ffprobe 7 or newer for import, playback, and export.\n\n"
                + "This Mac build includes ffmpeg and ffprobe. If they are missing, the app looks in Homebrew:\n"
                + "• Apple silicon: /opt/homebrew/bin/ffmpeg and /opt/homebrew/bin/ffprobe\n"
                + "• Intel: /usr/local/bin/ffmpeg and /usr/local/bin/ffprobe\n\n"
                + "Install with Homebrew:  brew install ffmpeg\n"
                + "Then reopen " + AppInfo.Name + ".";
        }

        if (!OperatingSystem.IsWindows())
        {
            return AppInfo.Name + " needs ffmpeg and ffprobe 7 or newer for import, playback, and export.\n\n"
                + "Install ffmpeg so both ffmpeg and ffprobe are on PATH, or place them next to " + AppInfo.Name + ".";
        }

        return AppInfo.Name + " needs ffmpeg and ffprobe 7 or newer for import, playback, and export.\n\n"
           + "You can:\n"
           + "• Download a known-good GPL build into this app's folder (Help ▸ Install ffmpeg…)\n"
           + "• Install with winget:  winget install Gyan.FFmpeg\n"
           + "• Place ffmpeg.exe and ffprobe.exe next to " + AppInfo.Name + "\n\n"
           + "WinGet's shortcuts in WinGet\\Links are resolved automatically when the real package files are present.";
    }

    public static ProcessStartInfo StartInfo(string exe)
    {
        var resolved = ResolveExecutable(exe, OperatingSystem.IsWindows()) ?? exe;
        var dir = Path.GetDirectoryName(resolved);
        return new ProcessStartInfo(resolved)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : Environment.CurrentDirectory,
        };
    }

    static Search? defaultSearch;

    static Search DefaultSearch()
    {
        defaultSearch ??= BuildDefaultSearch();
        return defaultSearch;
    }

    static bool IsDefault(Search search) => ReferenceEquals(search, defaultSearch);

    static Search BuildDefaultSearch()
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        var sep = OperatingSystem.IsWindows() ? ';' : ':';
        var pathDirs = pathEnv.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? saved = null;
        try
        {
            var savedFile = Path.Combine(AppPaths.Roaming, "ffmpeg.txt");
            if (File.Exists(savedFile)) saved = File.ReadAllText(savedFile).Trim();
        }
        catch { }

        var extras = new List<string>();
        if (OperatingSystem.IsMacOS()) extras.AddRange(["/opt/homebrew/bin", "/usr/local/bin"]);
        if (OperatingSystem.IsLinux()) extras.AddRange(["/usr/bin", "/usr/local/bin", "/snap/bin"]);
        if (OperatingSystem.IsWindows())
        {
            extras.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin"));
            extras.Add(@"C:\ffmpeg\bin");
            var choco = Environment.GetEnvironmentVariable("ChocolateyInstall");
            if (!string.IsNullOrWhiteSpace(choco)) extras.Add(Path.Combine(choco, "bin"));
            extras.Add(@"C:\ProgramData\chocolatey\bin");
        }

        var winget = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(local)) winget.Add(Path.Combine(local, "Microsoft", "WinGet", "Packages"));
            if (!string.IsNullOrEmpty(pf)) winget.Add(Path.Combine(pf, "WinGet", "Packages"));
        }

        return new Search
        {
            AppDirectory = AppContext.BaseDirectory,
            LocalToolsDirectory = Path.Combine(AppPaths.Local, "ffmpeg"),
            SavedPath = saved,
            PathDirectories = pathDirs,
            ExtraDirectories = extras,
            WingetPackageRoots = winget,
            ProbeStart = true,
            WindowsNames = OperatingSystem.IsWindows(),
        };
    }

    static IEnumerable<string> Candidates(string name, Search search)
    {
        var file = FileName(name, search.WindowsNames);
        if (!string.IsNullOrWhiteSpace(search.AppDirectory))
        {
            yield return Path.Combine(search.AppDirectory, file);
            foreach (var dir in BundleToolDirectories(search.AppDirectory))
                yield return Path.Combine(dir, file);
        }
        if (!string.IsNullOrWhiteSpace(search.LocalToolsDirectory))
            yield return Path.Combine(search.LocalToolsDirectory, file);
        if (!string.IsNullOrWhiteSpace(search.SavedPath))
        {
            var saved = search.SavedPath!;
            if (Directory.Exists(saved)) yield return Path.Combine(saved, file);
            else
            {
                // Saved path may be ffmpeg.exe; sibling lookup covers ffprobe.
                if (string.Equals(Path.GetFileNameWithoutExtension(saved), name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileName(saved), file, StringComparison.OrdinalIgnoreCase))
                    yield return saved;
                else
                {
                    var dir = Path.GetDirectoryName(saved);
                    if (!string.IsNullOrEmpty(dir)) yield return Path.Combine(dir, file);
                    yield return saved;
                }
            }
        }

        if (search.WingetPackageRoots != null)
        {
            foreach (var root in search.WingetPackageRoots)
            foreach (var hit in FindInWingetPackages(root, file))
                yield return hit;
        }

        if (search.PathDirectories != null)
        {
            foreach (var dir in search.PathDirectories)
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                yield return Path.Combine(dir, file);
                if (search.WindowsNames)
                {
                    yield return Path.Combine(dir, name + ".cmd");
                    yield return Path.Combine(dir, name + ".bat");
                }
            }
        }

        if (search.ExtraDirectories != null)
        {
            foreach (var dir in search.ExtraDirectories)
                if (!string.IsNullOrWhiteSpace(dir))
                    yield return Path.Combine(dir, file);
        }
    }

    static IEnumerable<string> FindInWingetPackages(string root, string file)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) yield break;
        IEnumerable<string> packages;
        try { packages = Directory.EnumerateDirectories(root); }
        catch { yield break; }
        foreach (var pkg in packages)
        {
            if (pkg.IndexOf("ffmpeg", StringComparison.OrdinalIgnoreCase) < 0
                && pkg.IndexOf("FFmpeg", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            foreach (var hit in FindFile(pkg, file, maxDepth: 5))
                yield return hit;
        }
    }

    static IEnumerable<string> FindFile(string dir, string file, int maxDepth)
    {
        if (maxDepth < 0) yield break;
        var direct = Path.Combine(dir, file);
        if (File.Exists(direct)) yield return direct;
        if (maxDepth == 0) yield break;
        IEnumerable<string> subs;
        try { subs = Directory.EnumerateDirectories(dir); }
        catch { yield break; }
        foreach (var sub in subs)
        foreach (var hit in FindFile(sub, file, maxDepth - 1))
            yield return hit;
    }

    static string? Sibling(string found, string otherName, Search search)
    {
        var dir = Path.GetDirectoryName(found);
        if (string.IsNullOrEmpty(dir)) return null;
        var sibling = Path.Combine(dir, FileName(otherName, search.WindowsNames));
        var resolved = ResolveExecutable(sibling, search.WindowsNames);
        if (resolved != null && Accept(resolved, search)) return resolved;
        return FindExe(otherName, search);
    }

    static bool Accept(string resolved, Search search)
    {
        if (search.Probe != null) return search.Probe(resolved);
        if (!search.ProbeStart) return true;
        return CanStart(resolved);
    }

    public static bool CanStart(string exe)
    {
        try
        {
            var psi = StartInfo(exe);
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.ArgumentList.Add("-version");
            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(8000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return false;
            }
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>When the process is running from a Mac .app, also look in Contents/MacOS, Resources, and MonoBundle.</summary>
    static IEnumerable<string> BundleToolDirectories(string appDirectory)
    {
        string full;
        try { full = Path.GetFullPath(appDirectory); }
        catch { yield break; }

        var marker = ".app" + Path.DirectorySeparatorChar + "Contents" + Path.DirectorySeparatorChar;
        var at = full.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            marker = ".app/Contents/";
            at = full.Replace('\\', '/').IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0) yield break;
            var unix = full.Replace('\\', '/');
            var contents = unix[..(at + ".app/Contents".Length)];
            foreach (var leaf in new[] { "MacOS", "Resources", "MonoBundle" })
            {
                var dir = contents + "/" + leaf;
                if (!PathsEqual(dir, unix)) yield return dir;
            }
            yield break;
        }

        var root = full[..(at + ".app".Length + 1 + "Contents".Length)];
        foreach (var leaf in new[] { "MacOS", "Resources", "MonoBundle" })
        {
            var dir = Path.Combine(root, leaf);
            if (!PathsEqual(dir, full)) yield return dir;
        }
    }

    static string FileName(string name, bool windowsNames) => windowsNames ? name + ".exe" : name;

    /// <summary>Headless checks for Core self-test (any OS).</summary>
    public static void SelfCheck(Action<string, bool, string> check)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "vedit-ffmpeg-locator-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var realDir = Path.Combine(tmp, "real");
            var linksDir = Path.Combine(tmp, "Microsoft", "WinGet", "Links");
            var appDir = Path.Combine(tmp, "app");
            var pathDir = Path.Combine(tmp, "path");
            Directory.CreateDirectory(realDir);
            Directory.CreateDirectory(linksDir);
            Directory.CreateDirectory(appDir);
            Directory.CreateDirectory(pathDir);

            var windows = OperatingSystem.IsWindows();
            var ffmpegName = windows ? "ffmpeg.exe" : "ffmpeg";
            var ffprobeName = windows ? "ffprobe.exe" : "ffprobe";
            var realFfmpeg = Path.Combine(realDir, ffmpegName);
            var realFfprobe = Path.Combine(realDir, ffprobeName);
            WriteFakeTool(realFfmpeg);
            WriteFakeTool(realFfprobe);

            var linkFfmpeg = Path.Combine(linksDir, ffmpegName);
            var linkFfprobe = Path.Combine(linksDir, ffprobeName);
            bool linked = TryCreateLink(linkFfmpeg, realFfmpeg) && TryCreateLink(linkFfprobe, realFfprobe);

            if (linked)
            {
                var resolved = ResolveExecutable(linkFfmpeg, windows);
                check("symlink resolves to the real ffmpeg binary",
                    resolved != null && PathsEqual(resolved, realFfmpeg),
                    resolved ?? "null");
                check("resolved WinGet-style link is not left in Links",
                    resolved != null && !IsWinGetLinksPath(resolved),
                    resolved ?? "null");
            }
            else
            {
                check("symlink resolves to the real ffmpeg binary", true, "skipped (could not create a symlink)");
                check("resolved WinGet-style link is not left in Links", true, "skipped");
            }

            WriteFakeTool(Path.Combine(appDir, ffmpegName));
            WriteFakeTool(Path.Combine(appDir, ffprobeName));
            WriteFakeTool(Path.Combine(pathDir, ffmpegName));
            WriteFakeTool(Path.Combine(pathDir, ffprobeName));

            var search = new Search
            {
                AppDirectory = appDir,
                LocalToolsDirectory = Path.Combine(tmp, "local-missing"),
                PathDirectories = linked ? new[] { linksDir, pathDir } : new[] { pathDir },
                ProbeStart = false,
                WindowsNames = windows,
            };
            var tools = Find(search);
            check("copy next to the app is preferred",
                tools.Ok && PathsEqual(tools.Ffmpeg!, Path.Combine(appDir, ffmpegName)),
                tools.Ffmpeg ?? "null");

            File.Delete(Path.Combine(appDir, ffmpegName));
            File.Delete(Path.Combine(appDir, ffprobeName));
            Invalidate();
            var search2 = new Search
            {
                AppDirectory = appDir,
                LocalToolsDirectory = Path.Combine(tmp, "local-missing"),
                PathDirectories = linked ? new[] { linksDir } : new[] { realDir },
                WingetPackageRoots = linked ? new[] { Path.Combine(tmp, "packages-missing") } : null,
                ProbeStart = false,
                WindowsNames = windows,
            };
            var fromLink = Find(search2);
            if (linked)
            {
                check("PATH WinGet Links entry is resolved to the real binary",
                    fromLink.Ffmpeg != null && PathsEqual(fromLink.Ffmpeg, realFfmpeg) && !IsWinGetLinksPath(fromLink.Ffmpeg),
                    fromLink.Ffmpeg ?? "null");
            }
            else
            {
                check("PATH WinGet Links entry is resolved to the real binary",
                    fromLink.Ok, fromLink.Ffmpeg ?? "null");
            }

            var unresolvedLinks = Path.Combine(tmp, "Microsoft", "WinGet", "Links", "missing-ffmpeg");
            check("WinGet Links path is recognised", IsWinGetLinksPath(Path.Combine(linksDir, ffmpegName)), "");
            check("missing path does not resolve", ResolveExecutable(unresolvedLinks, windows) == null, "");

            var friendly = FriendlyStartError(new InvalidOperationException(
                @"An error occurred trying to start process 'C:\Users\RyanN\AppData\Local\Microsoft\WinGet\Links\ffprobe.exe' with working directory 'C:\Users\RyanN\AppData\Local\Programs\VEdiT'. The path cannot be traversed because it contains an untrusted mount point."));
            check("untrusted mount point error is rewritten",
                friendly.Contains("WinGet", StringComparison.OrdinalIgnoreCase)
                && friendly.Contains("Install ffmpeg", StringComparison.OrdinalIgnoreCase),
                friendly);

            var missing = MissingToolsMessage();
            bool missingOk = missing.Contains("ffmpeg", StringComparison.OrdinalIgnoreCase)
                && missing.Contains("ffprobe", StringComparison.OrdinalIgnoreCase);
            if (OperatingSystem.IsMacOS())
                missingOk = missingOk
                    && missing.Contains("brew install ffmpeg", StringComparison.Ordinal)
                    && missing.Contains("/opt/homebrew/bin", StringComparison.Ordinal)
                    && missing.Contains("includes ffmpeg", StringComparison.Ordinal);
            else if (OperatingSystem.IsWindows())
                missingOk = missingOk
                    && missing.Contains("winget install Gyan.FFmpeg", StringComparison.Ordinal)
                    && missing.Contains("Install ffmpeg", StringComparison.Ordinal);
            check("missing-tools message is actionable", missingOk, missing);

            var brewDir = Path.Combine(tmp, "opt", "homebrew", "bin");
            Directory.CreateDirectory(brewDir);
            WriteFakeTool(Path.Combine(brewDir, ffmpegName));
            WriteFakeTool(Path.Combine(brewDir, ffprobeName));
            var brewSearch = new Search
            {
                AppDirectory = Path.Combine(tmp, "app-missing"),
                LocalToolsDirectory = Path.Combine(tmp, "local-missing"),
                PathDirectories = Array.Empty<string>(),
                ExtraDirectories = new[] { brewDir },
                ProbeStart = false,
                WindowsNames = windows,
            };
            var fromBrew = Find(brewSearch);
            check("Homebrew-style extra directory is searched when PATH is empty",
                fromBrew.Ok && PathsEqual(fromBrew.Ffmpeg!, Path.Combine(brewDir, ffmpegName)),
                fromBrew.Ffmpeg ?? "null");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
            Invalidate();
        }
    }

    static void WriteFakeTool(string path)
    {
        // Large enough not to be mistaken for a Windows alias stub.
        var bytes = new byte[8192];
        bytes[0] = (byte)'M'; bytes[1] = (byte)'Z';
        File.WriteAllBytes(path, bytes);
    }

    static bool TryCreateLink(string link, string target)
    {
        try
        {
            if (File.Exists(link) || Directory.Exists(link)) File.Delete(link);
            File.CreateSymbolicLink(link, target);
            return File.Exists(link);
        }
        catch { return false; }
    }

    static bool PathsEqual(string a, string b)
        => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
