using System.Text;

namespace CutPro;

/// <summary>
/// Clip-level video effect stack order (Effect Controls → Video effect stack). Stages beyond nested look FX
/// (<see cref="LookFx.Order"/>): key, toon, node comp, looks, warp, grade. Null <see cref="Clip.FxOrder"/> = the
/// default parity chain. A custom order is honored by the export and the preview decoder so both stay matched.
/// </summary>
public static class VideoFx
{
    public static readonly string[] Stages = { "key", "toon", "comp", "looks", "warp", "grade" };

    public static readonly (string id, string label)[] Labels =
    {
        ("key", "Ultra key"),
        ("toon", "Drawn look"),
        ("comp", "Node Comp"),
        ("looks", "Look effects"),
        ("warp", "Warp (lens / pin / distort)"),
        ("grade", "Lumetri Color"),
    };

    /// <summary>Stages in the order they run (unknown names dropped, missing ones appended in the default order).</summary>
    public static List<string> OrderOf(Clip c)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var r = new List<string>();
        if (c.FxOrder != null)
            foreach (var s in c.FxOrder)
                if (Stages.Contains(s, StringComparer.OrdinalIgnoreCase) && seen.Add(s.ToLowerInvariant()))
                    r.Add(s.ToLowerInvariant());
        foreach (var s in Stages) if (seen.Add(s)) r.Add(s);
        return r;
    }

    public static bool IsDefault(Clip c)
    {
        if (c.FxOrder == null) return true;
        var o = OrderOf(c);
        if (o.Count != Stages.Length) return false;
        for (int i = 0; i < Stages.Length; i++) if (o[i] != Stages[i]) return false;
        return true;
    }

    /// <summary>True when the clip uses a non-default stack order (preview/export share one ffmpeg graph).</summary>
    public static bool Custom(Clip c) => !IsDefault(c);

    public static void Move(Clip c, string name, int dir)
    {
        var s = OrderOf(c);
        int i = s.IndexOf(name);
        int j = i + dir;
        if (i < 0 || j < 0 || j >= s.Count) return;
        (s[i], s[j]) = (s[j], s[i]);
        c.FxOrder = s;
    }

    public static bool Active(Clip c, string stage) => stage switch
    {
        "key" => Keyer.Active(c.Key),
        "toon" => Toon.Active(c.Toon),
        "comp" => NodeComp.Active(c.Comp),
        "looks" => Looks.Active(c.Looks),
        "warp" => Warp.Active(c),
        "grade" => Grade.For(c.Grade) != null,
        _ => false,
    };

    public static string Sig(Clip c) => string.Join(",", OrderOf(c));

    /// <summary>Warp runs in the decoder when the usual rule says so, or when a custom stack needs graph parity.</summary>
    public static bool WarpInDecoder(Clip c) => Warp.Active(c) && (Warp.InDecoder(c) || Custom(c));

    /// <summary>Grade is baked into the graph when a later stack stage is active, or the stack is custom.</summary>
    public static bool GradeInGraph(Clip c)
    {
        if (Grade.For(c.Grade) == null) return false;
        if (Custom(c)) return true;
        var o = OrderOf(c);
        int gi = o.IndexOf("grade");
        for (int i = gi + 1; i < o.Count; i++) if (Active(c, o[i])) return true;
        return false;
    }

    /// <summary>Drawn look + node comp + look effects in stack order ("" = none).</summary>
    public static string ColourGraph(Clip c, int height, string tag = "", int width = 0)
    {
        var parts = new List<string>();
        foreach (var stage in OrderOf(c))
        {
            if (stage == "toon" && Toon.Active(c.Toon)) parts.Add(Toon.Graph(c.Toon!, height, tag));
            else if (stage == "comp" && NodeComp.Active(c.Comp)) parts.Add(NodeComp.Graph(c.Comp!, width > 0 ? width : Editor.OutW, height, tag));
            else if (stage == "looks" && Looks.Active(c.Looks)) parts.Add(Looks.Graph(c.Looks!, height, tag));
        }
        return string.Join(",", parts);
    }

    /// <summary>Temp .cube path for a LUT (stable per signature so decoder graphs can cache).</summary>
    public static string CubePath(Grade.Lut lut)
    {
        var dir = Path.Combine(Path.GetTempPath(), "cutpro_fx");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "g_" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(lut.Sig)))[..16] + ".cube");
        if (!File.Exists(file)) Grade.WriteCube(lut, file);
        return file;
    }

    /// <summary>lut3d filter: absolute path for preview decoders; bare name when export cwd is %TEMP%.</summary>
    public static string LutFilter(Grade.Lut lut, bool absolute)
    {
        var path = CubePath(lut);
        if (!absolute) return $"lut3d=file={Path.GetFileName(path)}:interp=tetrahedral";
        string abs = path.Replace("\\", "/").Replace(":", "\\:");
        return $"lut3d=file='{abs}':interp=tetrahedral";
    }

    static string Join(IEnumerable<string> parts) => string.Join(",", parts.Where(p => p.Length > 0));

    /// <summary>
    /// One linear ffmpeg chain for the ordered stack (no labeled split except key's matte carry and warp's internal splits).
    /// Used by the preview decoder when the stack is custom or grade sits before a later stage; export uses the same stage order
    /// with its own label bookkeeping for key/warp alphas.
    /// </summary>
    public static string OrderedChain(Clip c, int w, int h, bool pin, bool absoluteLut)
    {
        var outParts = new List<string>();
        var afterKey = new List<string>(); // planar RGB colour work while a key matte is pending
        bool keyed = false;

        void FlushColour()
        {
            if (afterKey.Count == 0) return;
            outParts.Add(Join(afterKey));
            afterKey.Clear();
        }

        void EmitColour(string filter)
        {
            if (filter.Length == 0) return;
            if (keyed) afterKey.Add(filter);
            else outParts.Add(filter);
        }

        void EmitKey()
        {
            if (!Keyer.Active(c.Key) || keyed) return;
            FlushColour();
            // open key: graph to RGBA, then colour work (if any) with matte carried — closed when we flush key or warp
            keyed = true;
        }

        void CloseKey()
        {
            if (!keyed) return;
            string col = Join(afterKey);
            afterKey.Clear();
            string kg = Keyer.Graph(c.Key!, w, h);
            outParts.Add(col == "" ? kg : Keyer.DecoderGraph(c.Key, col, w, h));
            keyed = false;
        }

        foreach (var stage in OrderOf(c))
        {
            if (!Active(c, stage) && stage != "warp") continue;
            if (stage == "warp" && !(pin && Warp.Active(c))) continue;

            switch (stage)
            {
                case "key":
                    EmitKey();
                    break;
                case "toon":
                    EmitColour(Toon.Graph(c.Toon!, h, ""));
                    break;
                case "comp":
                    EmitColour(NodeComp.Graph(c.Comp!, w, h, ""));
                    break;
                case "looks":
                    EmitColour(Looks.Graph(c.Looks!, h, ""));
                    break;
                case "grade":
                    if (Grade.For(c.Grade) is { } lut) EmitColour(LutFilter(lut, absoluteLut));
                    break;
                case "warp":
                    // warp needs RGBA with any pending key matte merged, then Warp.Graph
                    if (keyed)
                    {
                        string col = Join(afterKey);
                        afterKey.Clear();
                        string kg = Keyer.Graph(c.Key!, w, h);
                        string body = col == "" ? kg : $"{kg},split[ka][kb];[kb]{col}[kt];[ka]alphaextract[kx];[kt][kx]alphamerge,format=rgba";
                        outParts.Add(body);
                        keyed = false;
                    }
                    else FlushColour();
                    outParts.Add(Warp.Graph(c, w, h, "", null));
                    break;
            }
        }
        CloseKey();
        FlushColour();
        return Join(outParts);
    }

    /// <summary>Preview decoder graph for a clip at w×h. Default stack keeps the historical split; custom uses <see cref="OrderedChain"/>.</summary>
    public static string DecoderGraph(Clip c, int w, int h, bool srcAlpha = false, bool pin = true)
    {
        string g;
        if (!Custom(c) && !GradeInGraph(c))
        {
            g = Keyer.DecoderGraph(c.Key, ColourGraph(c, h, "", w), w, h);
            if (pin && Warp.Active(c)) g = g == "" ? Warp.Graph(c, w, h, "", null) : g + "," + Warp.Graph(c, w, h, "", null);
        }
        else g = OrderedChain(c, w, h, pin, absoluteLut: true);

        if (srcAlpha && g != "")
            g = Keyer.Active(c.Key) && Active(c, "key")
                ? $"split[sa][sb];[sa]alphaextract[sx];[sb]format=gbrp,{g},split[sk][sl];[sl]alphaextract[sy];[sy][sx]blend=all_mode=multiply[sz];[sk][sz]alphamerge,format=rgba"
                : $"split[sa][sb];[sa]alphaextract[sx];[sb]format=gbrp,{g}[st];[st][sx]alphamerge,format=rgba";
        return g;
    }
}
