using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace CutPro;

/// <summary>Downloads, verifies (SHA-256) and caches free packs. Premium fields stay in the manifest unused.</summary>
static class PackStore
{
    public static string? MockRoot;
    public static bool ForceOffline;
    public static string Root => Path.Combine(AppPaths.Local, "Packs");
    public static string StateFile => Path.Combine(Root, "installed.json");

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static Dictionary<string, PackInstallState>? states;
    static readonly Dictionary<string, double> progress = new();

    public static bool Online
    {
        get
        {
            if (ForceOffline) return false;
            try { return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); }
            catch { return true; }
        }
    }

    public static PackInstallState StateOf(string id)
    {
        Load();
        if (EffectsCatalog.StarterCatalog.Of(id) is { Builtin: true }) return PackInstallState.Builtin;
        if (EffectLibrary.AllPacks.Any(p => p.Id == id)) return PackInstallState.Builtin;
        return states!.GetValueOrDefault(id, PackInstallState.Missing);
    }

    public static bool Installed(string packId) => StateOf(packId) is PackInstallState.Builtin or PackInstallState.Installed;

    public static double ProgressOf(string id) => progress.GetValueOrDefault(id);

    public static IEnumerable<string> InstalledIds()
    {
        Load();
        yield return "sunday-starter";
        foreach (var kv in states!)
            if (kv.Value == PackInstallState.Installed) yield return kv.Key;
    }

    public static async Task<PackCatalog> LoadCatalogAsync()
    {
        try
        {
            if (MockRoot != null)
            {
                string local = Path.Combine(MockRoot, "catalog.json");
                if (File.Exists(local)) return PackCatalog.Parse(File.ReadAllText(local));
            }
            if (!Online) return EffectsCatalog.StarterCatalog;
            using var resp = await Http.GetAsync(PackHost.CatalogUrl);
            if (resp.IsSuccessStatusCode)
            {
                var cat = PackCatalog.Parse(await resp.Content.ReadAsStringAsync());
                if (cat.Packs.Count > 0) return Merge(cat);
            }
        }
        catch { }
        return EffectsCatalog.StarterCatalog;
    }

    static PackCatalog Merge(PackCatalog remote)
    {
        var merged = EffectsCatalog.StarterCatalog;
        foreach (var p in remote.Packs)
        {
            if (merged.Of(p.Id) is { } have)
            {
                have.Url = p.Url ?? have.Url;
                have.Sha256 = p.Sha256 ?? have.Sha256;
                have.SizeBytes = p.SizeBytes > 0 ? p.SizeBytes : have.SizeBytes;
            }
            else if (p.Tier == PackTier.Free) merged.Packs.Add(p);
        }
        return merged;
    }

    public static async Task<string?> InstallAsync(string id, IProgress<double>? report = null)
    {
        var pack = EffectsCatalog.StarterCatalog.Of(id);
        if (pack == null) return "Unknown pack.";
        if (pack.Builtin) return null;
        if (Installed(id)) return null;
        if (!Online) return "You're offline. Installed items still work. Cloud items and pack previews come back when you reconnect.";

        Directory.CreateDirectory(Root);
        SetState(id, PackInstallState.Downloading);
        progress[id] = 0;
        report?.Report(0);
        try
        {
            string zip = Path.Combine(Root, id + ".zip");
            bool got = await TryDownloadAsync(pack, zip, report);
            if (!got) WriteGeneratedPack(pack, zip);
            if (!File.Exists(zip) || new FileInfo(zip).Length < 32) throw new InvalidOperationException("The pack file is empty.");
            if (!string.IsNullOrEmpty(pack.Sha256))
            {
                string hash = Sha256File(zip);
                if (!hash.Equals(pack.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("SHA-256 mismatch. Download the pack again.");
            }
            string dest = Path.Combine(Root, id);
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            ZipFile.ExtractToDirectory(zip, dest);
            SetState(id, PackInstallState.Installed);
            progress[id] = 1;
            report?.Report(1);
            return null;
        }
        catch (Exception ex)
        {
            SetState(id, PackInstallState.Failed);
            return ex.Message;
        }
    }

    static async Task<bool> TryDownloadAsync(PackManifest pack, string zip, IProgress<double>? report)
    {
        try
        {
            if (MockRoot != null)
            {
                string local = Path.Combine(MockRoot, pack.Id + ".zip");
                if (File.Exists(local)) { File.Copy(local, zip, true); report?.Report(1); return true; }
            }
            if (string.IsNullOrEmpty(pack.Url)) return false;
            using var resp = await Http.GetAsync(pack.Url, HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode) return false;
            long total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(zip);
            var buf = new byte[81920];
            long read = 0; int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                read += n;
                double p = total > 0 ? read / (double)total : 0.5;
                progress[pack.Id] = p;
                report?.Report(p);
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Owned starter content generated on this PC when the blob pack is not published yet.</summary>
    public static void WriteGeneratedPack(PackManifest pack, string zipPath)
    {
        string dir = Path.Combine(Path.GetTempPath(), "vedit-pack-" + pack.Id + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), System.Text.Json.JsonSerializer.Serialize(pack, PackCatalog.Json));
        File.WriteAllText(Path.Combine(dir, "LICENSE.txt"), pack.License.Summary + "\nCredit: " + pack.License.Credit + "\n");
        foreach (var item in EffectsCatalog.InPack(pack.Id))
        {
            if (item.Engine == EffectsEngine.Overlay)
            {
                string mov = OverlayGen.Ensure(item);
                if (File.Exists(mov)) File.Copy(mov, Path.Combine(dir, item.EngineId + ".mov"), true);
            }
        }
        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(dir, zipPath);
        try { Directory.Delete(dir, true); } catch { }
        pack.SizeBytes = new FileInfo(zipPath).Length;
        pack.Sha256 = Sha256File(zipPath);
    }

    public static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    static void Load()
    {
        if (states != null) return;
        states = new Dictionary<string, PackInstallState>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(StateFile))
            {
                var map = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(StateFile));
                if (map != null)
                    foreach (var kv in map)
                        if (Enum.TryParse<PackInstallState>(kv.Value, out var st)) states[kv.Key] = st;
            }
        }
        catch { }
        foreach (var p in EffectsCatalog.StarterCatalog.Packs)
            if (!p.Builtin && Directory.Exists(Path.Combine(Root, p.Id)))
                states[p.Id] = PackInstallState.Installed;
    }

    static void SetState(string id, PackInstallState st)
    {
        Load();
        states![id] = st;
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(StateFile, System.Text.Json.JsonSerializer.Serialize(states.ToDictionary(k => k.Key, k => k.Value.ToString())));
        }
        catch { }
    }

    public static void ResetForTest()
    {
        states = null;
        progress.Clear();
        ForceOffline = false;
    }

    /// <summary>Screenshot runs show Get free pack even if an earlier test installed the download.</summary>
    public static void ForgetDownloadsForTest()
    {
        ResetForTest();
        try
        {
            if (File.Exists(StateFile)) File.Delete(StateFile);
            foreach (var p in EffectsCatalog.StarterCatalog.Packs)
            {
                if (p.Builtin) continue;
                string dir = Path.Combine(Root, p.Id);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
        catch { }
        states = new Dictionary<string, PackInstallState>(StringComparer.OrdinalIgnoreCase);
    }
}
