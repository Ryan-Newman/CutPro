using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace CutPro;

/// <summary>Published release metadata used by the Avalonia in-app updater. The WPF updater stays in CutPro/.</summary>
public sealed class DesktopRelease
{
    public string Version { get; init; } = "";
    public string? Product { get; init; }
    public string? Installer { get; init; }
    public string? Notes { get; init; }
    public string? Sha256 { get; init; }
    public long? SizeBytes { get; init; }
}

/// <summary>
/// In-app update check and verified download. Nothing opens a browser.
/// Windows can run the published installer after the SHA-256 matches.
/// A Mac package is applied only when release.json names one; Phase 4 adds Velopack.
/// </summary>
public static class DesktopUpdate
{
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        int cut = text.IndexOfAny(['-', '+']);
        if (cut >= 0) text = text[..cut];
        return Version.TryParse(text, out version!);
    }

    public static bool IsNewer(string? published, string? installed)
        => TryParseVersion(published, out var p) && TryParseVersion(installed, out var i) && p > i;

    public static DesktopRelease? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        if (json[0] == '\uFEFF') json = json[1..];
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var verEl)) return null;
            var version = verEl.ValueKind == JsonValueKind.String ? verEl.GetString() : verEl.ToString();
            if (string.IsNullOrWhiteSpace(version) || !TryParseVersion(version, out _)) return null;
            string? Str(string name) => root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
            long? size = null;
            if (root.TryGetProperty("sizeBytes", out var sizeEl))
            {
                if (sizeEl.ValueKind == JsonValueKind.Number && sizeEl.TryGetInt64(out var n)) size = n;
                else if (sizeEl.ValueKind == JsonValueKind.String && long.TryParse(sizeEl.GetString(), out var s)) size = s;
            }
            return new DesktopRelease
            {
                Version = version.Trim(),
                Product = Str("product"),
                Installer = Str("installer"),
                Notes = Str("notes"),
                Sha256 = Str("sha256")?.Trim().ToLowerInvariant(),
                SizeBytes = size,
            };
        }
        catch (JsonException) { return null; }
    }

    public static bool ProductMatches(DesktopRelease release)
        => string.IsNullOrWhiteSpace(release.Product)
           || string.Equals(release.Product.Trim(), AppInfo.Name, StringComparison.OrdinalIgnoreCase);

    public static bool IsHttpsUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public static bool Sha256LooksValid(string? hex)
        => hex is { Length: 64 } && hex.All(Uri.IsHexDigit);

    public static async Task<string> Sha256FileAsync(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string InstallerArguments(string installDir)
    {
        var dir = installDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return $"/SILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES /DIR=\"{dir}\"";
    }

    /// <summary>True when this OS can install the published package from inside the app.</summary>
    public static bool CanApply(DesktopRelease release)
    {
        if (!IsHttpsUrl(release.Installer) || !Sha256LooksValid(release.Sha256)) return false;
        if (OperatingSystem.IsWindows())
            return release.Installer!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        if (OperatingSystem.IsMacOS())
            return release.Installer!.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase)
                || release.Installer.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase)
                || release.Installer.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase)
                || release.Installer.Contains("osx", StringComparison.OrdinalIgnoreCase)
                || release.Installer.Contains("mac", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    public static async Task<DesktopRelease?> FetchAsync(CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"{AppInfo.Name}/{AppInfo.Version}");
        string json = await http.GetStringAsync(AppInfo.ReleaseUrl, ct).ConfigureAwait(false);
        var rel = Parse(json);
        return rel != null && ProductMatches(rel) ? rel : null;
    }

    public static async Task<(bool Ok, string Path, string Detail)> DownloadAsync(DesktopRelease rel, CancellationToken ct = default)
    {
        if (!IsHttpsUrl(rel.Installer)) return (false, "", "The published package URL is missing or is not HTTPS.");
        if (!Sha256LooksValid(rel.Sha256)) return (false, "", "This release has no SHA-256, so it will not be installed.");
        var dir = Path.Combine(Path.GetTempPath(), "vedit-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var name = Path.GetFileName(new Uri(rel.Installer!).AbsolutePath);
        if (string.IsNullOrWhiteSpace(name)) name = "V-Edit-Setup";
        var dest = Path.Combine(dir, name);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"{AppInfo.Name}/{AppInfo.Version}");
        using var resp = await http.GetAsync(rel.Installer, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return (false, "", $"Download failed (HTTP {(int)resp.StatusCode}).");
        await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var dst = File.Create(dest))
            await src.CopyToAsync(dst, ct).ConfigureAwait(false);
        if (rel.SizeBytes is long expect && new FileInfo(dest).Length != expect)
        {
            File.Delete(dest);
            return (false, "", "The download size does not match release.json. The current install was not changed.");
        }
        string hash = await Sha256FileAsync(dest, ct).ConfigureAwait(false);
        if (!string.Equals(hash, rel.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(dest);
            return (false, "", "The package SHA-256 does not match release.json. The download was discarded.");
        }
        return (true, dest, hash);
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        const string json = """
            {"product":"V-Edit","version":"1.0.16","installer":"https://example.test/V-Edit-Setup-1.0.16.exe","sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","sizeBytes":12,"notes":"Test"}
            """;
        var rel = Parse(json);
        One("updater parses release.json", rel != null && rel.Version == "1.0.16" && ProductMatches(rel));
        One("updater sees a newer version", IsNewer("1.0.16", "1.0.15") && !IsNewer("1.0.15", "1.0.15"));
        One("updater rejects a non-https package", !IsHttpsUrl("http://example.test/setup.exe"));
        One("updater accepts a 64-digit hash", rel != null && Sha256LooksValid(rel.Sha256));
        One("Windows installer arguments stay silent", InstallerArguments(@"C:\Program Files\V-Edit").Contains("/SILENT"));
        One("a Windows exe is not treated as a Mac package", rel != null && (!OperatingSystem.IsMacOS() || !CanApply(rel)));
        var mac = Parse("""{"product":"V-Edit","version":"1.0.16","installer":"https://example.test/V-Edit-osx-arm64.dmg","sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""");
        One("a Mac DMG can be applied on macOS", mac != null && (!OperatingSystem.IsMacOS() || CanApply(mac)));
        return fail;
    }
}
