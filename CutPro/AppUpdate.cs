using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;

namespace CutPro;

/// <summary>Downloads a published installer, checks SHA-256, runs Inno Setup with minimal UI, and relaunches V-Edit.
/// Failures leave the current install untouched: a hash mismatch, no network, a cancelled download, or a cancelled UAC prompt
/// never starts a partial replace.</summary>
public static class AppUpdate
{
    public static string InstallerArguments(string installDir)
    {
        var dir = installDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return $"/SILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES /DIR=\"{dir}\"";
    }

    public static bool Sha256LooksValid(string? hex)
        => hex is { Length: 64 } && hex.All(Uri.IsHexDigit);

    public static async Task<string> Sha256FileAsync(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool HashMatches(string actual, string expected)
        => FfmpegBootstrap.HashesEqual(actual, expected);

    /// <summary>Writes a helper that waits for Setup to finish, then starts CutPro.exe. Used so the installer can close this process.</summary>
    public static string BuildRelaunchScript(string setupPath, string arguments, string exePath)
    {
        static string Q(string s) => "\"" + s.Replace("\"", "") + "\"";
        return "@echo off\r\n"
            + "setlocal\r\n"
            + Q(setupPath) + " " + arguments + "\r\n"
            + "set ERR=%ERRORLEVEL%\r\n"
            + "if exist " + Q(exePath) + " start \"\" " + Q(exePath) + "\r\n"
            + "exit /b %ERR%\r\n";
    }

    public static async Task RunAsync(Window owner, PublishedRelease rel)
    {
        if (!UpdateCheck.IsHttpsUrl(rel.Installer))
        {
            Alert.Show(owner, "The published installer URL is missing or is not HTTPS. Open the download page instead.",
                "Update available", AlertKind.Warning);
            UpdateCheck.OpenDownload(rel);
            return;
        }
        if (!Sha256LooksValid(rel.Sha256))
        {
            int fallback = Alert.Show(owner,
                "This release does not include a SHA-256 hash, so V-Edit will not install it automatically.\n\nOpen the download page to update manually.",
                "Update available", AlertKind.Warning, "Open Download Page", "Close");
            if (fallback == 0) UpdateCheck.OpenDownload(rel);
            return;
        }

        var cts = new CancellationTokenSource();
        var dlg = new Alert.ProgressDialog(owner, "Update " + AppInfo.Name, $"Downloading {AppInfo.Name} {rel.Version}…", () => cts.Cancel());
        var tmpDir = Path.Combine(Path.GetTempPath(), "vedit-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var part = Path.Combine(tmpDir, $"V-Edit-Setup-{rel.Version}.exe.part");
        var setup = Path.Combine(tmpDir, $"V-Edit-Setup-{rel.Version}.exe");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"{AppInfo.Name}/{AppInfo.Version}");
            using var resp = await http.GetAsync(rel.Installer, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(true);
            if (!resp.IsSuccessStatusCode)
            {
                dlg.Close();
                Fail(owner, $"Could not download the installer (HTTP {(int)resp.StatusCode}). The current install was not changed.");
                return;
            }
            long total = resp.Content.Headers.ContentLength ?? rel.SizeBytes ?? 0, got = 0;
            await using (var src = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(true))
            await using (var fs = File.Create(part))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, cts.Token).ConfigureAwait(true)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, n), cts.Token).ConfigureAwait(true);
                    got += n;
                    if (total > 0)
                    {
                        dlg.Value = (double)got / total;
                        dlg.Text = $"Downloading {AppInfo.Name} {rel.Version}… {got * 100 / total}%";
                    }
                    else
                    {
                        dlg.IsIndeterminate = true;
                        dlg.Text = $"Downloading {AppInfo.Name} {rel.Version}…";
                    }
                }
            }

            if (rel.SizeBytes is > 0 && got != rel.SizeBytes)
            {
                dlg.Close();
                TryDelete(tmpDir);
                Fail(owner, $"The download size ({got} bytes) does not match release.json ({rel.SizeBytes} bytes). The current install was not changed.");
                return;
            }

            dlg.Text = "Checking SHA-256…";
            dlg.IsIndeterminate = true;
            var actual = await Sha256FileAsync(part, cts.Token).ConfigureAwait(true);
            if (!HashMatches(actual, rel.Sha256!))
            {
                dlg.Close();
                TryDelete(tmpDir);
                Fail(owner, "The installer SHA-256 does not match release.json. The download was discarded and the current install was not changed.\n\n"
                    + $"Expected {rel.Sha256}\nGot {actual}");
                return;
            }

            File.Move(part, setup, overwrite: true);
            dlg.Close();

            var installDir = AppContext.BaseDirectory;
            var exe = Path.Combine(installDir, "CutPro.exe");
            if (!File.Exists(exe)) exe = Environment.ProcessPath ?? exe;
            var args = InstallerArguments(installDir);
            var script = Path.Combine(tmpDir, "relaunch.cmd");
            File.WriteAllText(script, BuildRelaunchScript(setup, args, exe));

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = script,
                    UseShellExecute = true,
                    WorkingDirectory = tmpDir,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                Fail(owner, "The update was cancelled at the Windows permission prompt. The current install was not changed.");
                return;
            }

            Application.Current?.Shutdown();
        }
        catch (OperationCanceledException)
        {
            dlg.Close();
            TryDelete(tmpDir);
            Alert.Show(owner, "The update download was cancelled. The current install was not changed.", "Update available", AlertKind.Warning);
        }
        catch (HttpRequestException ex)
        {
            dlg.Close();
            TryDelete(tmpDir);
            Fail(owner, "Could not download the update (no network or the server did not respond).\n\n" + ex.Message
                + "\n\nThe current install was not changed.");
        }
        catch (Exception ex)
        {
            dlg.Close();
            TryDelete(tmpDir);
            Fail(owner, "The update could not be installed.\n\n" + ex.Message + "\n\nThe current install was not changed.");
        }
    }

    static void Fail(Window owner, string message)
    {
        int pick = Alert.Show(owner, message, "Update available", AlertKind.Error, "Open Download Page", "Close");
        if (pick == 0) UpdateCheck.OpenDownload();
    }

    static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, true); } catch { }
    }
}
