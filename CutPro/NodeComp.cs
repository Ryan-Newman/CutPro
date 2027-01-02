using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace CutPro;

/// <summary>Fusion-style node kinds for the first compositor slice (MediaIn → tools → MediaOut; Merge + Solid for a second layer).</summary>
public enum CompNodeKind
{
    MediaIn, Solid, BrightnessContrast, Blur, Merge, MediaOut,
}

/// <summary>One node on a clip's node graph. Ports are fixed by kind: MediaIn/Solid/tools have <c>out</c>; Merge has <c>fg</c>+<c>bg</c> in and <c>out</c>; MediaOut has <c>in</c>.</summary>
public sealed class CompNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public CompNodeKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Brightness (−100…100), blur radius (0…100 logical px at 720), Merge opacity (0…100), Solid unused.</summary>
    public double Amount { get; set; }
    /// <summary>BrightnessContrast contrast (−100…100).</summary>
    public double Contrast { get; set; }
    /// <summary>Solid colour (#RRGGBB or #AARRGGBB).</summary>
    public string Color { get; set; } = "#808080";
    /// <summary>Solid opacity 0…100 (alpha of the generated plate).</summary>
    public double Opacity { get; set; } = 100;
    public CompNode Clone() => (CompNode)MemberwiseClone();
}

/// <summary>A wire from one node's output port to another's input port.</summary>
public sealed class CompLink
{
    public string From { get; set; } = "";
    public string FromPort { get; set; } = "out";
    public string To { get; set; } = "";
    public string ToPort { get; set; } = "in";
    public CompLink Clone() => (CompLink)MemberwiseClone();
}

/// <summary>Per-clip Fusion-style node graph. Null on the clip = no compositor; <see cref="Enabled"/> false keeps the graph for editing without applying it.</summary>
public sealed class NodeGraph
{
    public bool Enabled { get; set; }
    public List<CompNode> Nodes { get; set; } = new();
    public List<CompLink> Links { get; set; } = new();
    public NodeGraph Clone()
    {
        var g = new NodeGraph { Enabled = Enabled };
        foreach (var n in Nodes) g.Nodes.Add(n.Clone());
        foreach (var l in Links) g.Links.Add(l.Clone());
        return g;
    }
}

/// <summary>
/// Fusion-style node compositor (first slice): edit a small DAG on a clip (MediaIn, Solid, Brightness/Contrast, Blur, Merge, MediaOut).
/// Preview and export share one ffmpeg graph (<see cref="Graph"/>) inserted into <see cref="Looks.ColourGraph"/>; tests also run a CPU path (<see cref="Apply"/>).
/// </summary>
public static class NodeComp
{
    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public static readonly (CompNodeKind kind, string name, string tip)[] Catalog =
    {
        (CompNodeKind.MediaIn, "MediaIn", "The clip's picture (after key / toon when those run first)"),
        (CompNodeKind.Solid, "Solid", "A flat colour plate"),
        (CompNodeKind.BrightnessContrast, "BrightnessContrast", "Brightness and contrast"),
        (CompNodeKind.Blur, "Blur", "Gaussian soft blur"),
        (CompNodeKind.Merge, "Merge", "Composite foreground over background (Normal)"),
        (CompNodeKind.MediaOut, "MediaOut", "Result back to the timeline"),
    };

    public static string Name(CompNodeKind k) => Catalog.First(x => x.kind == k).name;

    /// <summary>Default graph: MediaIn → MediaOut (passthrough) so the editor opens with a usable chain.</summary>
    public static NodeGraph Default()
    {
        var inn = new CompNode { Kind = CompNodeKind.MediaIn, X = 40, Y = 120 };
        var outn = new CompNode { Kind = CompNodeKind.MediaOut, X = 320, Y = 120 };
        return new NodeGraph
        {
            Enabled = true,
            Nodes = { inn, outn },
            Links = { new CompLink { From = inn.Id, To = outn.Id, ToPort = "in" } },
        };
    }

    /// <summary>True when the graph is enabled, fully wired, and has at least one tool (passthrough MediaIn→MediaOut alone does not run).</summary>
    public static bool Active(NodeGraph? g) => g is { Enabled: true } && Resolve(g) is { } order
        && order.Any(n => n.Kind is not (CompNodeKind.MediaIn or CompNodeKind.MediaOut));

    public static string Sig(NodeGraph? g)
    {
        if (!Active(g)) return "";
        var sb = new StringBuilder();
        sb.Append(g!.Enabled ? '1' : '0');
        foreach (var n in g.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
            sb.Append('|').Append(n.Id).Append(':').Append((int)n.Kind).Append(':').Append(F(n.Amount)).Append(':').Append(F(n.Contrast))
              .Append(':').Append(n.Color).Append(':').Append(F(n.Opacity)).Append('@').Append(F(n.X)).Append(',').Append(F(n.Y));
        foreach (var l in g.Links.OrderBy(l => l.From + l.To + l.ToPort, StringComparer.Ordinal))
            sb.Append('>').Append(l.From).Append('.').Append(l.FromPort).Append('-').Append(l.To).Append('.').Append(l.ToPort);
        return sb.ToString();
    }

    public static string? RoundTrip(NodeGraph g)
    {
        try { return JsonSerializer.Serialize(g, JsonOpts); }
        catch { return null; }
    }
    public static NodeGraph? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<NodeGraph>(json, JsonOpts); }
        catch { return null; }
    }

    /// <summary>Inputs a node accepts: MediaOut → in; tools → in; Merge → fg, bg; sources → none.</summary>
    public static IReadOnlyList<string> InPorts(CompNodeKind k) => k switch
    {
        CompNodeKind.MediaOut or CompNodeKind.BrightnessContrast or CompNodeKind.Blur => new[] { "in" },
        CompNodeKind.Merge => new[] { "fg", "bg" },
        _ => Array.Empty<string>(),
    };
    public static IReadOnlyList<string> OutPorts(CompNodeKind k) => k == CompNodeKind.MediaOut ? Array.Empty<string>() : new[] { "out" };

    static CompNode? Node(NodeGraph g, string id) => g.Nodes.FirstOrDefault(n => n.Id == id);
    static CompLink? LinkTo(NodeGraph g, string to, string port) => g.Links.FirstOrDefault(l => l.To == to && l.ToPort == port);

    /// <summary>Walk MediaOut backwards; returns the ordered process list (sources first) or null if the graph is incomplete / cyclic.</summary>
    public static List<CompNode>? Resolve(NodeGraph g)
    {
        var outs = g.Nodes.Where(n => n.Kind == CompNodeKind.MediaOut).ToList();
        if (outs.Count != 1) return null;
        var order = new List<CompNode>();
        var visiting = new HashSet<string>();
        var done = new HashSet<string>();
        bool Walk(string id)
        {
            if (done.Contains(id)) return true;
            if (!visiting.Add(id)) return false;
            var n = Node(g, id); if (n == null) return false;
            foreach (var p in InPorts(n.Kind))
            {
                var link = LinkTo(g, id, p); if (link == null) return false;
                if (!Walk(link.From)) return false;
            }
            visiting.Remove(id); done.Add(id); order.Add(n); return true;
        }
        return Walk(outs[0].Id) ? order : null;
    }

    /// <summary>ffmpeg filters for the resolved graph, appended onto the clip's picture stream (same insertion point as look effects). "" = none / passthrough.</summary>
    public static string Graph(NodeGraph g, int width, int height, string tag = "")
    {
        var order = Resolve(g); if (order == null || !g.Enabled) return "";
        if (order.All(n => n.Kind is CompNodeKind.MediaIn or CompNodeKind.MediaOut)) return "";

        // Linear MediaIn → tools → MediaOut (no Solid / Merge): one unlabeled comma chain, same style as look effects.
        bool branching = order.Any(n => n.Kind is CompNodeKind.Solid or CompNodeKind.Merge);
        if (!branching)
        {
            var parts = new List<string>();
            foreach (var n in order)
            {
                if (n.Kind == CompNodeKind.BrightnessContrast)
                {
                    double br = n.Amount / 100.0, ct = 1 + n.Contrast / 100.0;
                    parts.Add($"format=gbrp,{LgplColor.Eq(brightness: br, contrast: ct)}");
                }
                else if (n.Kind == CompNodeKind.Blur)
                {
                    double sigma = Math.Max(0.01, Math.Max(0, n.Amount) * Math.Max(0.25, height / 720.0) / 2);
                    parts.Add($"format=gbrp,gblur=sigma={F(sigma)}");
                }
            }
            return string.Join(",", parts);
        }

        // Branching (Solid / Merge): labeled chains ending unlabeled, like Looks glow.
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var rebuilt = new List<string>();
        bool mediaSplit = false;
        foreach (var n in order.Where(n => n.Kind == CompNodeKind.MediaIn))
        {
            mediaSplit = true;
            rebuilt.Add($"format=gbrap,split[nc{tag}mi][nc{tag}hold]");
            labels[n.Id] = $"nc{tag}mi";
        }
        foreach (var n in order)
        {
            if (n.Kind is CompNodeKind.MediaIn or CompNodeKind.MediaOut) continue;
            if (n.Kind == CompNodeKind.Solid)
            {
                var (r, gc, b, a) = Rgba(n.Color, n.Opacity);
                string lab = $"nc{tag}s{n.Id}";
                rebuilt.Add($"color=c=0x{r:X2}{gc:X2}{b:X2}@{(a / 255.0).ToString("0.####", CultureInfo.InvariantCulture)}:s={width}x{height}:d=1,format=gbrap[{lab}]");
                labels[n.Id] = lab;
            }
            else if (n.Kind == CompNodeKind.BrightnessContrast)
            {
                var link = LinkTo(g, n.Id, "in")!; string src = labels[link.From];
                string lab = $"nc{tag}b{n.Id}";
                double br = n.Amount / 100.0, ct = 1 + n.Contrast / 100.0;
                rebuilt.Add($"[{src}]format=gbrp,{LgplColor.Eq(brightness: br, contrast: ct)},format=gbrap[{lab}]");
                labels[n.Id] = lab;
            }
            else if (n.Kind == CompNodeKind.Blur)
            {
                var link = LinkTo(g, n.Id, "in")!; string src = labels[link.From];
                string lab = $"nc{tag}l{n.Id}";
                double sigma = Math.Max(0.01, Math.Max(0, n.Amount) * Math.Max(0.25, height / 720.0) / 2);
                rebuilt.Add($"[{src}]format=gbrp,gblur=sigma={F(sigma)},format=gbrap[{lab}]");
                labels[n.Id] = lab;
            }
            else if (n.Kind == CompNodeKind.Merge)
            {
                var fgL = LinkTo(g, n.Id, "fg")!; var bgL = LinkTo(g, n.Id, "bg")!;
                string fg = labels[fgL.From], bg = labels[bgL.From];
                string lab = $"nc{tag}m{n.Id}";
                double op = Math.Clamp(n.Amount != 0 ? n.Amount : 100, 0, 100) / 100.0;
                rebuilt.Add($"[{bg}][{fg}]blend=all_mode=normal:all_opacity={F(op)},format=gbrap[{lab}]");
                labels[n.Id] = lab;
            }
        }
        var outN = order.First(n => n.Kind == CompNodeKind.MediaOut);
        string res = labels[LinkTo(g, outN.Id, "in")!.From];
        if (mediaSplit) rebuilt.Add($"[nc{tag}hold]nullsink");
        rebuilt.Add($"[{res}]format=gbrp");
        return string.Join(";", rebuilt);
    }

    /// <summary>CPU apply for tests: BGRA buffer in place. Supports the same node set as <see cref="Graph"/>.</summary>
    public static bool Apply(NodeGraph g, byte[] bgra, int w, int h, int stride)
    {
        var order = Resolve(g); if (order == null || !g.Enabled) return false;
        if (order.All(n => n.Kind is CompNodeKind.MediaIn or CompNodeKind.MediaOut)) return true;

        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        byte[] CopyBuf() { var b = new byte[stride * h]; Buffer.BlockCopy(bgra, 0, b, 0, b.Length); return b; }

        foreach (var n in order)
        {
            if (n.Kind == CompNodeKind.MediaIn) { images[n.Id] = CopyBuf(); continue; }
            if (n.Kind == CompNodeKind.Solid)
            {
                var (r, gc, b, a) = Rgba(n.Color, n.Opacity);
                var buf = new byte[stride * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        buf[i] = b; buf[i + 1] = gc; buf[i + 2] = r; buf[i + 3] = a;
                    }
                images[n.Id] = buf; continue;
            }
            if (n.Kind == CompNodeKind.BrightnessContrast)
            {
                var src = images[LinkTo(g, n.Id, "in")!.From];
                var dst = new byte[src.Length];
                double br = n.Amount / 100.0 * 255, ct = 1 + n.Contrast / 100.0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        for (int c = 0; c < 3; c++)
                        {
                            double v = src[i + c];
                            v = (v - 127.5) * ct + 127.5 + br;
                            dst[i + c] = (byte)Math.Clamp((int)Math.Round(v), 0, 255);
                        }
                        dst[i + 3] = src[i + 3];
                    }
                images[n.Id] = dst; continue;
            }
            if (n.Kind == CompNodeKind.Blur)
            {
                var src = images[LinkTo(g, n.Id, "in")!.From];
                double sigma = Math.Max(0.01, Math.Max(0, n.Amount) * Math.Max(0.25, h / 720.0) / 2);
                images[n.Id] = BoxBlur(src, w, h, stride, sigma); continue;
            }
            if (n.Kind == CompNodeKind.Merge)
            {
                var fg = images[LinkTo(g, n.Id, "fg")!.From];
                var bg = images[LinkTo(g, n.Id, "bg")!.From];
                double op = Math.Clamp(n.Amount != 0 ? n.Amount : 100, 0, 100) / 100.0;
                var dst = new byte[bg.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        double fa = fg[i + 3] / 255.0 * op, ba = bg[i + 3] / 255.0;
                        double outA = fa + ba * (1 - fa);
                        for (int c = 0; c < 3; c++)
                        {
                            double fv = fg[i + c] / 255.0, bv = bg[i + c] / 255.0;
                            double o = outA <= 1e-6 ? 0 : (fv * fa + bv * ba * (1 - fa)) / outA;
                            dst[i + c] = (byte)Math.Clamp((int)Math.Round(o * 255), 0, 255);
                        }
                        dst[i + 3] = (byte)Math.Clamp((int)Math.Round(outA * 255), 0, 255);
                    }
                images[n.Id] = dst; continue;
            }
            if (n.Kind == CompNodeKind.MediaOut)
            {
                var src = images[LinkTo(g, n.Id, "in")!.From];
                Buffer.BlockCopy(src, 0, bgra, 0, Math.Min(src.Length, bgra.Length));
            }
        }
        return true;
    }

    static byte[] BoxBlur(byte[] src, int w, int h, int stride, double sigma)
    {
        int radius = Math.Max(1, (int)Math.Round(sigma * 1.5));
        var tmp = new byte[src.Length]; var dst = new byte[src.Length];
        Buffer.BlockCopy(src, 0, dst, 0, src.Length);
        for (int pass = 0; pass < 2; pass++)
        {
            Buffer.BlockCopy(dst, 0, tmp, 0, dst.Length);
            // horizontal
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0, n = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int xx = Math.Clamp(x + k, 0, w - 1); int i = y * stride + xx * 4;
                        b += tmp[i]; g += tmp[i + 1]; r += tmp[i + 2]; a += tmp[i + 3]; n++;
                    }
                    int o = y * stride + x * 4;
                    dst[o] = (byte)(b / n); dst[o + 1] = (byte)(g / n); dst[o + 2] = (byte)(r / n); dst[o + 3] = (byte)(a / n);
                }
            Buffer.BlockCopy(dst, 0, tmp, 0, dst.Length);
            // vertical
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0, n = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int yy = Math.Clamp(y + k, 0, h - 1); int i = yy * stride + x * 4;
                        b += tmp[i]; g += tmp[i + 1]; r += tmp[i + 2]; a += tmp[i + 3]; n++;
                    }
                    int o = y * stride + x * 4;
                    dst[o] = (byte)(b / n); dst[o + 1] = (byte)(g / n); dst[o + 2] = (byte)(r / n); dst[o + 3] = (byte)(a / n);
                }
        }
        return dst;
    }

    public static (byte r, byte g, byte b, byte a) Rgba(string color, double opacityPct)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(color);
            byte a = (byte)Math.Clamp((int)Math.Round(c.A * Math.Clamp(opacityPct, 0, 100) / 100.0), 0, 255);
            if (color.Length <= 7) a = (byte)Math.Clamp((int)Math.Round(255 * Math.Clamp(opacityPct, 0, 100) / 100.0), 0, 255);
            return (c.R, c.G, c.B, a);
        }
        catch { return (128, 128, 128, (byte)Math.Clamp((int)Math.Round(255 * Math.Clamp(opacityPct, 0, 100) / 100.0), 0, 255)); }
    }

    public static CompNode AddNode(NodeGraph g, CompNodeKind kind, double x, double y)
    {
        if (kind == CompNodeKind.MediaIn && g.Nodes.Any(n => n.Kind == CompNodeKind.MediaIn))
            return g.Nodes.First(n => n.Kind == CompNodeKind.MediaIn);
        if (kind == CompNodeKind.MediaOut && g.Nodes.Any(n => n.Kind == CompNodeKind.MediaOut))
            return g.Nodes.First(n => n.Kind == CompNodeKind.MediaOut);
        var n = new CompNode { Kind = kind, X = x, Y = y };
        if (kind == CompNodeKind.Blur) n.Amount = 12;
        if (kind == CompNodeKind.Merge) n.Amount = 100;
        if (kind == CompNodeKind.Solid) { n.Color = "#FF3366"; n.Opacity = 100; }
        g.Nodes.Add(n);
        return n;
    }

    public static bool Connect(NodeGraph g, string fromId, string fromPort, string toId, string toPort)
    {
        var from = Node(g, fromId); var to = Node(g, toId);
        if (from == null || to == null) return false;
        if (!OutPorts(from.Kind).Contains(fromPort) || !InPorts(to.Kind).Contains(toPort)) return false;
        g.Links.RemoveAll(l => l.To == toId && l.ToPort == toPort);
        g.Links.Add(new CompLink { From = fromId, FromPort = fromPort, To = toId, ToPort = toPort });
        return true; // incomplete graphs are allowed while editing
    }

    public static void RemoveNode(NodeGraph g, string id)
    {
        var n = Node(g, id); if (n == null) return;
        if (n.Kind is CompNodeKind.MediaIn or CompNodeKind.MediaOut) return; // keep terminals
        g.Links.RemoveAll(l => l.From == id || l.To == id);
        g.Nodes.RemoveAll(x => x.Id == id);
    }
}
