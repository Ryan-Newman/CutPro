using System.Reflection;
using System.Text.Json;

namespace CutPro;

/// <summary>Built-in free packs loaded from embedded <c>effects.json</c> files.</summary>
public static class EffectLibrary
{
    static readonly object Gate = new();
    static EffectDef[]? Items;
    static Dictionary<string, EffectDef>? ById;
    static Dictionary<string, string>? Legacy;
    static EffectPackManifest[]? Packs;

    public static readonly JsonSerializerOptions Json = EffectJson.Options;

    public static EffectDef[] All
    {
        get { Ensure(); return Items!; }
    }

    public static EffectPackManifest[] AllPacks
    {
        get { Ensure(); return Packs!; }
    }

    public static EffectDef? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        Ensure();
        if (ById!.TryGetValue(id, out var it)) return it;
        if (Legacy!.TryGetValue(id, out var mapped) && ById.TryGetValue(mapped, out it)) return it;
        return null;
    }

    public static string ResolveId(string id)
    {
        Ensure();
        if (ById!.ContainsKey(id)) return id;
        return Legacy!.TryGetValue(id, out var mapped) ? mapped : id;
    }

    public static IEnumerable<EffectDef> InPack(string packId) => All.Where(i => i.PackId == packId);

    public static IEnumerable<EffectDef> Native => All.Where(i => i.VeffectStatus == "native");

    public static IEnumerable<EffectDef> MobileM1 => All.Where(i => i.MobileTier == "M1");

    /// <summary>Load a bundled native composition. Returns null when the item stays on the ffmpeg path.</summary>
    public static VEffectDoc? LoadVeffect(string id)
    {
        var asm = typeof(EffectLibrary).Assembly;
        string name = "CutPro.Effects.Veffects." + id + ".veffect";
        using var s = asm.GetManifestResourceStream(name);
        if (s == null) return null;
        using var r = new StreamReader(s);
        var doc = VEffectIo.Read(r.ReadToEnd());
        // Generated library files omit transform on a full-frame clip. The compositor
        // treats a missing position as the origin, which parks the picture off canvas.
        foreach (var layer in doc.Layers)
        {
            if (layer.Type is not ("video" or "image")) continue;
            if (layer.Transform.Position.Animated) continue;
            var v = layer.Transform.Position.Value;
            if (v.Length >= 2 && (Math.Abs(v[0]) > 0.01 || Math.Abs(v[1]) > 0.01)) continue;
            layer.Transform.Position = VEffectProp.Vec(doc.Canvas.W / 2.0, doc.Canvas.H / 2.0);
        }
        return doc;
    }

    static void Ensure()
    {
        if (Items != null) return;
        lock (Gate)
        {
            if (Items != null) return;
            var asm = typeof(EffectLibrary).Assembly;
            var packs = new List<EffectPackManifest>();
            var items = new List<EffectDef>();
            foreach (var name in asm.GetManifestResourceNames().OrderBy(n => n, StringComparer.Ordinal))
            {
                if (name.EndsWith(".pack.json", StringComparison.OrdinalIgnoreCase) || name.Contains(".Packs.") && name.EndsWith("pack.json", StringComparison.OrdinalIgnoreCase))
                {
                    var man = Read<EffectPackManifest>(asm, name);
                    if (man != null) packs.Add(man);
                }
            }
            foreach (var name in asm.GetManifestResourceNames().OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!(name.EndsWith("effects.json", StringComparison.OrdinalIgnoreCase))) continue;
                var file = Read<EffectPackFile>(asm, name);
                if (file?.Items == null) continue;
                foreach (var it in file.Items)
                {
                    it.PackId = string.IsNullOrEmpty(it.PackId) ? file.PackId : it.PackId;
                    items.Add(it);
                }
            }
            if (items.Count == 0)
                throw new InvalidOperationException("No embedded effects.json packs were found.");
            Items = items.ToArray();
            Packs = packs.Count > 0 ? packs.ToArray() : items.Select(i => i.PackId).Distinct().Select(id => new EffectPackManifest { Id = id, Name = id, Items = items.Count(x => x.PackId == id) }).ToArray();
            ById = Items.ToDictionary(i => i.Id, StringComparer.Ordinal);
            Legacy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var it in Items)
            {
                if (it.LegacyIds == null) continue;
                foreach (var old in it.LegacyIds)
                    Legacy[old] = it.Id;
            }
        }
    }

    static T? Read<T>(Assembly asm, string name)
    {
        using var s = asm.GetManifestResourceStream(name);
        if (s == null) return default;
        using var r = new StreamReader(s);
        return JsonSerializer.Deserialize<T>(r.ReadToEnd(), Json);
    }

    /// <summary>Extract a bundled font to a cache folder and return its path.</summary>
    public static string FontPath(string family)
    {
        string file = family switch
        {
            "Anton" => "Anton-Regular.ttf",
            "Bebas Neue" => "BebasNeue-Regular.ttf",
            "Archivo Black" => "ArchivoBlack-Regular.ttf",
            "Poppins" or "Poppins SemiBold" => "Poppins-SemiBold.ttf",
            "Poppins Bold" => "Poppins-Bold.ttf",
            "Poppins ExtraBold" => "Poppins-ExtraBold.ttf",
            "Poppins Black" => "Poppins-Black.ttf",
            "Montserrat" or "Montserrat-Regular" => "Montserrat-Regular.ttf",
            "Montserrat-Bold" or "Montserrat Bold" => "Montserrat-Bold.ttf",
            "Montserrat-ExtraBold" => "Montserrat-ExtraBold.ttf",
            "Inter" => "Inter-Bold.ttf",
            "Oswald" => "Oswald-Bold.ttf",
            "Playfair Display" => "PlayfairDisplay-Bold.ttf",
            "Cinzel" => "Cinzel-Bold.ttf",
            "Cormorant Garamond" => "CormorantGaramond-Bold.ttf",
            "EB Garamond" => "EBGaramond-Regular.ttf",
            "Lora" => "Lora-Bold.ttf",
            "DM Serif Display" => "DMSerifDisplay-Regular.ttf",
            "Abril Fatface" => "AbrilFatface-Regular.ttf",
            "Great Vibes" => "GreatVibes-Regular.ttf",
            "Caveat" => "Caveat-Bold.ttf",
            "Righteous" => "Righteous-Regular.ttf",
            "Bangers" => "Bangers-Regular.ttf",
            "Lilita One" => "LilitaOne-Regular.ttf",
            "Monoton" => "Monoton-Regular.ttf",
            "VT323" => "VT323-Regular.ttf",
            "Press Start 2P" => "PressStart2P-Regular.ttf",
            "Space Mono" => "SpaceMono-Bold.ttf",
            "Permanent Marker" => "PermanentMarker-Regular.ttf",
            "Noto Sans Symbols 2" => "NotoSansSymbols2-Regular.ttf",
            _ => "Anton-Regular.ttf",
        };
        return ExtractFont(file);
    }

    public static string ExtractFont(string fileName)
    {
        string dir = Path.Combine(Path.GetTempPath(), "vedit-effect-fonts");
        Directory.CreateDirectory(dir);
        string dest = Path.Combine(dir, fileName);
        if (File.Exists(dest) && new FileInfo(dest).Length > 0) return dest;
        var asm = typeof(EffectLibrary).Assembly;
        string? res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase) || n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
        if (res == null) throw new FileNotFoundException("Bundled font missing: " + fileName);
        using var s = asm.GetManifestResourceStream(res)!;
        using var f = File.Create(dest);
        s.CopyTo(f);
        return dest;
    }

    public static IReadOnlyList<string> BundledFontFiles()
    {
        var asm = typeof(EffectLibrary).Assembly;
        return asm.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).Select(n => n.Split('.').Reverse().Skip(1).First() + ".ttf").Distinct().ToArray();
    }
}
