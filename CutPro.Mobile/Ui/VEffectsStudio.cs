using CutPro;
using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace CutPro.Mobile;

public sealed partial class RootPage
{
    internal void ShowStudioGraphForShot()
    {
        studioSheet = "Graph";
        Vm.Go(AppScreen.VEffects);
        Rebuild();
    }

    string studioSheet = "Layers";
    string studioEase = "Back";
    VEffectDoc? studioDoc;

    View BuildVEffectsStudio()
    {
        bool light = Vm.Mode == ThemeMode.Light;
        var tok = VEffectsTokens.Palette(light);
        bool android = DeviceInfo.Platform == DevicePlatform.Android;
        studioDoc ??= OpenStudioDoc();
        var root = new Grid
        {
            BackgroundColor = ThemeService.C(tok.Bg),
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
        };
        root.Add(StudioTop(tok, android), 0, 0);
        root.Add(StudioStage(tok, android), 0, 1);
        root.Add(StudioTools(tok, android), 0, 2);
        root.Add(StudioDope(tok), 0, 3);
        root.Add(StudioSeg(tok, android), 0, 4);
        if (studioSheet is "Graph" or "Props" or "Masks")
        {
            var sheet = StudioGraphSheet(tok, android);
            root.Add(sheet);
            Grid.SetRowSpan(sheet, 5);
        }
        return root;
    }

    VEffectDoc OpenStudioDoc()
    {
        if (!string.IsNullOrWhiteSpace(Vm.Project.VEffectJson))
        {
            try { return VEffectIo.Read(Vm.Project.VEffectJson); }
            catch { }
        }
        var doc = VEffectIo.GraceTitle();
        Vm.Project.VEffectJson = VEffectIo.Write(doc);
        return doc;
    }

    View StudioTop(VEffectsPalette tok, bool android)
    {
        var title = new VerticalStackLayout
        {
            Children =
            {
                Lbl("V-Effects Studio", android ? 22 : 17, android ? 400 : 600, tok.Text),
                Lbl("GRACE title · 3.0 s", 12, 500, tok.Text2),
            },
        };
        View done = android ? Icon("back", tok.Text, 24) : Lbl("Done", 17, 600, tok.GoldText);
        BindTap(done, () =>
        {
            if (studioDoc != null) Vm.Project.VEffectJson = VEffectIo.Write(studioDoc);
            Vm.Go(AppScreen.Timeline);
        });
        var save = Icon("save", tok.GoldText, 22);
        BindTap(save, () =>
        {
            if (studioDoc == null) return;
            VEffectPresets.Save(studioDoc, studioDoc.Name);
            Vm.Project.VEffectJson = VEffectIo.Write(studioDoc);
        });
        var row = new Grid { Padding = new Thickness(12, android ? 8 : 4), ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, HeightRequest = android ? 64 : 48 };
        row.Add(done, 0, 0);
        title.HorizontalOptions = LayoutOptions.Center;
        row.Add(title, 1, 0);
        row.Add(save, 2, 0);
        return row;
    }

    View StudioStage(VEffectsPalette tok, bool android)
    {
        var stage = new Grid { BackgroundColor = ThemeService.C(tok.Chrome) };
        var img = new Image { HeightRequest = android ? VEffectsTokens.AndroidViewer : VEffectsTokens.IosViewer, Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        img.Source = studioPreview;
        stage.Add(img);
        if (studioPreview == null) _ = LoadStudioPreview(img);
        var rail = new VerticalStackLayout
        {
            Spacing = 6, Padding = 6, Margin = new Thickness(10, 14, 0, 0),
            BackgroundColor = ThemeService.C(tok.Surface),
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
        };
        if (studioDoc != null)
        {
            foreach (var layer in studioDoc.Layers)
            {
                var chip = new Border
                {
                    WidthRequest = VEffectsTokens.PhoneLayerHit, HeightRequest = VEffectsTokens.PhoneLayerHit,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                    BackgroundColor = ThemeService.C(VEffectsTokens.TrackColor(layer.Type)),
                    Content = Lbl(layer.Type[..1].ToUpperInvariant(), 14, 700, "#FFFFFF"),
                };
                rail.Add(chip);
            }
        }
        var plus = new Border
        {
            WidthRequest = VEffectsTokens.PhoneLayerHit, HeightRequest = VEffectsTokens.PhoneLayerHit,
            Stroke = ThemeService.C(tok.Border), StrokeThickness = 1.5,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = Lbl("+", 20, 600, tok.GoldText),
        };
        rail.Add(plus);
        stage.Add(rail);
        return stage;
    }

    ImageSource? studioPreview;

    string? StudioClip()
    {
        string? env = Environment.GetEnvironmentVariable("VEFFECT_CLIP");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        foreach (var candidate in new[]
        {
            Path.Combine(FileSystem.AppDataDirectory, "short-portrait.mp4"),
            Path.Combine(FileSystem.CacheDirectory, "short-portrait.mp4"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "short-portrait.mp4"),
            "/data/local/tmp/short-portrait.mp4",
        })
            if (File.Exists(candidate)) return candidate;
        return Vm.Project.Clips.Select(c => Vm.Project.MediaOf(c)?.Path).FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p) && !SampleMedia.IsSample(p));
    }

    async Task LoadStudioPreview(Image img)
    {
        try
        {
            studioDoc ??= OpenStudioDoc();
            string? clip = StudioClip();
            if (clip == null)
            {
                File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "veffect-preview.txt"), "no clip");
                return;
            }
            var doc = studioDoc;
            double t = Vm.Time > 0 ? Vm.Time : 1.0;
            var bytes = await Task.Run(() =>
            {
                var compositor = new VEffectCompositor(new MobileFrameSource(), new Dictionary<string, string> { ["clip"] = clip });
                using var bmp = compositor.Render(doc, t, 270, 480);
                using var image = SKImage.FromBitmap(bmp);
                using var data = image.Encode(SKEncodedImageFormat.Png, 90);
                return data.ToArray();
            });
            studioPreview = ImageSource.FromStream(() => new MemoryStream(bytes));
            File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "veffect-preview.txt"), "ok " + bytes.Length);
            MainThread.BeginInvokeOnMainThread(() => img.Source = studioPreview);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(FileSystem.AppDataDirectory, "veffect-preview.txt"), ex.ToString());
        }
    }

    View StudioTools(VEffectsPalette tok, bool android)
    {
        var row = new HorizontalStackLayout { Spacing = 6, Padding = new Thickness(12, 8), HeightRequest = 56 };
        foreach (var t in new[] { "Select", "Mask", "Text", "Shape", "Cutout", "Track" })
        {
            bool on = t == "Select";
            bool phase2 = t is "Cutout" or "Track";
            var chip = new Border
            {
                HeightRequest = VEffectsTokens.PhoneToolH,
                Padding = new Thickness(10, 0),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = android ? 12 : 20 },
                BackgroundColor = on ? ThemeService.C(tok.Gold) : ThemeService.C(tok.Raised),
                Content = Lbl(t, 13, 600, on ? tok.OnGold : phase2 ? tok.Text2 : tok.Text),
            };
            row.Add(chip);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row };
    }

    View StudioDope(VEffectsPalette tok)
    {
        var col = new VerticalStackLayout { Padding = new Thickness(8, 0), Spacing = 2 };
        if (studioDoc == null) return col;
        foreach (var layer in studioDoc.Layers.Take(3))
        {
            var row = new Grid { HeightRequest = 34, ColumnDefinitions = { new ColumnDefinition(80), new ColumnDefinition(GridLength.Star) } };
            row.Add(Lbl(layer.Name, 12, 500, tok.Text), 0, 0);
            row.Add(new BoxView { Color = ThemeService.C(VEffectsTokens.TrackColor(layer.Type)), HeightRequest = 18, CornerRadius = 5, VerticalOptions = LayoutOptions.Center }, 1, 0);
            col.Add(row);
        }
        return col;
    }

    View StudioSeg(VEffectsPalette tok, bool android)
    {
        var row = new Grid { Padding = new Thickness(12, 8, 12, 6), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        string[] items = ["Layers", "Props", "Graph", "Masks"];
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            bool on = studioSheet == items[i];
            var cell = new Border
            {
                HeightRequest = android ? 40 : 34,
                BackgroundColor = on ? ThemeService.C(tok.Sel) : ThemeService.C(tok.Raised),
                Content = Lbl(items[i], 13, on ? 700 : 500, on ? tok.GoldText : tok.Text),
            };
            BindTap(cell, () => { studioSheet = items[k]; Rebuild(); });
            row.Add(cell, i, 0);
        }
        return row;
    }

    View StudioGraphSheet(VEffectsPalette tok, bool android)
    {
        var sheet = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = 16,
            BackgroundColor = ThemeService.C(tok.Surface),
            VerticalOptions = LayoutOptions.End,
            HeightRequest = android ? VEffectsTokens.AndroidSheetStudio : VEffectsTokens.IosSheetStudio,
        };
        sheet.Add(Lbl(studioSheet == "Graph" ? "Graph" : studioSheet, android ? 22 : 17, android ? 400 : 600, tok.Text));
        sheet.Add(Lbl("Position Y", 14, 500, tok.Text2));
        sheet.Add(new GraphicsView
        {
            HeightRequest = 180,
            Drawable = new StudioCurveDrawable(tok, studioEase),
            BackgroundColor = ThemeService.C(tok.Bg),
        });
        var chips = new HorizontalStackLayout { Spacing = 8 };
        foreach (var e in new[] { "Linear", "Smooth", "Ease out", "Back", "Bounce" })
        {
            bool on = studioEase == e;
            var chip = new Border
            {
                HeightRequest = android ? 32 : 34,
                Padding = new Thickness(14, 0),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = android ? 8 : 17 },
                BackgroundColor = on ? ThemeService.C(tok.Gold) : ThemeService.C(tok.Raised),
                Content = Lbl(e, 14, on ? 600 : 500, on ? tok.OnGold : tok.Text),
            };
            string name = e;
            BindTap(chip, () => { studioEase = name; ApplyStudioEase(name); Rebuild(); });
            chips.Add(chip);
        }
        sheet.Add(chips);
        var apply = new Border
        {
            HeightRequest = android ? 48 : 50,
            BackgroundColor = ThemeService.C(tok.Gold),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = android ? 20 : 25 },
            Content = Lbl("Apply to 3 keyframes", android ? 14 : 17, 600, tok.OnGold),
        };
        BindTap(apply, () => { studioSheet = "Layers"; Rebuild(); });
        sheet.Add(apply);
        return sheet;
    }

    sealed class StudioCurveDrawable : IDrawable
    {
        readonly VEffectsPalette pal;
        readonly string ease;
        public StudioCurveDrawable(VEffectsPalette pal, string ease) { this.pal = pal; this.ease = ease; }
        public void Draw(ICanvas canvas, RectF dirty)
        {
            canvas.StrokeColor = ThemeService.C(pal.Border);
            canvas.StrokeSize = 1;
            for (int i = 0; i <= 4; i++)
            {
                float y = dirty.Height * i / 4f;
                canvas.DrawLine(0, y, dirty.Width, y);
            }
            var path = new PathF();
            var curve = VEffectEase.CurveOf(ease);
            for (int i = 0; i <= 32; i++)
            {
                double u = i / 32.0;
                double y = VEffectEase.ApplyEase(u, new VEffectEaseSpec { Preset = ease, In = curve });
                float px = (float)(dirty.Width * (0.08 + 0.84 * u));
                float py = (float)(dirty.Height * (0.86 - 0.7 * y));
                if (i == 0) path.MoveTo(px, py); else path.LineTo(px, py);
            }
            canvas.StrokeColor = ThemeService.C(pal.Gold);
            canvas.StrokeSize = 3;
            canvas.DrawPath(path);
        }
    }

    void ApplyStudioEase(string name)
    {
        if (studioDoc == null) return;
        var layer = studioDoc.Layers.FirstOrDefault(l => l.Type == "text") ?? studioDoc.Layers[0];
        foreach (var key in layer.Transform.Position.Keys.Skip(1))
            key.Ease = new VEffectEaseSpec { Preset = name, In = VEffectEase.CurveOf(name) };
        Vm.Project.VEffectJson = VEffectIo.Write(studioDoc);
    }
}
