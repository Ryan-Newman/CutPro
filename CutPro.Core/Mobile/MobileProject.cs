using System.Text.Json;
using System.Text.Json.Serialization;

namespace CutPro;

public enum MobileMediaKind { Video, Audio, Image }

/// <summary>A file imported from the camera roll or files app. Paths are app-private copies so the project stays local-first.</summary>
public sealed class MobileMedia
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public MobileMediaKind Kind { get; set; }
    public double Duration { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool HasAudio { get; set; }
    public string? ThumbnailPath { get; set; }
}

/// <summary>One clip on the single mobile video track. SourceIn/SourceOut are seconds in the media file.</summary>
public sealed class MobileClip
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string MediaId { get; set; } = "";
    public double SourceIn { get; set; }
    public double SourceOut { get; set; }
    /// <summary>Horizontal pan for 9:16 Fill crop, −100 (left) … 100 (right). 0 is centre.</summary>
    public double Pan { get; set; }
    public double Duration => Math.Max(0, SourceOut - SourceIn);
    public MobileClip Clone() => (MobileClip)MemberwiseClone();
}

public sealed class MobileTitle
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public double Start { get; set; }
    public double Duration { get; set; } = 3;
    /// <summary>title (upper) or caption (lower third).</summary>
    public string Role { get; set; } = "title";
}

public sealed class MobileCaption
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public double Start { get; set; }
    public double End { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>One timed word on the mobile timeline (seconds).</summary>
public sealed class MobileWord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public double Start { get; set; }
    public double End { get; set; }
    public bool Struck { get; set; }
}

/// <summary>A scored Auto Clip result (Hook / Flow / Value).</summary>
public sealed class MobileShort
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public double Start { get; set; }
    public double End { get; set; }
    public int Score { get; set; }
    public int Hook { get; set; }
    public int Flow { get; set; }
    public int Value { get; set; }
    public string HookWhy { get; set; } = "";
    public string FlowWhy { get; set; } = "";
    public string ValueWhy { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool Liked { get; set; }
    public bool Skipped { get; set; }
    public string? ThumbnailPath { get; set; }
    public double Duration => Math.Max(0, End - Start);
}

public sealed class MobileMusic
{
    public string MediaId { get; set; } = "";
    public double Volume { get; set; } = 0.35;
    public bool Loop { get; set; } = true;
}

/// <summary>A phone-sized V-Edit project: one video track, optional music, titles and captions. Saved as JSON in app storage.</summary>
public sealed class MobileProject
{
    public string Name { get; set; } = "Untitled";
    public bool Vertical { get; set; }
    public bool AutoReframe { get; set; }
    public int OutWidth => Vertical ? 1080 : 1920;
    public int OutHeight => Vertical ? 1920 : 1080;
    public double Fps { get; set; } = 30;
    public List<MobileMedia> Media { get; set; } = new();
    public List<MobileClip> Clips { get; set; } = new();
    public List<MobileTitle> Titles { get; set; } = new();
    public List<MobileCaption> Captions { get; set; } = new();
    public MobileMusic? Music { get; set; }
    public string CaptionPreset { get; set; } = "karaoke-gold";
    public string CaptionHighlight { get; set; } = "#FFD25A";
    public bool BurnCaptions { get; set; } = true;
    public List<MobileWord> Words { get; set; } = new();
    public List<MobileShort> Shorts { get; set; } = new();
    public List<string> StruckWordIds { get; set; } = new();
    public string Template { get; set; } = "";
    /// <summary>Optional V-Effects composition JSON. Preview and export share the Core compositor.</summary>
    public string? VEffectJson { get; set; }
    public DateTime EditedUtc { get; set; } = DateTime.UtcNow;
    public string? CoverThumb { get; set; }

    public MobileMedia? MediaOf(string id) => Media.FirstOrDefault(m => m.Id == id);
    public MobileMedia? MediaOf(MobileClip c) => MediaOf(c.MediaId);

    public double Duration => Clips.Sum(c => c.Duration);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static MobileProject FromJson(string json) => JsonSerializer.Deserialize<MobileProject>(json, Json) ?? new MobileProject();

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson());
    }

    public static MobileProject Load(string path) =>
        File.Exists(path) ? FromJson(File.ReadAllText(path)) : new MobileProject();
}
