using System.Text.Json;
using System.Text.Json.Serialization;

namespace CutPro;

/// <summary>License and credit for a pack or item. Premium fields exist so a later store can fill them
/// without a catalog rewrite; the shipping UI never shows prices or locks.</summary>
public sealed class PackLicense
{
    public string Summary { get; set; } = "Publish anywhere, including monetized channels and livestreams. Don't resell the files.";
    public string Credit { get; set; } = "V-Edit Studio";
    public string Spdx { get; set; } = "LicenseRef-VEdit-App";
    public bool RedistributeInApp { get; set; } = true;
    public bool MonetizedUse { get; set; } = true;
    public bool Resale { get; set; }
}

public enum PackTier
{
    Free = 0,
    /// <summary>Reserved. Catalog and cache understand the value; the Card Gallery never shows it.</summary>
    Premium = 1,
}

public enum PackInstallState { Builtin, Missing, Downloading, Installed, Failed }

public sealed class PackFile
{
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Kind { get; set; } = "asset";
}

/// <summary>One downloadable or built-in pack. Hosted like installers on the veditweb releases container.</summary>
public sealed class PackManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public PackTier Tier { get; set; } = PackTier.Free;
    public string Creator { get; set; } = "V-Edit Studio";
    public int Items { get; set; }
    public long SizeBytes { get; set; }
    public string Rating { get; set; } = "";
    public string Blurb { get; set; } = "";
    public string HeroArt { get; set; } = "verseFull";
    public PackLicense License { get; set; } = new();
    public string? Url { get; set; }
    public string? Sha256 { get; set; }
    public bool Builtin { get; set; }
    public List<string> ItemIds { get; set; } = new();
    public List<PackFile> Files { get; set; } = new();
    public List<string> Categories { get; set; } = new();

    public string SizeLabel => Builtin ? "Installed" : SizeBytes <= 0 ? "In-app" : SizeBytes >= 1_000_000 ? $"{SizeBytes / 1_000_000.0:0.#} MB" : $"{Math.Max(1, SizeBytes / 1024)} KB";
}

public sealed class PackCatalog
{
    public int Version { get; set; } = 1;
    public string Product { get; set; } = "V-Edit";
    public List<PackManifest> Packs { get; set; } = new();

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static PackCatalog Parse(string json) =>
        JsonSerializer.Deserialize<PackCatalog>(json, Json) ?? new PackCatalog();

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public PackManifest? Of(string id) => Packs.FirstOrDefault(p => p.Id == id);
}

/// <summary>Where pack files live. Same blob account as installers; downloads stay inside the app.</summary>
public static class PackHost
{
    public const string BlobRoot = "https://veditweb.blob.core.windows.net/releases/packs";
    public const string CatalogUrl = BlobRoot + "/catalog.json";
    public static string PackUrl(string id, string version) => $"{BlobRoot}/{id}-{version}.zip";
}
