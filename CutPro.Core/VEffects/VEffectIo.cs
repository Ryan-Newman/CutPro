using System.Text.Json;
using System.Text.Json.Serialization;

namespace CutPro;

public static class VEffectIo
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static VEffectDoc Read(string json)
    {
        var doc = JsonSerializer.Deserialize<VEffectDoc>(json, Options)
            ?? throw new InvalidOperationException("The .veffect file is empty.");
        Normalize(doc);
        return doc;
    }

    public static VEffectDoc Load(string path) => Read(File.ReadAllText(path));

    public static string Write(VEffectDoc doc)
    {
        Normalize(doc);
        return JsonSerializer.Serialize(doc, Options);
    }

    public static void Save(VEffectDoc doc, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, Write(doc));
    }

    public static void Normalize(VEffectDoc doc)
    {
        if (string.IsNullOrWhiteSpace(doc.Format)) doc.Format = VEffectsTokens.Format;
        if (!doc.Format.StartsWith("veffect/", StringComparison.Ordinal))
            throw new InvalidOperationException("Not a .veffect composition: " + doc.Format);
        doc.Canvas ??= new VEffectCanvas();
        doc.Canvas.W = Math.Max(2, doc.Canvas.W);
        doc.Canvas.H = Math.Max(2, doc.Canvas.H);
        if (doc.Canvas.Fps <= 0) doc.Canvas.Fps = 30;
        if (doc.Canvas.Duration <= 0) doc.Canvas.Duration = 1;
        doc.Controls ??= [];
        doc.Layers ??= [];
        foreach (var layer in doc.Layers)
        {
            layer.Transform ??= new VEffectTransform();
            layer.Masks ??= [];
            if (layer.OutPoint <= layer.InPoint) layer.OutPoint = doc.Canvas.Duration;
            if (string.IsNullOrWhiteSpace(layer.Name)) layer.Name = layer.Id;
            if (string.IsNullOrWhiteSpace(layer.Blend)) layer.Blend = "normal";
        }
    }

    public static VEffectDoc GraceTitle(string source = "clip")
    {
        return new VEffectDoc
        {
            Format = VEffectsTokens.Format,
            Id = "grace-title",
            Name = "GRACE title",
            Canvas = new VEffectCanvas { W = 1080, H = 1920, Fps = 30, Duration = 3 },
            Controls =
            [
                new() { Id = "text", Type = "text", Default = "GRACE" },
                new() { Id = "color", Type = "color", Default = "#FFD25A" },
            ],
            Layers =
            [
                new VEffectLayer
                {
                    Id = "title", Type = "text", Name = "GRACE", Text = "{text}", Fill = "{color}",
                    FontSize = 220, Blend = "normal", MotionBlur = true,
                    Transform = new VEffectTransform
                    {
                        Position = new VEffectProp
                        {
                            Keys =
                            [
                                new() { T = 0.0, V = [540, 1400] },
                                new() { T = 0.9, V = [540, 612], Ease = new VEffectEaseSpec { Preset = "Back", In = [0.34, 1.56, 0.64, 1] } },
                            ],
                        },
                        Opacity = new VEffectProp
                        {
                            Keys = [ new() { T = 0.0, V = [0] }, new() { T = 0.45, V = [1] } ],
                        },
                        Scale = VEffectProp.Num(100),
                    },
                },
                new VEffectLayer
                {
                    Id = "underline", Type = "shape", Name = "Gold underline",
                    Shape = new VEffectShape { Kind = "line", W = 520, H = 10, Fill = "{color}" },
                    Stroke = new VEffectStroke
                    {
                        Width = 10, Color = "{color}",
                        Points = [[280, 760], [800, 760]],
                        TrimStart = VEffectProp.Num(0),
                        TrimEnd = new VEffectProp
                        {
                            Keys = [ new() { T = 0.6, V = [0] }, new() { T = 1.35, V = [1], Ease = new VEffectEaseSpec { Preset = "Ease out" } } ],
                        },
                    },
                    Transform = new VEffectTransform { Position = VEffectProp.Vec(540, 760) },
                },
                new VEffectLayer
                {
                    Id = "clip", Type = "video", Name = "Street clip", Source = source,
                    Transform = new VEffectTransform { Position = VEffectProp.Vec(540, 960), Anchor = VEffectProp.Vec(0.5, 0.5) },
                },
            ],
        };
    }

    public static VEffectDoc VideoInText(string source = "clip")
    {
        var doc = GraceTitle(source);
        doc.Id = "video-in-text";
        doc.Name = "Video in text";
        doc.Layers.Insert(0, new VEffectLayer
        {
            Id = "fill", Type = "video", Name = "Video in GRACE", Source = source,
            TrackMatte = new VEffectMatte { Layer = "title", Mode = "alpha" },
            Transform = new VEffectTransform { Position = VEffectProp.Vec(540, 960) },
        });
        var title = doc.Layers.First(l => l.Id == "title");
        title.Fill = "#FFFFFF";
        return doc;
    }
}
