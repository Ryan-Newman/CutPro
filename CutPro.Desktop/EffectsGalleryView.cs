using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Direction B Card Gallery. Rail, 640 px library, 166x93 cards, and the preview/parameter panel.</summary>
public sealed class EffectsGalleryView : UserControl
{
    public const string DragPrefix = "vedit-effect:";

    readonly bool light;
    readonly string? clipPath;
    readonly HashSet<string> favs;
    readonly List<string> recents;
    readonly Dictionary<string, WriteableBitmap> posters = new(StringComparer.Ordinal);
    readonly SemaphoreSlim renderGate = new(2);
    readonly WrapPanel cards = new();
    readonly StackPanel inspector = new() { Spacing = 8 };
    readonly Image viewer = new() { Stretch = Stretch.Uniform };
    readonly TextBlock viewerLabel = new();
    readonly TextBlock status = new();
    readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    string cat = "transition";
    string sub = "All";
    string query = "";
    string? hoverId;
    double hoverT;
    EffectDef? focus;
    int previewGen;

    public event Action<EffectDef>? Applied;

    public EffectsGalleryView(bool light, string? clipPath)
    {
        this.light = light;
        this.clipPath = clipPath;
        favs = EffectsFavorites.LoadFavs();
        recents = EffectsFavorites.LoadRecents();
        hoverTimer.Tick += (_, _) => AdvanceHover();
        Build();
    }

    public int CardCount => cards.Children.Count;
    public string StatusText => status.Text ?? "";
    public EffectDef? FocusedItem => focus;
    public string RailLabels { get; private set; } = "";

    public void SelectFirst()
    {
        focus = Visible().FirstOrDefault();
        Rebuild();
    }

    public void ShowHover(string id)
    {
        hoverId = id;
        hoverT = 0.55;
        Rebuild();
        RenderHoverFrame(sync: true);
    }

    public void ShowCategory(string id)
    {
        cat = id;
        sub = "All";
        focus = null;
        Build();
    }

    public void FilterSub(string name)
    {
        sub = name;
        focus = null;
        Build();
    }

    public void SeedRecents(params string[] ids)
    {
        recents.Clear();
        foreach (var id in ids)
            if (EffectLibrary.Find(id) != null) recents.Add(id);
        Build();
    }

    public void WarmVisible(int count)
    {
        if (clipPath == null) return;
        foreach (var it in Visible().Take(count))
        {
            var bgra = EffectPreview.Bgra(it, clipPath, EffectPreview.SampleTime(it), 332, 186);
            if (bgra != null && Lit(bgra)) posters[it.Id] = BitmapOf(bgra, 332, 186);
        }
        Rebuild();
        RefreshViewer();
    }

    void Build()
    {
        Detach(cards);
        Detach(inspector);
        if (viewer.Parent is Viewbox box) box.Child = null;
        Detach(viewer);
        Detach(viewerLabel);
        Detach(status);
        var p = EffectsTokens.Palette(light);
        Background = Brush(p.Bg);
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("640,14,*"), Margin = new Thickness(16) };
        var lib = LibraryPane(p);
        root.Children.Add(lib);
        var right = RightPane(p);
        Grid.SetColumn(right, 2);
        root.Children.Add(right);
        Content = root;
        SelectFirst();
    }

    Control LibraryPane(EffectsPalette p)
    {
        var rail = Rail(p);
        var body = LibraryBody(p);
        var row = new DockPanel();
        DockPanel.SetDock(rail, Dock.Left);
        row.Children.Add(rail);
        row.Children.Add(body);
        return new Border
        {
            Width = EffectsTokens.LibraryWidth,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.PanelRadius),
            ClipToBounds = true,
            Child = row,
        };
    }

    Control Rail(EffectsPalette p)
    {
        var col = new StackPanel { Width = EffectsTokens.RailWidth, Margin = new Thickness(0, 8, 0, 0) };
        var labels = new List<string>();
        void Add(string id, string label, string icon)
        {
            labels.Add(label);
            bool on = cat == id;
            var stack = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(Icon(icon, on ? p.GoldText : p.Text2));
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                FontWeight = on ? FontWeight.Bold : FontWeight.Medium,
                Foreground = Brush(on ? p.GoldText : p.Text2),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
            });
            var btn = new Button
            {
                Content = stack,
                Margin = new Thickness(6, 0, 6, 2),
                Padding = new Thickness(0, 8),
                MinHeight = 44,
                Background = on ? Brush(light ? "#28D4A62A" : "#24F2C94C") : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(10),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            string pick = id;
            btn.Click += (_, _) => { cat = pick; sub = "All"; focus = null; Build(); };
            col.Children.Add(btn);
        }
        Add("transition", "Transitions", "bolt");
        Add("title", "Titles", "text");
        Add("sfx", "Sounds", "speaker");
        Add("effect", "Looks", "sliders");
        Add("overlay", "Overlays", "layers");
        Add("packs", "Packs", "grid");
        Add("fav", "Favorites", "star");
        RailLabels = string.Join("|", labels);
        return new Border { BorderBrush = Brush(p.Border), BorderThickness = new Thickness(0, 0, 1, 0), Child = col };
    }

    Control LibraryBody(EffectsPalette p)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text = CategoryLabel(), FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brush(p.Text), VerticalAlignment = VerticalAlignment.Center });
        title.Children.Add(status);
        status.FontSize = 12;
        status.Foreground = Brush(p.Text2);
        status.Margin = new Thickness(8, 0, 0, 0);
        status.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(title, Dock.Left);
        head.Children.Add(title);
        var searchBox = new TextBox
        {
            PlaceholderText = "Search " + CategoryShort().ToLowerInvariant(),
            Background = Brushes.Transparent,
            Foreground = Brush(p.Text),
            BorderThickness = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0),
        };
        searchBox.TextChanged += (_, _) => { query = searchBox.Text ?? ""; Rebuild(); };
        var search = new Border
        {
            Width = 200,
            Height = EffectsTokens.SearchHeight,
            Background = Brush(p.Raised),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.ControlRadius),
            Padding = new Thickness(8, 0),
            Child = searchBox,
        };
        DockPanel.SetDock(search, Dock.Right);
        head.Children.Add(search);

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), Width = 546 };
        chips.Children.Add(Chip(p, "All", sub == "All", () => { sub = "All"; focus = null; Build(); }));
        foreach (var s in Subs())
        {
            string pick = s;
            chips.Children.Add(Chip(p, s, sub == s, () => { sub = pick; focus = null; Build(); }));
        }

        var rec = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 8), IsVisible = true };
        rec.Children.Add(new TextBlock { Text = "RECENTLY USED", FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brush(p.Text2) });
        var recRow = new WrapPanel();
        foreach (var id in recents.Take(4))
        {
            if (EffectLibrary.Find(id) is not { } it) continue;
            recRow.Children.Add(new Border
            {
                Background = Brush(p.Raised),
                BorderBrush = Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4, 4, 8, 4),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock { Text = it.Name, FontSize = 11, Foreground = Brush(p.Text), MaxWidth = 90, TextTrimming = TextTrimming.CharacterEllipsis },
            });
        }
        rec.Children.Add(recRow);

        var scroll = new ScrollViewer { Content = cards, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var dock = new DockPanel { Margin = new Thickness(EffectsTokens.PanePad) };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(chips, Dock.Top);
        DockPanel.SetDock(rec, Dock.Top);
        dock.Children.Add(head);
        dock.Children.Add(chips);
        dock.Children.Add(rec);
        dock.Children.Add(scroll);
        return dock;
    }

    Control RightPane(EffectsPalette p)
    {
        viewerLabel.FontSize = 11;
        viewerLabel.Foreground = Brush("#F4EEDF");
        viewerLabel.Margin = new Thickness(12, 10, 0, 0);
        var stage = new Grid { Background = Brushes.Black, MinHeight = 220 };
        stage.Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform,
            Margin = new Thickness(12),
            Child = viewer,
        });
        stage.Children.Add(viewerLabel);
        var panel = new DockPanel();
        var insp = new Border
        {
            Width = EffectsTokens.InspectorWidth,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.PanelRadius),
            Padding = new Thickness(14),
            Child = new ScrollViewer { Content = inspector },
        };
        DockPanel.SetDock(insp, Dock.Right);
        panel.Children.Add(insp);
        panel.Children.Add(new Border
        {
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.PanelRadius),
            Margin = new Thickness(0, 0, 14, 0),
            ClipToBounds = true,
            Child = stage,
        });
        return panel;
    }

    IEnumerable<EffectDef> Visible()
    {
        IEnumerable<EffectDef> items = EffectLibrary.All;
        if (cat == "fav") items = items.Where(i => favs.Contains(i.Id));
        else if (cat == "packs") items = items.Where(i => sub == "All" || EffectLibrary.AllPacks.Any(pk => pk.Name == sub && pk.Id == i.PackId));
        else if (cat == "title") items = items.Where(i => i.Category is "title" or "text-animation" or "caption-style");
        else if (cat == "effect") items = items.Where(i => i.Category is "effect" or "color-look");
        else if (cat == "overlay") items = items.Where(i => i.Category is "overlay" or "sticker");
        else if (cat == "sfx") items = items.Where(i => i.Category == "sfx");
        else items = items.Where(i => i.Category == "transition");
        if (sub != "All" && cat is not "packs" and not "fav") items = items.Where(i => i.Sub == sub);
        return EffectSearch.Filter(items, query);
    }

    string[] Subs()
    {
        if (cat == "packs") return EffectLibrary.AllPacks.Select(p => p.Name).ToArray();
        if (cat is "fav" or "sfx") return [];
        IEnumerable<EffectDef> items = EffectLibrary.All;
        if (cat == "title") items = items.Where(i => i.Category is "title" or "text-animation" or "caption-style");
        else if (cat == "effect") items = items.Where(i => i.Category is "effect" or "color-look");
        else if (cat == "overlay") items = items.Where(i => i.Category is "overlay" or "sticker");
        else items = items.Where(i => i.Category == "transition");
        return items.Select(i => i.Sub).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();
    }

    string CategoryLabel() => cat switch
    {
        "title" => "Titles and lower thirds",
        "sfx" => "Sound effects",
        "effect" => "Effects and looks",
        "overlay" => "Overlays",
        "packs" => "Packs",
        "fav" => "Favorites",
        _ => "Transitions",
    };

    string CategoryShort() => cat switch
    {
        "title" => "Titles",
        "sfx" => "Sounds",
        "effect" => "Looks",
        "overlay" => "Overlays",
        "packs" => "Packs",
        "fav" => "Favorites",
        _ => "Transitions",
    };

    void Rebuild()
    {
        var p = EffectsTokens.Palette(light);
        cards.Children.Clear();
        var items = Visible().ToList();
        if (focus == null || items.All(i => i.Id != focus.Id)) focus = items.FirstOrDefault();
        if (cat == "packs" && sub == "All")
        {
            foreach (var pack in EffectLibrary.AllPacks)
            {
                cards.Children.Add(PackHeader(pack, p));
                foreach (var it in items.Where(i => i.PackId == pack.Id).Take(3))
                    cards.Children.Add(Card(it, p));
            }
        }
        else foreach (var it in items) cards.Children.Add(Card(it, p));
        status.Text = items.Count.ToString();
        DrawInspector(p);
        RefreshViewer();
        QueuePreviews();
    }

    Control PackHeader(EffectPackManifest pack, EffectsPalette p)
    {
        return new Border
        {
            Width = 546,
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(12),
            Background = Brush(p.Raised),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = pack.Name, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brush(p.Text) },
                    new TextBlock { Text = pack.Items + " items · Installed · Free", FontSize = 11.5, Foreground = Brush(p.Text2) },
                },
            },
        };
    }

    Control Card(EffectDef it, EffectsPalette p)
    {
        var image = new Image { Stretch = Stretch.UniformToFill, Width = EffectsTokens.CardWidth, Height = EffectsTokens.CardHeight };
        if (posters.TryGetValue(it.Id, out var bmp)) image.Source = bmp;
        else if (clipPath != null)
        {
            var raw = EffectPreview.CardFrame(clipPath, 0.4, 332, 186);
            if (raw != null) image.Source = BitmapOf(raw, 332, 186);
        }
        bool selected = focus?.Id == it.Id;
        bool hover = hoverId == it.Id;
        var thumb = new Border
        {
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            ClipToBounds = true,
            Child = image,
        };
        var ring = new Border
        {
            Width = EffectsTokens.CardWidth,
            Height = EffectsTokens.CardHeight,
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            BorderBrush = Brush(selected || hover ? p.Ring : "#00000000"),
            BorderThickness = new Thickness(selected || hover ? 2 : 0),
            Padding = new Thickness(selected || hover ? 2 : 0),
            Child = thumb,
        };
        var name = new TextBlock { Text = it.Name, Foreground = Brush(p.Text), FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 7, 0, 0) };
        var meta = new TextBlock { Text = it.Inputs == 2 ? it.Sub + " · 2 clips" : it.Sub, Foreground = Brush(p.Text2), FontSize = 11 };
        var star = new Button
        {
            Content = favs.Contains(it.Id) ? "★" : "☆",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Brush(EffectsTokens.VGold),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 4, 2),
        };
        star.Click += (_, e) =>
        {
            e.Handled = true;
            if (!favs.Add(it.Id)) favs.Remove(it.Id);
            EffectsFavorites.Save(favs, recents);
            Rebuild();
        };
        var art = new Grid { Width = EffectsTokens.CardWidth, Height = EffectsTokens.CardHeight };
        art.Children.Add(ring);
        if (it.DurationDefault is double dur)
        {
            art.Children.Add(new Border
            {
                Background = Brush("#C70D0B08"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1),
                Margin = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = dur.ToString("0.0") + "s", FontSize = 9.5, FontWeight = FontWeight.SemiBold, Foreground = Brush("#FFF8E7") },
            });
        }
        art.Children.Add(star);
        var body = new StackPanel { Width = EffectsTokens.CardWidth, Children = { art, name, meta } };
        var card = new Border
        {
            Tag = it,
            Width = EffectsTokens.CardWidth,
            Margin = new Thickness(0, 0, EffectsTokens.CardGap, EffectsTokens.CardRowGap),
            Background = Brushes.Transparent,
            Child = body,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        card.PointerPressed += (_, _) => { focus = it; Rebuild(); };
        card.DoubleTapped += (_, _) => Apply(it);
        card.PointerEntered += (_, _) =>
        {
            hoverId = it.Id;
            hoverT = 0;
            hoverTimer.Start();
            ring.BorderBrush = Brush(p.Ring);
            ring.BorderThickness = new Thickness(2);
            ring.Padding = new Thickness(2);
        };
        card.PointerExited += (_, _) =>
        {
            if (hoverId == it.Id) hoverId = null;
            hoverTimer.Stop();
            if (focus?.Id != it.Id)
            {
                ring.BorderThickness = new Thickness(0);
                ring.Padding = new Thickness(0);
            }
        };
        card.PointerMoved += (_, e) =>
        {
            if (hoverId != it.Id || thumb.Bounds.Width < 8) return;
            hoverT = Math.Clamp(e.GetPosition(thumb).X / thumb.Bounds.Width, 0, 1);
            RefreshHoverFrame();
        };
        return card;
    }

    void AdvanceHover()
    {
        if (hoverId == null) { hoverTimer.Stop(); return; }
        hoverT += 0.06;
        if (hoverT > 1) hoverT = 0;
        RefreshHoverFrame();
    }

    void RefreshHoverFrame() => RenderHoverFrame(sync: false);

    void RenderHoverFrame(bool sync)
    {
        if (hoverId == null || clipPath == null || EffectLibrary.Find(hoverId) is not { } it) return;
        int gen = ++previewGen;
        double t = EffectPreview.PreviewTime(it, hoverT);
        void Apply(byte[] bgra)
        {
            if (gen != previewGen) return;
            var bmp = BitmapOf(bgra, 332, 186);
            foreach (var card in cards.Children.OfType<Border>())
            {
                if (card.Tag is EffectDef d && d.Id == it.Id && FindThumb(card) is Image img)
                    img.Source = bmp;
            }
            viewer.Source = bmp;
            viewerLabel.Text = "Preview: " + it.Name;
        }
        if (sync)
        {
            var bgra = EffectPreview.Bgra(it, clipPath, t, 332, 186);
            if (bgra != null && Lit(bgra)) Apply(bgra);
            return;
        }
        _ = Task.Run(async () =>
        {
            await renderGate.WaitAsync();
            try
            {
                var bgra = EffectPreview.Bgra(it, clipPath, t, 332, 186);
                if (bgra == null || !Lit(bgra) || gen != previewGen) return;
                Dispatcher.UIThread.Post(() => Apply(bgra));
            }
            finally { renderGate.Release(); }
        });
    }

    static void Detach(Control c)
    {
        switch (c.Parent)
        {
            case Panel panel: panel.Children.Remove(c); break;
            case Decorator deco: deco.Child = null; break;
            case ContentControl host: host.Content = null; break;
        }
    }

    static Image? FindThumb(Border card)
    {
        if (card.Child is not StackPanel body || body.Children.Count == 0) return null;
        if (body.Children[0] is Grid art)
        {
            foreach (var border in art.Children.OfType<Border>())
            {
                if (border.Child is Image direct) return direct;
                if (border.Child is Border { Child: Image nested }) return nested;
            }
            return null;
        }
        if (body.Children[0] is Border { Child: Image img }) return img;
        return null;
    }

    void QueuePreviews()
    {
        if (clipPath == null) return;
        string clip = clipPath;
        foreach (var card in cards.Children.OfType<Border>())
        {
            if (card.Tag is not EffectDef it || posters.ContainsKey(it.Id)) continue;
            if (FindThumb(card) is not Image image) continue;
            _ = Task.Run(async () =>
            {
                await renderGate.WaitAsync();
                try
                {
                    var bgra = EffectPreview.Bgra(it, clip, EffectPreview.SampleTime(it), 332, 186);
                    if (bgra == null || !Lit(bgra)) return;
                    var bmp = BitmapOf(bgra, 332, 186);
                    posters[it.Id] = bmp;
                    Dispatcher.UIThread.Post(() => image.Source = bmp);
                }
                finally { renderGate.Release(); }
            });
        }
    }

    void RefreshViewer()
    {
        if (focus == null || clipPath == null) return;
        if (posters.TryGetValue(focus.Id, out var bmp)) viewer.Source = bmp;
        else
        {
            var bgra = EffectPreview.Bgra(focus, clipPath, EffectPreview.SampleTime(focus), 640, 360);
            if (bgra != null) viewer.Source = BitmapOf(bgra, 640, 360);
        }
        viewerLabel.Text = "Preview: " + focus.Name;
    }

    void DrawInspector(EffectsPalette p)
    {
        inspector.Children.Clear();
        inspector.Children.Add(new TextBlock { Text = focus?.Name ?? "Inspector", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brush(p.Text) });
        if (focus == null) return;
        inspector.Children.Add(new TextBlock { Text = focus.PackId + " · Free", FontSize = 12, Foreground = Brush(p.Text2) });
        if (focus.Id.Contains("strobe") || focus.Id.Contains("flash"))
        {
            inspector.Children.Add(new TextBlock
            {
                Text = "Photosensitivity: this item flashes. Strobe stays at or under 3 Hz unless you confirm a faster rate.",
                Foreground = Brush(p.Text2),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        foreach (var param in focus.Params)
        {
            inspector.Children.Add(new TextBlock { Text = param.Label, Foreground = Brush(p.Text2), FontSize = 11.5 });
            if (param.Type is "number" or "seconds")
            {
                double min = Num(param.Min, 0), max = Num(param.Max, 1);
                inspector.Children.Add(new Slider { Minimum = min, Maximum = Math.Max(min + 0.01, max), Value = param.DefaultNumber() });
            }
            else
                inspector.Children.Add(new TextBox { Text = param.DefaultText(), Background = Brush(p.Raised), Foreground = Brush(p.Text) });
        }
        var apply = new Button { Content = "Apply", Background = Brush(p.Gold), Foreground = Brush(p.OnGold), Height = 32 };
        apply.Click += (_, _) => Apply(focus);
        inspector.Children.Add(apply);
    }

    void Apply(EffectDef it)
    {
        recents.Remove(it.Id);
        recents.Insert(0, it.Id);
        while (recents.Count > 12) recents.RemoveAt(recents.Count - 1);
        EffectsFavorites.Save(favs, recents);
        Applied?.Invoke(it);
    }

    Control Chip(EffectsPalette p, string label, bool on, Action click)
    {
        var btn = new Button
        {
            Content = label,
            Height = EffectsTokens.ChipHeight,
            Padding = new Thickness(10, 0),
            Margin = new Thickness(0, 0, 6, 6),
            CornerRadius = new CornerRadius(EffectsTokens.ChipRadius),
            Background = Brush(on ? (light ? "#28D4A62A" : "#24F2C94C") : p.Surface),
            Foreground = Brush(on ? p.GoldText : p.Text),
            BorderBrush = Brush(on ? p.Gold : p.Border),
            BorderThickness = new Thickness(1),
            FontSize = 11.5,
            FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal,
        };
        btn.Click += (_, _) => click();
        return btn;
    }

    static Control Icon(string name, string color)
    {
        var stroke = Brush(color);
        var path = new Avalonia.Controls.Shapes.Path
        {
            Stroke = stroke,
            StrokeThickness = 1.6,
            Fill = Brushes.Transparent,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse(name switch
            {
                "bolt" => "M10,1 L4,10 H9 L8,17 L14,8 H9 Z",
                "text" => "M3,4 H15 M9,4 V15 M6,15 H12",
                "speaker" => "M3,7 H6 L10,4 V14 L6,11 H3 Z M12,7 Q14,9 12,11",
                "sliders" => "M4,3 V15 M9,3 V15 M14,3 V15 M2,6 H6 M7,11 H11 M12,8 H16",
                "layers" => "M9,2 L16,6 L9,10 L2,6 Z M2,10 L9,14 L16,10",
                "grid" => "M3,3 H8 V8 H3 Z M10,3 H15 V8 H10 Z M3,10 H8 V15 H3 Z M10,10 H15 V15 H10 Z",
                _ => "M9,2 L11,7 H16 L12,10 L14,15 L9,12 L4,15 L6,10 L2,7 H7 Z",
            }),
        };
        return path;
    }

    static bool Lit(byte[] bgra)
    {
        int lit = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 16)
            if (bgra[i] + bgra[i + 1] + bgra[i + 2] > 18) lit++;
        return lit > 8;
    }

    static WriteableBitmap BitmapOf(byte[] bgra, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        Marshal.Copy(bgra, 0, fb.Address, Math.Min(bgra.Length, w * h * 4));
        return bmp;
    }

    static double Num(System.Text.Json.JsonElement? e, double fallback)
    {
        if (e is { ValueKind: System.Text.Json.JsonValueKind.Number } n) return n.GetDouble();
        return fallback;
    }

    static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
