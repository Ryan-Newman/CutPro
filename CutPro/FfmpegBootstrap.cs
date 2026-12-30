using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;

namespace CutPro;

/// <summary>Optional first-run / Help download of a pinned Gyan ffmpeg essentials build into a folder the app owns.
/// ffmpeg is GPL; nothing is downloaded without consent, and the zip is SHA-256 checked before extract.</summary>
public static class FfmpegBootstrap
{
    public const string BuildVersion = "9.1";
    public const string ZipUrl = "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    public const string ZipSha256 = "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
    public const string LicenseUrl = "https://www.gnu.org/licenses/gpl-3.0.html";
    public const string BuildPage = "https://www.gyan.dev/ffmpeg/builds/";

    public static string ConsentText =>
        $"{AppInfo.Name} needs ffmpeg and ffprobe (version 7 or newer) to import, play, and export media.\n\n"
        + $"Download the Gyan ffmpeg {BuildVersion} essentials build (about 114 MB, GPLv3) from GitHub into a folder this app can write?\n\n"
        + "ffmpeg is a separate program. It is not part of the V-Edit licence. Source and licence: "
        + BuildPage + " and " + LicenseUrl + ".\n\n"
        + "The download is checked with SHA-256 before it is unpacked. You can cancel and install ffmpeg yourself with winget instead.";

    public static string DestinationDirectory()
    {
        var app = AppContext.BaseDirectory;
        if (IsWritable(app)) return app;
        var local = Path.Combine(AppPaths.Local, "ffmpeg");
        Directory.CreateDirectory(local);
        return local;
    }

    public static async Task<bool> OfferAsync(Window owner, bool force = false)
    {
        if (!force && FfmpegLocator.Find().Ok) return true;
        int pick = Alert.Show(owner, ConsentText, "Install ffmpeg", AlertKind.Question,
            "Download ffmpeg", "Locate ffmpeg.exe…", "Not now");
        if (pick == 2) return FfmpegLocator.Find().Ok;
        if (pick == 1) return Locate(owner);
        return await DownloadAsync(owner).ConfigureAwait(true);
    }

    public static bool Locate(Window owner)
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Filter = "ffmpeg.exe|ffmpeg.exe", Title = "Locate ffmpeg.exe" };
        if (pick.ShowDialog(owner) != true) return FfmpegLocator.Find().Ok;
        var resolved = FfmpegLocator.ResolveExecutable(pick.FileName) ?? pick.FileName;
        Exporter.RememberFfmpeg(resolved);
        FfmpegLocator.Invalidate();
        if (FfmpegLocator.Find().Ok) return true;
        Alert.Show(owner, FfmpegLocator.MissingToolsMessage(), "ffmpeg required", AlertKind.Warning);
        return false;
    }

    public static async Task<bool> DownloadAsync(Window owner)
    {
        var cts = new CancellationTokenSource();
        var dlg = new Alert.ProgressDialog(owner, "Install ffmpeg", "Downloading ffmpeg…", () => cts.Cancel());
        var tmp = Path.Combine(Path.GetTempPath(), "vedit-ffmpeg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var zip = Path.Combine(tmp, "ffmpeg.zip");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"{AppInfo.Name}/{AppInfo.Version}");
            using var resp = await http.GetAsync(ZipUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(true);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0, got = 0;
            await using (var src = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(true))
            await using (var fs = File.Create(zip))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, cts.Token).ConfigureAwait(true)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, n), cts.Token).ConfigureAwait(true);
                    got += n;
                    dlg.Text = total > 0 ? $"Downloading ffmpeg… {got * 100 / total}%" : "Downloading ffmpeg…";
                    if (total > 0) dlg.Value = (double)got / total;
                    else dlg.IsIndeterminate = true;
                }
            }

            dlg.Text = "Checking SHA-256…";
            dlg.IsIndeterminate = true;
            var actual = await Sha256FileAsync(zip, cts.Token).ConfigureAwait(true);
            if (!HashesEqual(actual, ZipSha256))
            {
                dlg.Close();
                Alert.Show(owner, $"The ffmpeg download did not match the expected SHA-256.\n\nExpected {ZipSha256}\nGot {actual}\n\nNothing was installed.",
                    "Install ffmpeg", AlertKind.Error);
                return false;
            }

            dlg.Text = "Unpacking ffmpeg and ffprobe…";
            var dest = DestinationDirectory();
            Directory.CreateDirectory(dest);
            ExtractTools(zip, dest);
            FfmpegLocator.Invalidate();
            var tools = FfmpegLocator.Find();
            dlg.Close();
            if (!tools.Ok)
            {
                Alert.Show(owner, "ffmpeg was downloaded but could not be started.\n\n" + FfmpegLocator.MissingToolsMessage(),
                    "Install ffmpeg", AlertKind.Error);
                return false;
            }
            Alert.Show(owner, $"ffmpeg and ffprobe are ready:\n{tools.Ffmpeg}", "Install ffmpeg");
            return true;
        }
        catch (OperationCanceledException)
        {
            dlg.Close();
            Alert.Show(owner, "The ffmpeg download was cancelled. Nothing was installed.", "Install ffmpeg", AlertKind.Warning);
            return false;
        }
        catch (Exception ex)
        {
            dlg.Close();
            Alert.Show(owner, "Could not download ffmpeg:\n" + ex.Message + "\n\n" + FfmpegLocator.MissingToolsMessage(),
                "Install ffmpeg", AlertKind.Error);
            return false;
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    public static void ExtractTools(string zipPath, string destDir)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            var name = Path.GetFileName(entry.FullName);
            if (name is not ("ffmpeg.exe" or "ffprobe.exe" or "LICENSE" or "LICENSE.txt" or "README.txt")) continue;
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var target = Path.Combine(destDir, name == "LICENSE.txt" ? "FFMPEG-LICENSE.txt" : name == "LICENSE" ? "FFMPEG-LICENSE.txt" : name);
            if (name == "README.txt") target = Path.Combine(destDir, "FFMPEG-README.txt");
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    public static async Task<string> Sha256FileAsync(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool HashesEqual(string? a, string? b)
        => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b)
           && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    static bool IsWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".vedit-write-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }
}
