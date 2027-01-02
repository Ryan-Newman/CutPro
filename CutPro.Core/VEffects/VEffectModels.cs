using System.Text.Json;
using System.Text.Json.Serialization;

namespace CutPro;

public sealed class VEffectDoc
{
    public string Format { get; set; } = VEffectsTokens.Format;
    public string Id { get; set; } = "untitled";
    public string Name { get; set; } = "Untitled";
    /// <summary>Optional library kind: transition, title, effect, or overlay. Older readers ignore it.</summary>
    public string? Kind { get; set; }
    public VEffectCanvas Canvas { get; set; } = new();
    public List<VEffectControl> Controls { get; set; } = [];
    public List<VEffectLayer> Layers { get; set; } = [];
    /// <summary>Reserved for Phase 2 expressions. Readers ignore unknown keys.</summary>
    public Dictionary<string, string>? Expressions { get; set; }
}

public sealed class VEffectCanvas
{
    public int W { get; set; } = 1080;
    public int H { get; set; } = 1920;
    public double Fps { get; set; } = 30;
    public double Duration { get; set; } = 3;
}

public sealed class VEffectControl
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "text";
    public string Default { get; set; } = "";
    public string? Label { get; set; }
}

public sealed class VEffectLayer
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "video";
    public string Name { get; set; } = "";
    public string? Source { get; set; }
    public string? Text { get; set; }
    public string? Fill { get; set; }
    public string? Font { get; set; }
    public double FontSize { get; set; } = 180;
    public string Blend { get; set; } = "normal";
    public bool MotionBlur { get; set; }
    public double MotionBlurShutter { get; set; } = VEffectsTokens.MotionBlurShutter;
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public double InPoint { get; set; }
    public double OutPoint { get; set; }
    public VEffectTransform Transform { get; set; } = new();
    public List<VEffectMask> Masks { get; set; } = [];
    public VEffectMatte? TrackMatte { get; set; }
    public VEffectStroke? Stroke { get; set; }
    public VEffectShape? Shape { get; set; }
    /// <summary>Optional per-layer effects stack. Unknown effect types are skipped.</summary>
    public List<VEffectFx>? Effects { get; set; }
    /// <summary>Shader layer: built-in name such as grain, scanlines, snow, or vignette.</summary>
    public string? Shader { get; set; }
    public Dictionary<string, double>? Uniforms { get; set; }
    /// <summary>Phase 2: parent layer id. Ignored by the MVP renderer.</summary>
    public string? Parent { get; set; }
    /// <summary>Phase 2: person subject for a cutout layer. MVP does not invent a matte.</summary>
    public string? Subject { get; set; }
    /// <summary>Phase 2: time-remap curve. Ignored by the MVP renderer.</summary>
    public List<VEffectKey>? TimeRemap { get; set; }
    /// <summary>Phase 2: per-property expressions. Ignored by the MVP renderer.</summary>
    public Dictionary<string, string>? Expressions { get; set; }
}

public sealed class VEffectTransform
{
    public VEffectProp Position { get; set; } = VEffectProp.Vec(0, 0);
    public VEffectProp Scale { get; set; } = VEffectProp.Num(100);
    public VEffectProp Rotation { get; set; } = VEffectProp.Num(0);
    public VEffectProp Opacity { get; set; } = VEffectProp.Num(1);
    public VEffectProp Anchor { get; set; } = VEffectProp.Vec(0.5, 0.5);
}

public sealed class VEffectMask
{
    public string Id { get; set; } = "mask";
    public string Type { get; set; } = "ellipse";
    public VEffectProp X { get; set; } = VEffectProp.Num(0);
    public VEffectProp Y { get; set; } = VEffectProp.Num(0);
    public VEffectProp W { get; set; } = VEffectProp.Num(100);
    public VEffectProp H { get; set; } = VEffectProp.Num(100);
    public VEffectProp Feather { get; set; } = VEffectProp.Num(0);
    public bool Invert { get; set; }
    public List<double[]>? Path { get; set; }
}

public sealed class VEffectMatte
{
    public string Layer { get; set; } = "";
    public string Mode { get; set; } = "alpha";
    public bool Invert { get; set; }
}

public sealed class VEffectStroke
{
    public double Width { get; set; } = 8;
    public string Color { get; set; } = "#FFD25A";
    public VEffectProp TrimStart { get; set; } = VEffectProp.Num(0);
    public VEffectProp TrimEnd { get; set; } = VEffectProp.Num(1);
    public List<double[]> Points { get; set; } = [];
}

public sealed class VEffectShape
{
    public string Kind { get; set; } = "rect";
    public double W { get; set; } = 200;
    public double H { get; set; } = 40;
    public string Fill { get; set; } = "#FFD25A";
}

/// <summary>One entry on a layer's effects stack. Params that are missing use the defaults below.</summary>
public sealed class VEffectFx
{
    public string Type { get; set; } = "";
    public double Amount { get; set; } = 1;
    public double Radius { get; set; }
    public double X { get; set; }
    public string? Src { get; set; }
}

public sealed class VEffectEaseSpec
{
    public string? Preset { get; set; }
    public double[]? In { get; set; }
    public double[]? Out { get; set; }
}

public sealed class VEffectKey
{
    public double T { get; set; }
    [JsonConverter(typeof(VEffectValueConverter))]
    public double[] V { get; set; } = [0];
    public VEffectEaseSpec? Ease { get; set; }
    public bool Hold { get; set; }
}

/// <summary>A constant or a keyframed property. JSON may be a number, a pair, or a key list.</summary>
[JsonConverter(typeof(VEffectPropConverter))]
public sealed class VEffectProp
{
    public double[] Value { get; set; } = [0];
    public List<VEffectKey> Keys { get; set; } = [];
    public bool Animated => Keys.Count > 0;

    public static VEffectProp Num(double v) => new() { Value = [v] };
    public static VEffectProp Vec(double x, double y) => new() { Value = [x, y] };
}

public sealed class VEffectValueConverter : JsonConverter<double[]>
{
    public override double[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return [reader.GetDouble()];
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<double>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                if (reader.TokenType == JsonTokenType.Number) list.Add(reader.GetDouble());
            return list.Count == 0 ? [0] : list.ToArray();
        }
        throw new JsonException("Keyframe value must be a number or an array.");
    }

    public override void Write(Utf8JsonWriter writer, double[] value, JsonSerializerOptions options)
    {
        if (value.Length == 1) writer.WriteNumberValue(value[0]);
        else
        {
            writer.WriteStartArray();
            foreach (var n in value) writer.WriteNumberValue(n);
            writer.WriteEndArray();
        }
    }
}

public sealed class VEffectPropConverter : JsonConverter<VEffectProp>
{
    public override VEffectProp Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
            return VEffectProp.Num(reader.GetDouble());
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var arr = doc.RootElement;
            if (arr.GetArrayLength() > 0 && arr[0].ValueKind == JsonValueKind.Object)
            {
                var keys = JsonSerializer.Deserialize<List<VEffectKey>>(arr.GetRawText(), options) ?? [];
                var prop = new VEffectProp { Keys = keys };
                if (keys.Count > 0) prop.Value = keys[0].V;
                return prop;
            }
            var nums = new List<double>();
            foreach (var el in arr.EnumerateArray())
                if (el.ValueKind == JsonValueKind.Number) nums.Add(el.GetDouble());
            return new VEffectProp { Value = nums.Count == 0 ? [0] : nums.ToArray() };
        }
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var prop = new VEffectProp();
            if (doc.RootElement.TryGetProperty("value", out var v))
            {
                if (v.ValueKind == JsonValueKind.Number) prop.Value = [v.GetDouble()];
                else if (v.ValueKind == JsonValueKind.Array)
                    prop.Value = v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number).Select(e => e.GetDouble()).ToArray();
            }
            if (doc.RootElement.TryGetProperty("keys", out var k))
                prop.Keys = JsonSerializer.Deserialize<List<VEffectKey>>(k.GetRawText(), options) ?? [];
            return prop;
        }
        throw new JsonException("Property must be a number, array, key list, or object.");
    }

    public override void Write(Utf8JsonWriter writer, VEffectProp value, JsonSerializerOptions options)
    {
        if (value.Keys.Count > 0)
        {
            writer.WriteStartArray();
            foreach (var key in value.Keys)
                JsonSerializer.Serialize(writer, key, options);
            writer.WriteEndArray();
            return;
        }
        if (value.Value.Length == 1) writer.WriteNumberValue(value.Value[0]);
        else
        {
            writer.WriteStartArray();
            foreach (var n in value.Value) writer.WriteNumberValue(n);
            writer.WriteEndArray();
        }
    }
}
