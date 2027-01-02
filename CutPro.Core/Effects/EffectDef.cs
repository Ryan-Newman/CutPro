using System.Text.Json;
using System.Text.Json.Serialization;

namespace CutPro;

public sealed class EffectParam
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Type { get; set; } = "number";
    public JsonElement? Min { get; set; }
    public JsonElement? Max { get; set; }
    public JsonElement? Default { get; set; }
    public double? Step { get; set; }
    public string? Unit { get; set; }

    public double DefaultNumber(double fallback = 0)
    {
        if (Default is { } d)
        {
            if (d.ValueKind == JsonValueKind.Number) return d.GetDouble();
            if (d.ValueKind == JsonValueKind.String && double.TryParse(d.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
        }
        return fallback;
    }

    public string DefaultText(string fallback = "")
    {
        if (Default is { } d)
        {
            if (d.ValueKind == JsonValueKind.String) return d.GetString() ?? fallback;
            if (d.ValueKind == JsonValueKind.Number) return d.GetRawText();
        }
        return fallback;
    }
}

public sealed class EffectTextSlot
{
    public string Slot { get; set; } = "TF1";
    public string Label { get; set; } = "Title";
    public string Default { get; set; } = "";
    public int MaxLines { get; set; } = 1;
}

public sealed class EffectEngine
{
    public string? Ffmpeg { get; set; }
    public EffectMobile? Mobile { get; set; }
    public string? Veffect { get; set; }
    public string? VeffectStatus { get; set; }
}

public sealed class EffectMobile
{
    public string Tier { get; set; } = "M1";
    public string? Recipe { get; set; }
    public bool CutBased { get; set; }
}

public sealed class EffectLicense
{
    public string Spdx { get; set; } = "LicenseRef-VEdit-App";
    public bool MonetizedUse { get; set; } = true;
    public bool Resale { get; set; }
}

/// <summary>One library item. Mirrors <c>vedit.effects/1</c>.</summary>
public sealed class EffectDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Sub { get; set; } = "";
    public string[] Tags { get; set; } = [];
    public string Tier { get; set; } = "Free";
    public double? DurationDefault { get; set; }
    public int Inputs { get; set; } = 1;
    public bool? Overlap { get; set; }
    public List<EffectParam> Params { get; set; } = new();
    public List<EffectTextSlot>? Texts { get; set; }
    public Dictionary<string, string>? Fonts { get; set; }
    public EffectEngine Engine { get; set; } = new();
    public JsonElement? LutOps { get; set; }
    public string[]? SampleText { get; set; }
    public JsonElement? CaptionPreset { get; set; }
    public string[]? LegacyIds { get; set; }
    public string? Existing { get; set; }
    public string? Note { get; set; }
    public string PackId { get; set; } = "";
    public EffectLicense License { get; set; } = new();

    public string Ffmpeg => Engine.Ffmpeg ?? "";
    public string MobileTier => Engine.Mobile?.Tier ?? "M1";
    public string VeffectStatus => Engine.VeffectStatus ?? "";
    public bool IsGenerated => string.Equals(Ffmpeg, "GENERATED", StringComparison.Ordinal);
}

public sealed class EffectPackFile
{
    public string Schema { get; set; } = "vedit.effects/1";
    public string PackId { get; set; } = "";
    public List<EffectDef> Items { get; set; } = new();
}

public sealed class EffectPackManifest
{
    public string Schema { get; set; } = "vedit.pack/2";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Blurb { get; set; } = "";
    public string Tier { get; set; } = "Free";
    public string Version { get; set; } = "1.0.0";
    public string MinAppVersion { get; set; } = "1.1.0";
    public string Creator { get; set; } = "V-Edit Studio";
    public bool Builtin { get; set; } = true;
    public int Items { get; set; }
    public List<string> ItemIds { get; set; } = new();
}

public static class EffectJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };
}
