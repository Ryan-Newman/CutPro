using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CutPro;
using SkiaSharp;

namespace CutPro.Desktop;

/// <summary>Direction B · V-Effects Studio. Layout, hex, type and shortcuts follow the approved mockups.</summary>
public sealed class StudioModeWindow : Window
{
    readonly bool mac;
    readonly bool light;
    readonly bool screenshot;
    readonly VEffectsPalette pal;
    readonly VEffectDoc doc;
    readonly Dictionary<string, string> sources;
    readonly VEffectCompositor compositor;
    int selected = 0;
    double time = 1.0;
    string ease = "Back";
    string tool = "Select";
    Image? viewer;

    public StudioModeWindow(bool mac, bool light, bool screenshot, string? mediaPath)
    {
        this.mac = mac;
        this.light = light;
        this.screenshot = screenshot;
        pal = VEffectsTokens.Palette(light);
        Width = VEffectsTokens.DeskWidth;
        Height = mac ? VEffectsTokens.DeskMacHeight : VEffectsTokens.DeskWinHeight;
        Title = "GRACE title — V-Effects Studio — V-Edit";
        Background = Brush(pal.Bg);
        FontFamily = new FontFamily(mac ? DesktopTokens.MacUiFont : DesktopTokens.WinUiFont);
        FontSize = VEffectsTokens.FontBody;
        doc = VEffectIo.GraceTitle();
        string clip = mediaPath ?? FfmpegFrameSource.FindTestClip() ?? "";
        sources = new Dictionary<string, string> { ["clip"] = clip };
        compositor = new VEffectCompositor(new FfmpegFrameSource(), sources);
        KeyDown += OnKey;
        Content = Build();
    }

    public static int Capture(string dir)
    {
        Directory.CreateDirectory(dir);
        if (Application.Current == null)
            Program.BuildHeadlessApp().SetupWithoutStarting();
        int n = 0;
        foreach (var mac in new[] { false, true })
        foreach (var light in new[] { false, true })
        {
            var win = new StudioModeWindow(mac, light, screenshot: true, FfmpegFrameSource.FindTestClip());
            win.Show();
            var bmp = win.CaptureRenderedFrame();
            if (bmp == null) return 1;
            string name = $"{(mac ? "mac" : "win")}-studio-{(light ? "light" : "dark")}.png";
            bmp.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
            win.Close();
            n++;
        }
        Console.WriteLine($"wrote {n} studio shots to {dir}");
        return n == 4 ? 0 : 1;
    }

    Control Build()
    {
        var root = new DockPanel { Background = Brush(pal.Bg) };
        var chrome = BuildChrome();
        DockPanel.SetDock(chrome, Dock.Top);
        root.Children.Add(chrome);
        var bar = BuildBar();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        var body = new DockPanel { Margin = new Thickness(VEffectsTokens.BodyPad), Background = Brush(pal.Bg) };
        var bottom = BuildBottom();
        bottom.Height = VEffectsTokens.BottomHeight;
        bottom.Margin = new Thickness(0, VEffectsTokens.Gap, 0, 0);
        DockPanel.SetDock(bottom, Dock.Bottom);
        body.Children.Add(bottom);
        body.Children.Add(BuildMain());
        root.Children.Add(body);
        return root;
    }

    Control BuildChrome()
    {
        if (mac)
        {
            var wrap = new StackPanel();
            var menu = new DockPanel { Height = VEffectsTokens.TitleMac, Background = Brush(pal.Chrome) };
            var menus = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Margin = new Thickness(14, 0), VerticalAlignment = VerticalAlignment.Center };
            menus.Children.Add(T("V-Edit", 13, pal.Text, FontWeight.Bold));
            foreach (var m in new[] { "File", "Edit", "Layer", "Animation", "View", "Window", "Help" })
                menus.Children.Add(T(m, 13, pal.Text));
            menu.Children.Add(menus);
            wrap.Children.Add(menu);
            return wrap;
        }
        var win = new DockPanel { Height = VEffectsTokens.TitleWin, Background = Brush(pal.Chrome) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = Brush(pal.Gold),
            Child = T("V", 11, pal.OnGold, FontWeight.ExtraBold),
        });
        brand.Children.Add(T(Title ?? "", 12, pal.Text));
        var menusW = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var m in new[] { "File", "Edit", "Layer", "Animation", "View", "Window", "Help" })
            menusW.Children.Add(new Border { Padding = new Thickness(8, 3), Child = T(m, 12, pal.Text) });
        var caps = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in new[] { "─", "□", "✕" })
            caps.Children.Add(new Border { Width = 46, Height = 32, Child = T(g, 10, pal.Text) });
        DockPanel.SetDock(brand, Dock.Left);
        DockPanel.SetDock(caps, Dock.Right);
        win.Children.Add(brand);
        win.Children.Add(caps);
        win.Children.Add(menusW);
        return win;
    }

    Control BuildBar()
    {
        var row = new DockPanel
        {
            Height = mac ? VEffectsTokens.ToolbarMac : VEffectsTokens.ToolbarWin,
            Background = Brush(pal.Surface),
            LastChildFill = true,
        };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
        if (mac)
        {
            foreach (var c in new[] { "#FF5F57", "#FEBC2E", "#28C840" })
                left.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = Brush(c) });
        }
        left.Children.Add(Btn("Guided Script", false, Close));
        left.Children.Add(T("V-Effects Studio", VEffectsTokens.FontTitle, pal.GoldText, FontWeight.ExtraBold));
        left.Children.Add(new Border
        {
            BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3), Child = T("GRACE title · 1080×1920 · 30 fps · 3.0 s", 12, pal.Text2),
        });
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(T("↶", 16, pal.Text2));
        right.Children.Add(T("↷", 16, pal.Text2));
        right.Children.Add(Btn("Save as preset", true, SavePreset));
        right.Children.Add(Kbd(mac ? "⇧⌘S" : "Ctrl+Shift+S"));
        right.Children.Add(Btn("Done", false, Close));
        right.Children.Add(Kbd(mac ? "⌘E" : "Ctrl+E"));
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        row.Children.Add(left);
        return new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    Control BuildMain()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{VEffectsTokens.LayersWidth},*,{VEffectsTokens.InspectorWidth}") };
        var layers = Pane("Layers", BuildLayers(), plus: true);
        layers.Margin = new Thickness(0, 0, VEffectsTokens.Gap, 0);
        Grid.SetColumn(layers, 0);
        var canvas = BuildCanvas();
        canvas.Margin = new Thickness(0, 0, VEffectsTokens.Gap, 0);
        Grid.SetColumn(canvas, 1);
        var inspector = Pane("Inspector · GRACE", BuildInspector());
        Grid.SetColumn(inspector, 2);
        grid.Children.Add(layers);
        grid.Children.Add(canvas);
        grid.Children.Add(inspector);
        return grid;
    }

    Control BuildLayers()
    {
        var col = new StackPanel();
        for (int i = 0; i < doc.Layers.Count; i++)
        {
            int k = i;
            var layer = doc.Layers[i];
            var row = new DockPanel
            {
                Height = VEffectsTokens.LayerRow,
                Background = i == selected ? Brush(pal.Sel) : Brushes.Transparent,
            };
            var accent = new Border { Width = 3, Background = i == selected ? Brush(pal.Gold) : Brushes.Transparent };
            DockPanel.SetDock(accent, Dock.Left);
            var swatch = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(6),
                Background = Brush(VEffectsTokens.TrackColor(layer.Type)),
                Margin = new Thickness(10, 0),
                Child = T(layer.Type == "text" ? "T" : layer.Type == "shape" ? "S" : "V", 11, "#FFFFFF", FontWeight.Bold),
            };
            DockPanel.SetDock(swatch, Dock.Left);
            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(T(layer.Name, 13, pal.Text, FontWeight.SemiBold));
            meta.Children.Add(T(layer.Type + (layer.Transform.Position.Animated ? " · keyframes" : ""), 11, pal.Text2));
            var blend = T(Cap(layer.Blend), 11, pal.Text2);
            blend.VerticalAlignment = VerticalAlignment.Center;
            blend.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(blend, Dock.Right);
            row.Children.Add(accent);
            row.Children.Add(swatch);
            row.Children.Add(blend);
            row.Children.Add(meta);
            row.PointerPressed += (_, _) => { selected = k; Refresh(); };
            col.Children.Add(new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        }
        var add = new StackPanel { Margin = new Thickness(10), Spacing = 6 };
        add.Children.Add(T("ADD LAYER", 11, pal.Text2, FontWeight.SemiBold));
        var chips = new WrapPanel();
        foreach (var t in new[] { "Text", "Shape", "Image", "Adjustment" })
        {
            var chip = new Border
            {
                BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 6, 6), Child = T(t, 12, pal.Text),
            };
            string kind = t.ToLowerInvariant();
            chip.PointerPressed += (_, _) => AddLayer(kind);
            chips.Children.Add(chip);
        }
        add.Children.Add(chips);
        col.Children.Add(add);
        return col;
    }

    Control BuildCanvas()
    {
        var pane = new Border
        {
            Background = Brush(pal.Chrome),
            BorderBrush = Brush(pal.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(VEffectsTokens.PaneRadius),
        };
        var row = new DockPanel();
        var tools = new StackPanel { Width = VEffectsTokens.ToolRail, Spacing = 4, Margin = new Thickness(6, 10) };
        foreach (var t in new[] { "Select", "Mask pen", "Text", "Shape", "Cutout", "Track" })
        {
            bool on = t == tool;
            bool phase2 = t is "Cutout" or "Track";
            var hit = new Border
            {
                Width = VEffectsTokens.ToolHit, Height = VEffectsTokens.ToolHit, CornerRadius = new CornerRadius(8),
                Background = on ? Brush(pal.Gold) : Brushes.Transparent,
                Child = T(t[..1], 13, on ? pal.OnGold : phase2 ? pal.Text2 : pal.Text, FontWeight.Bold),
            };
            string name = t;
            hit.PointerPressed += (_, _) =>
            {
                if (phase2) return;
                tool = name;
                Refresh();
            };
            ToolTip.SetTip(hit, phase2 ? t + " · Phase 2" : t);
            tools.Children.Add(hit);
        }
        DockPanel.SetDock(tools, Dock.Left);
        var stage = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8 };
        viewer = new Image { Height = 450, Stretch = Stretch.Uniform };
        PaintViewer();
        stage.Children.Add(viewer);
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        meta.Children.Add(T("Fit", 12, pal.Text2));
        meta.Children.Add(T("Safe zones on", 12, pal.Text2));
        meta.Children.Add(T("Motion path on", 12, pal.Text2));
        meta.Children.Add(T(Timecode(time), 12, pal.Text));
        stage.Children.Add(meta);
        row.Children.Add(tools);
        row.Children.Add(stage);
        pane.Child = row;
        return pane;
    }

    Control BuildInspector()
    {
        var layer = doc.Layers[Math.Clamp(selected, 0, doc.Layers.Count - 1)];
        var col = new StackPanel();
        col.Children.Add(Pad(T("TRANSFORM", 12, pal.Text2, FontWeight.Bold)));
        AddProp(col, "Position", FormatVec(layer.Transform.Position), layer.Transform.Position.Animated, true);
        AddProp(col, "Scale", VEffectEval.Num(layer.Transform.Scale, time, 100).ToString("0") + "%", layer.Transform.Scale.Animated, false);
        AddProp(col, "Rotation", VEffectEval.Num(layer.Transform.Rotation, time).ToString("0") + "°", layer.Transform.Rotation.Animated, false);
        AddProp(col, "Opacity", (VEffectEval.Num(layer.Transform.Opacity, time, 1) * 100).ToString("0") + "%", layer.Transform.Opacity.Animated, false);
        AddProp(col, "Anchor", "Center", false, false);
        col.Children.Add(Pad(T("BLEND AND MATTE", 12, pal.Text2, FontWeight.Bold)));
        col.Children.Add(InfoRow("Blend mode", Cap(layer.Blend)));
        col.Children.Add(InfoRow("Track matte", layer.TrackMatte?.Layer ?? "None"));
        col.Children.Add(InfoRow("Motion blur", layer.MotionBlur ? "On · 180°" : "Off"));
        col.Children.Add(Pad(T("MASKS", 12, pal.Text2, FontWeight.Bold)));
        if (layer.Masks.Count == 0) col.Children.Add(InfoRow("Mask", "None"));
        foreach (var m in layer.Masks)
            col.Children.Add(InfoRow(m.Id + " · " + Cap(m.Type), "Feather " + VEffectEval.Num(m.Feather, time).ToString("0") + " px"));
        return col;
    }

    Control BuildBottom()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"*,{VEffectsTokens.GraphWidth}") };
        var dope = Pane(null, BuildDope());
        dope.Margin = new Thickness(0, 0, VEffectsTokens.Gap, 0);
        var graph = Pane(null, BuildGraph());
        Grid.SetColumn(graph, 1);
        grid.Children.Add(dope);
        grid.Children.Add(graph);
        return grid;
    }

    Control BuildDope()
    {
        var col = new DockPanel();
        var head = new DockPanel { Height = VEffectsTokens.DopeHeader, Margin = new Thickness(12, 0) };
        var title = T("Dope sheet", 13, pal.Text, FontWeight.Bold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        keys.Children.Add(T("Keyframe", 12, pal.Text2));
        keys.Children.Add(Kbd(mac ? "⌥K" : "Alt+K"));
        DockPanel.SetDock(keys, Dock.Right);
        head.Children.Add(keys);
        head.Children.Add(title);
        var dopeHead = new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
        DockPanel.SetDock(dopeHead, Dock.Top);
        col.Children.Add(dopeHead);
        var lanes = new StackPanel { Margin = new Thickness(12, 0) };
        foreach (var layer in doc.Layers)
            lanes.Children.Add(Lane(layer.Name, VEffectsTokens.TrackColor(layer.Type), layer.Transform.Position.Keys.Select(k => k.T / doc.Canvas.Duration).ToArray(), layer == doc.Layers[selected]));
        col.Children.Add(lanes);
        return col;
    }

    Control BuildGraph()
    {
        var col = new DockPanel();
        var head = new DockPanel { Height = VEffectsTokens.DopeHeader, Margin = new Thickness(12, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(T("Graph", 13, pal.Text, FontWeight.Bold));
        left.Children.Add(Seg("Value", true));
        left.Children.Add(Seg("Speed", false));
        DockPanel.SetDock(left, Dock.Left);
        var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in VEffectsTokens.EaseNames)
        {
            bool on = e == ease;
            var chip = new Border
            {
                Height = VEffectsTokens.ChipHeight, CornerRadius = new CornerRadius(VEffectsTokens.ChipRadius),
                Padding = new Thickness(10, 0), Background = on ? Brush(pal.Gold) : Brush(pal.Raised),
                BorderBrush = Brush(on ? pal.Gold : pal.Border), BorderThickness = new Thickness(1),
                Child = T(e, 11, on ? pal.OnGold : pal.Text, on ? FontWeight.Bold : FontWeight.Medium),
            };
            string name = e;
            chip.PointerPressed += (_, _) => { ease = name; ApplyEase(name); Refresh(); };
            chips.Children.Add(chip);
        }
        DockPanel.SetDock(chips, Dock.Right);
        head.Children.Add(chips);
        head.Children.Add(left);
        var graphHead = new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
        DockPanel.SetDock(graphHead, Dock.Top);
        col.Children.Add(graphHead);
        col.Children.Add(new GraphView(pal, ease) { Margin = new Thickness(10), MinHeight = 180 });
        return col;
    }

    void PaintViewer()
    {
        if (viewer == null) return;
        try
        {
            using var bmp = compositor.Render(doc, time, 270, 480);
            viewer.Source = ToAvalonia(bmp);
        }
        catch
        {
            viewer.Source = null;
        }
    }

    void Refresh()
    {
        Content = Build();
    }

    void AddLayer(string kind)
    {
        if (doc.Layers.Count >= 64) return;
        doc.Layers.Insert(0, new VEffectLayer
        {
            Id = kind + doc.Layers.Count,
            Type = kind,
            Name = Cap(kind),
            Text = kind == "text" ? "Title" : null,
            Fill = "#FFD25A",
            Transform = new VEffectTransform { Position = VEffectProp.Vec(540, 960) },
        });
        selected = 0;
        Refresh();
    }

    void ApplyEase(string name)
    {
        var layer = doc.Layers[Math.Clamp(selected, 0, doc.Layers.Count - 1)];
        foreach (var key in layer.Transform.Position.Keys.Skip(1))
            key.Ease = new VEffectEaseSpec { Preset = name, In = VEffectEase.CurveOf(name) };
    }

    void SavePreset()
    {
        VEffectPresets.Save(doc, doc.Name);
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        bool cmd = mac ? e.KeyModifiers.HasFlag(KeyModifiers.Meta) : e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (cmd && e.Key == Key.E) { Close(); e.Handled = true; }
        if (cmd && e.KeyModifiers.HasFlag(KeyModifiers.Shift) && e.Key == Key.S) { SavePreset(); e.Handled = true; }
        if (e.Key == Key.K && e.KeyModifiers.HasFlag(mac ? KeyModifiers.Alt : KeyModifiers.Alt))
        {
            var layer = doc.Layers[Math.Clamp(selected, 0, doc.Layers.Count - 1)];
            var (x, y) = VEffectEval.Vec(layer.Transform.Position, time);
            layer.Transform.Position.Keys.Add(new VEffectKey { T = time, V = [x, y] });
            layer.Transform.Position.Keys.Sort((a, b) => a.T.CompareTo(b.T));
            Refresh();
            e.Handled = true;
        }
        if (e.Key == Key.V) { tool = "Select"; Refresh(); }
        if (e.Key == Key.P) { tool = "Mask pen"; Refresh(); }
        if (e.Key == Key.T) { tool = "Text"; Refresh(); }
        if (e.Key == Key.U) { tool = "Shape"; Refresh(); }
    }

    Border Pane(string? title, Control body, bool plus = false)
    {
        var col = new DockPanel();
        if (title != null)
        {
            var head = new DockPanel { Height = VEffectsTokens.PaneHeader, Margin = new Thickness(12, 0) };
            var label = T(title.ToUpperInvariant(), 12, pal.Text2, FontWeight.Bold);
            label.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(label);
            if (plus)
            {
                var p = T("+", 16, pal.GoldText);
                p.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(p, Dock.Right);
                head.Children.Add(p);
            }
            var headBar = new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
            DockPanel.SetDock(headBar, Dock.Top);
            col.Children.Add(headBar);
        }
        col.Children.Add(body);
        return new Border
        {
            Background = Brush(pal.Surface),
            BorderBrush = Brush(pal.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(VEffectsTokens.PaneRadius),
            Child = col,
        };
    }

    Control Lane(string name, string color, double[] keys, bool sel)
    {
        var row = new DockPanel { Height = 30 };
        var label = T(name, 12, sel ? pal.Text : pal.Text2);
        label.Width = 170;
        label.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(label, Dock.Left);
        var track = new Grid { Height = 30 };
        track.Children.Add(new Border
        {
            Height = 22, Margin = new Thickness(0, 4), CornerRadius = new CornerRadius(5), Background = Brush(color),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        });
        foreach (var k in keys)
        {
            track.Children.Add(new Border
            {
                Width = 9, Height = 9, Background = Brush(sel ? pal.Gold : "#FFFFFF"),
                BorderBrush = Brush(VEffectsTokens.HandleInk), BorderThickness = new Thickness(1.5),
                RenderTransform = new RotateTransform(45),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Math.Max(0, k * 360), 0, 0, 0),
            });
        }
        row.Children.Add(label);
        row.Children.Add(track);
        return new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    void AddProp(StackPanel col, string name, string value, bool keyed, bool sel)
    {
        var row = new DockPanel { Height = VEffectsTokens.PropRow, Background = sel ? Brush(pal.Sel) : Brushes.Transparent, Margin = new Thickness(12, 0) };
        var d = T("◆", 13, keyed ? pal.GoldText : pal.Text2);
        d.VerticalAlignment = VerticalAlignment.Center;
        d.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(d, Dock.Left);
        var n = T(name, 13, pal.Text);
        n.VerticalAlignment = VerticalAlignment.Center;
        var v = T(value, 13, pal.GoldText);
        v.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(v, Dock.Right);
        row.Children.Add(d);
        row.Children.Add(v);
        row.Children.Add(n);
        col.Children.Add(new Border { BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
    }

    Control InfoRow(string name, string value)
    {
        var row = new DockPanel { Height = 30, Margin = new Thickness(12, 0) };
        var n = T(name, 13, pal.Text);
        n.VerticalAlignment = VerticalAlignment.Center;
        var v = new Border
        {
            BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 3), Child = T(value, 13, pal.Text), VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(v, Dock.Right);
        row.Children.Add(v);
        row.Children.Add(n);
        return row;
    }

    Button Btn(string label, bool primary, Action click)
    {
        var b = new Button
        {
            Content = label,
            Height = VEffectsTokens.BtnHeight,
            Padding = new Thickness(12, 0),
            CornerRadius = new CornerRadius(VEffectsTokens.BtnRadius),
            Background = primary ? Brush(pal.Gold) : Brush(pal.Raised),
            Foreground = primary ? Brush(pal.OnGold) : Brush(pal.Text),
            BorderBrush = primary ? Brush(pal.Gold) : Brush(pal.Border),
            BorderThickness = new Thickness(1),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
        };
        b.Click += (_, _) => click();
        return b;
    }

    Control Kbd(string text) => new Border
    {
        BorderBrush = Brush(pal.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
        Padding = new Thickness(5, 0), Child = T(text, 11, pal.Text2, font: new FontFamily(mac ? DesktopTokens.MacMonoFont : DesktopTokens.WinMonoFont)),
    };

    Control Seg(string text, bool on) => new Border
    {
        Padding = new Thickness(10, 3),
        Background = on ? Brush(pal.Gold) : Brushes.Transparent,
        Child = T(text, 12, on ? pal.OnGold : pal.Text, FontWeight.SemiBold),
    };

    TextBlock T(string text, double size, string color, FontWeight? weight = null, FontFamily? font = null) => new()
    {
        Text = text, FontSize = size, Foreground = Brush(color), FontWeight = weight ?? FontWeight.Normal,
        FontFamily = font ?? FontFamily, VerticalAlignment = VerticalAlignment.Center,
    };

    static Control Pad(Control c) { c.Margin = new Thickness(12, 8, 12, 4); return c; }
    static IBrush Brush(string hex) => SolidColorBrush.Parse(hex);
    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];
    static string Timecode(double t) => $"0:{(int)t:00}.{((int)((t % 1) * 10)):0}";
    string FormatVec(VEffectProp p)
    {
        var (x, y) = VEffectEval.Vec(p, time);
        return $"{x:0}, {y:0}";
    }

    static WriteableBitmap ToAvalonia(SKBitmap bmp)
    {
        var wb = new WriteableBitmap(new PixelSize(bmp.Width, bmp.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = wb.Lock();
        var src = VEffectPixels.Bgra(bmp);
        System.Runtime.InteropServices.Marshal.Copy(src, 0, fb.Address, src.Length);
        return wb;
    }
}

sealed class GraphView : Control
{
    readonly VEffectsPalette pal;
    readonly string ease;
    public GraphView(VEffectsPalette pal, string ease) { this.pal = pal; this.ease = ease; }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        var border = new Pen(SolidColorBrush.Parse(pal.Border), 1);
        for (int i = 0; i <= 8; i++)
            context.DrawLine(border, new Point(i * w / 8, 0), new Point(i * w / 8, h));
        for (int i = 0; i <= 4; i++)
            context.DrawLine(border, new Point(0, i * h / 4), new Point(w, i * h / 4));
        var curve = VEffectEase.CurveOf(ease);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0.1 * w, 0.82 * h), false);
            for (int i = 1; i <= 32; i++)
            {
                double u = i / 32.0;
                double y = VEffectEase.ApplyEase(u, new VEffectEaseSpec { Preset = ease, In = curve });
                ctx.LineTo(new Point((0.1 + 0.46 * u) * w, (0.82 - 0.54 * y) * h));
            }
            ctx.LineTo(new Point(0.94 * w, 0.28 * h));
            ctx.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(SolidColorBrush.Parse(pal.Gold), 2.4), geo);
        var play = new Pen(SolidColorBrush.Parse(pal.Gold), 1.5);
        context.DrawLine(play, new Point(0.38 * w, 0), new Point(0.38 * w, h));
    }
}
