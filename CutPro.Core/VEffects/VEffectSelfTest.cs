using SkiaSharp;

namespace CutPro;

public static class VEffectSelfTest
{
    public static int Run(Action<string, bool, string> check, string? artifactDir = null)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        fail += VEffectsTokens.SelfCheck(check);

        One("linear mid", Math.Abs(VEffectEase.Apply(0.5, VEffectEase.Linear) - 0.5) < 1e-6);
        One("smooth starts slow", VEffectEase.Apply(0.25, VEffectEase.Smooth) < 0.25);
        One("ease out ends slow", VEffectEase.Apply(0.75, VEffectEase.EaseOut) > 0.75);
        double back = VEffectEase.Apply(0.7, VEffectEase.Back);
        One("back overshoots", back > 1.0, back.ToString("0.000"));
        One("bounce ends at 1", Math.Abs(VEffectEase.Bounce(1) - 1) < 1e-6);
        One("bounce mid above linear", VEffectEase.Bounce(0.5) > 0.5);

        var hold = new VEffectProp
        {
            Keys = [new() { T = 0, V = [10], Hold = true }, new() { T = 1, V = [90] }],
        };
        One("hold stays", Math.Abs(VEffectEval.Num(hold, 0.5) - 10) < 1e-6);

        var pos = new VEffectProp
        {
            Keys =
            [
                new() { T = 0, V = [0, 0] },
                new() { T = 1, V = [100, 50], Ease = new VEffectEaseSpec { Preset = "Linear" } },
            ],
        };
        var mid = VEffectEval.Vec(pos, 0.5);
        One("motion path mid x", Math.Abs(mid.x - 50) < 1e-6, mid.x.ToString("0.00"));
        One("motion path mid y", Math.Abs(mid.y - 25) < 1e-6, mid.y.ToString("0.00"));

        var sample = VEffectIo.GraceTitle();
        string json = VEffectIo.Write(sample);
        var round = VEffectIo.Read(json);
        One("round trip format", round.Format == "veffect/1");
        One("round trip layers", round.Layers.Count == sample.Layers.Count);
        One("round trip back ease", round.Layers[0].Transform.Position.Keys[1].Ease?.Preset == "Back");
        One("controls bind text", VEffectEval.Bind("{text}", round, null) == "GRACE");
        One("reserved cutout is not an mvp type", !VEffectsTokens.LayerTypes.Contains("cutout"));

        var spec = """
            {"format":"veffect/1","id":"title-behind-speaker","canvas":{"w":1080,"h":1920,"fps":30,"duration":3.0},
             "controls":[{"id":"text","type":"text","default":"GRACE"},{"id":"color","type":"color","default":"#FFD25A"}],
             "layers":[{"id":"title","type":"text","text":"{text}","fill":"{color}","blend":"normal","motionBlur":true,
               "transform":{"position":[{"t":0.0,"v":[540,1400]},{"t":0.9,"v":[540,612],"ease":{"in":[0.34,1.56,0.64,1]}}],
               "opacity":[{"t":0.0,"v":0},{"t":0.45,"v":1}]}},
               {"id":"clip","type":"video","source":"clip"}]}
            """;
        var parsed = VEffectIo.Read(spec);
        One("spec sample parses", parsed.Layers.Count == 2 && parsed.Canvas.W == 1080);
        One("spec sample position keys", parsed.Layers[0].Transform.Position.Keys.Count == 2);

        string? clip = FfmpegFrameSource.FindTestClip();
        One("real test clip is present", clip != null && File.Exists(clip), clip ?? "missing");
        if (clip == null) return fail;

        var sources = new Dictionary<string, string> { ["clip"] = clip };
        var compositor = new VEffectCompositor(new FfmpegFrameSource(), sources);
        using var preview = compositor.Render(sample, 1.0, 540, 960);
        One("preview has size", preview.Width == 540 && preview.Height == 960);
        int gold = VEffectPixels.CountNear(preview, new SKColor(255, 210, 90), 40);
        One("preview draws gold title pixels", gold > 80, gold.ToString());

        using var again = compositor.Render(sample, 1.0, 540, 960);
        double same = VEffectPixels.MeanAbsDiff(preview, again);
        One("same compositor is deterministic", same < 0.01, same.ToString("0.000"));

        var videoText = VEffectIo.VideoInText();
        using var vit = compositor.Render(videoText, 1.0, 270, 480);
        One("video-in-text renders", vit.Width == 270);

        if (artifactDir != null)
        {
            Directory.CreateDirectory(artifactDir);
            VEffectPixels.SavePng(preview, Path.Combine(artifactDir, "preview-grace-1s.png"));
            string exportPath = Path.Combine(artifactDir, "grace-title-export.mp4");
            var exported = VEffectExport.Run(sample, sources, exportPath, 540, 960);
            One("export keyframed composition", exported.Ok, exported.Detail);
            if (exported.Ok)
            {
                var frame = FrameGrab.Bgra(exportPath, 1.0, 540, 960);
                One("export frame decoded", frame != null);
                if (frame != null)
                {
                    using var expBmp = VEffectPixels.FromBgra(frame, 540, 960);
                    VEffectPixels.SavePng(expBmp, Path.Combine(artifactDir, "export-grace-1s.png"));
                    double diff = VEffectPixels.MeanAbsDiff(preview, expBmp);
                    // Encode/decode adds a little error; preview and export share the compositor.
                    One("preview matches export frame", diff < 12, diff.ToString("0.00"));
                }
            }
        }

        string tmp = Path.Combine(Path.GetTempPath(), "veffect-preset-test");
        Directory.CreateDirectory(tmp);
        string saved = Path.Combine(tmp, "grace.veffect");
        VEffectIo.Save(sample, saved);
        var loaded = VEffectIo.Load(saved);
        One("file round trip", loaded.Id == "grace-title");
        var item = VEffectPresets.ToGalleryItem(loaded);
        One("preset becomes a gallery card", item.Id.StartsWith("veffect-") && item.Name.Contains("GRACE"));

        var cache = new VEffectCache();
        One("empty cache has no fake cutout", !cache.TryMatte("clip", 0, out _));
        return fail;
    }
}
