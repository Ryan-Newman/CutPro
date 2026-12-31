using System.Net.Http;
using System.Text.Json;
using System.Windows;

namespace CutPro;

/// <summary>Published <c>release.json</c> from the marketing site.</summary>
public sealed class PublishedRelease
{
    public string Version { get; init; } = "";
    public string? Product { get; init; }
    public string? Installer { get; init; }
    public string? Notes { get; init; }
    public string? Sha256 { get; init; }
    public long? SizeBytes { get; init; }
}

/// <summary>Looks up the live release metadata and, when the user opts in, installs it from inside the app.
/// Fetch failures and a current install stay silent on startup. Updates are never applied without Update now.</summary>
public static class UpdateCheck
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        int cut = text.IndexOfAny(['-', '+']);
        if (cut >= 0) text = text[..cut];
        if (!Version.TryParse(text, out var parsed) || parsed is null) return false;
        version = parsed;
        return true;
    }

    /// <summary>True when <paramref name="published"/> is a strictly newer dotted version than <paramref name="installed"/>.</summary>
    public static bool IsNewer(string? published, string? installed)
        => TryParseVersion(published, out var p) && TryParseVersion(installed, out var i) && p > i;

    public static PublishedRelease? Parse(string? json)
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
            var sha = Str("sha256")?.Trim().ToLowerInvariant();
            return new PublishedRelease
            {
                Version = version.Trim(),
                Product = Str("product"),
                Installer = Str("installer"),
                Notes = Str("notes"),
                Sha256 = sha,
                SizeBytes = size,
            };
        }
        catch (JsonException) { return null; }
    }

    public static bool ProductMatches(PublishedRelease release)
        => string.IsNullOrWhiteSpace(release.Product)
           || string.Equals(release.Product.Trim(), AppInfo.Name, StringComparison.OrdinalIgnoreCase);

    public static bool IsHttpsUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public static async Task<PublishedRelease?> FetchAsync(CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, AppInfo.ReleaseUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", $"{AppInfo.Name}/{AppInfo.Version}");
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var rel = Parse(json);
            return rel != null && ProductMatches(rel) ? rel : null;
        }
        catch { return null; }
    }

    /// <summary>Startup path: fetch in the background, show a notice only when a newer version is published.
    /// A failed check or a current install does nothing and never blocks the editor.</summary>
    public static async Task NotifyIfNewerAsync(Window owner)
    {
        if (AppSettings.ReadOnly) return;
        PublishedRelease? rel;
        try { rel = await FetchAsync().ConfigureAwait(false); }
        catch { return; }
        if (rel is null || !IsNewer(rel.Version, AppInfo.Version)) return;
        try
        {
            await owner.Dispatcher.InvokeAsync(() =>
            {
                if (!owner.IsLoaded) return;
                ShowNewer(owner, rel);
            });
        }
        catch { }
    }

    /// <summary>Help ▸ Check for Updates…: same fetch, and this time a current install or a failed check is reported.</summary>
    public static async Task CheckFromMenuAsync(Window owner)
    {
        PublishedRelease? rel;
        try { rel = await FetchAsync().ConfigureAwait(false); }
        catch { rel = null; }
        await owner.Dispatcher.InvokeAsync(() =>
        {
            if (rel is null)
            {
                int fail = Alert.Show(owner, $"Could not read the published version from {AppInfo.ReleaseUrl}.\n\nYou can still open the download page.",
                    "Check for Updates", AlertKind.Warning, "Open Download Page", "Close");
                if (fail == 0) OpenDownload();
                return;
            }
            if (IsNewer(rel.Version, AppInfo.Version)) ShowNewer(owner, rel);
            else if (IsNewer(AppInfo.Version, rel.Version))
                Alert.Show(owner, $"{AppInfo.Name} {AppInfo.Version} is newer than the published {rel.Version}.", "Check for Updates");
            else Alert.Show(owner, $"{AppInfo.Name} {AppInfo.Version} is the current published version.", "Check for Updates");
        });
    }

    public static void ShowNewer(Window owner, PublishedRelease rel)
    {
        var notes = string.IsNullOrWhiteSpace(rel.Notes) ? "" : "\n\nWhat's new:\n" + rel.Notes.Trim();
        var msg = $"{AppInfo.Name} {rel.Version} is available.\n\nYou have {AppInfo.Version}.{notes}\n\nUpdate now downloads the installer, checks its SHA-256, and installs it without leaving the app.";
        int pick = Alert.Show(owner, msg, "Update available", AlertKind.Info, "Update now", "Later");
        if (pick == 0)
        {
            if (owner is MainWindow mw && !mw.PrepareForUpdate()) return;
            _ = AppUpdate.RunAsync(owner, rel);
        }
    }

    public static void OpenDownload(PublishedRelease? rel = null) => OpenHttps(AppInfo.DownloadUrl);

    static void OpenHttps(string url)
    {
        if (!IsHttpsUrl(url)) url = AppInfo.DownloadUrl;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Alert.Show(null, "Could not open the link:\n" + ex.Message, "Update available", AlertKind.Warning); }
    }

    /// <summary>Walks up from the running exe to <c>website/release.json</c> when this is a repo build. Installed copies have no such file.</summary>
    public static string? FindRepoReleaseJson()
    {
        try
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "website", "release.json");
                if (File.Exists(path)) return path;
            }
        }
        catch { }
        return null;
    }
}
