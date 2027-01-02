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
    readonly string? previewClip;
    bool UserClip => clipPath != null;
    readonly HashSet<string> favs;
    readonly List<string> recents;
    readonly Dictionary<string, WriteableBitmap> posters = new(StringComparer.Ordinal);
    readonly SemaphoreSlim renderGate = new(2);
    readonly WrapPanel cards = new();
    readonly StackPanel inspector = new() { Spacing = 8 };
    readonly Image viewer = new() { Stretch = Stretch.Uniform };
    readonly TextBlock viewerLabel = new();
    readonly TextBlock timecode = new();
    readonly TextBlock durationLabel = new();
    readonly TextBlock status = new();
    readonly TextBlock inspectorTitle = new();
    readonly Grid stage = new() { Background = Brushes.Black, MinHeight = 220 };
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
        previewClip = clipPath ?? EffectPlaceholder.ClipPath();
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

    public void SelectItem(string id)
    {
        if (EffectLibrary.Find(id) is { } it) focus = it;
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
        if (previewClip == null) return;
        foreach (var it in Visible().Take(count))
        {
            var bgra = EffectPreview.Bgra(it, previewClip, EffectPreview.SampleTime(it), 332, 186);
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
        Detach(timecode);
        Detach(durationLabel);
        Detach(stage);
        Detach(status);
        Detach(inspectorTitle);
        var p = EffectsTokens.Palette(light);
        Background = Brush(p.Bg);
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions(cat == "packs" ? "*,14,300" : "640,14,*"), Margin = new Thickness(16) };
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
            Width = cat == "packs" ? double.NaN : EffectsTokens.LibraryWidth,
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
            PlaceholderForeground = Brush(p.Text2),
            BorderThickness = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0),
            FontSize = 12,
        };
        searchBox.TextChanged += (_, _) => { query = searchBox.Text ?? ""; Rebuild(); };
        searchBox.FocusAdorner = null;
        var searchRow = new DockPanel();
        var searchIcon = Icon("search", p.Text2);
        searchIcon.Width = 13;
        searchIcon.Height = 13;
        searchIcon.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(searchIcon, Dock.Left);
        searchRow.Children.Add(searchIcon);
        var kbd = new Border
        {
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Ctrl+F", FontSize = 10.5, Foreground = Brush(p.Text2) },
        };
        DockPanel.SetDock(kbd, Dock.Right);
        searchRow.Children.Add(kbd);
        searchRow.Children.Add(searchBox);
        var search = new Border
        {
            Width = 200,
            Height = EffectsTokens.SearchHeight,
            Background = Brush(p.Raised),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.ControlRadius),
            Padding = new Thickness(8, 0),
            Child = searchRow,
        };
        DockPanel.SetDock(search, Dock.Right);
        head.Children.Add(search);
        searchBox.GotFocus += (_, _) => search.BorderBrush = Brush(p.Gold);
        searchBox.LostFocus += (_, _) => search.BorderBrush = Brush(p.Border);

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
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
            var chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var art = new Image { Width = 40, Height = 23, Stretch = Stretch.UniformToFill };
            if (posters.TryGetValue(it.Id, out var poster)) art.Source = poster;
            else if (previewClip != null)
            {
                var raw = EffectPreview.Bgra(it, previewClip, EffectPreview.SampleTime(it), 80, 46);
                if (raw != null && Lit(raw))
                {
                    var bmp = BitmapOf(raw, 80, 46);
                    posters[it.Id] = bmp;
                    art.Source = bmp;
                }
            }
            chip.Children.Add(new Border { Width = 40, Height = 23, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = art });
            chip.Children.Add(new TextBlock { Text = it.Name, FontSize = 11, Foreground = Brush(p.Text), MaxWidth = 70, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            recRow.Children.Add(new Border
            {
                Background = Brush(p.Raised),
                BorderBrush = Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4, 4, 8, 4),
                Margin = new Thickness(0, 0, 8, 0),
                Child = chip,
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
        if (cat == "packs")
        {
            var pack = EffectLibrary.AllPacks.FirstOrDefault(x => sub == "All" || x.Name == sub) ?? EffectLibrary.AllPacks.First();
            var hero = PackHero(pack, p);
            DockPanel.SetDock(hero, Dock.Top);
            dock.Children.Add(hero);
        }
        dock.Children.Add(scroll);
        return dock;
    }

    Control RightPane(EffectsPalette p)
    {
        viewerLabel.FontSize = 11;
        viewerLabel.Foreground = Brush("#F4EEDF");
        viewerLabel.Margin = new Thickness(12, 10, 0, 0);
        viewerLabel.HorizontalAlignment = HorizontalAlignment.Left;
        viewerLabel.VerticalAlignment = VerticalAlignment.Top;
        viewer.HorizontalAlignment = HorizontalAlignment.Center;
        viewer.VerticalAlignment = VerticalAlignment.Center;
        stage.Children.Clear();
        stage.Children.Add(viewer);
        stage.Children.Add(viewerLabel);
        stage.SizeChanged -= FitViewer;
        stage.SizeChanged += FitViewer;
        var transport = Transport(p);
        var viewerPane = new DockPanel();
        DockPanel.SetDock(transport, Dock.Bottom);
        viewerPane.Children.Add(transport);
        viewerPane.Children.Add(stage);
        var panel = new DockPanel();
        if (cat == "packs")
        {
            panel.Children.Add(new Border
            {
                Width = EffectsTokens.PackAboutWidth,
                Background = Brush(p.Surface),
                BorderBrush = Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(EffectsTokens.PanelRadius),
                Child = new DockPanel
                {
                    Children =
                    {
                        InspectorHeader(p),
                        new ScrollViewer { Content = inspector, Padding = new Thickness(14) },
                    },
                },
            });
            return panel;
        }
        var insp = new Border
        {
            Width = cat == "packs" ? EffectsTokens.PackAboutWidth : EffectsTokens.InspectorWidth,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.PanelRadius),
            Child = new DockPanel
            {
                Children =
                {
                    InspectorHeader(p),
                    new ScrollViewer { Content = inspector, Padding = new Thickness(14) },
                },
            },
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
            Child = viewerPane,
        });
        return panel;
    }

    void FitViewer(object? sender, SizeChangedEventArgs e)
    {
        double w = Math.Max(80, e.NewSize.Width - 24);
        double h = Math.Max(45, e.NewSize.Height - 24);
        double fitW = Math.Min(640, Math.Min(w, h * 16 / 9));
        viewer.Width = fitW;
        viewer.Height = fitW * 9 / 16;
    }

    Control InspectorHeader(EffectsPalette p)
    {
        var title = cat == "packs" ? "About this pack" : focus?.Name ?? "Inspector";
        var hd = new Border
        {
            Height = EffectsTokens.HeaderHeight,
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 0),
            Child = inspectorTitle,
        };
        inspectorTitle.Text = title;
        inspectorTitle.FontSize = 13;
        inspectorTitle.FontWeight = FontWeight.SemiBold;
        inspectorTitle.Foreground = Brush(p.Text);
        inspectorTitle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(hd, Dock.Top);
        return hd;
    }

    Control Transport(EffectsPalette p)
    {
        timecode.Text = "00:00:00:12";
        timecode.FontSize = 13;
        timecode.FontWeight = FontWeight.Medium;
        timecode.Foreground = Brush(p.GoldText);
        timecode.VerticalAlignment = VerticalAlignment.Center;
        durationLabel.Text = "00:00:03:00";
        durationLabel.FontSize = 12;
        durationLabel.Foreground = Brush(p.Text2);
        durationLabel.VerticalAlignment = VerticalAlignment.Center;
        var play = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = Brush(p.Gold),
            Child = new Viewbox { Width = 13, Height = 13, Child = Icon("play", p.OnGold), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var row = new DockPanel { Margin = new Thickness(12, 0) };
        DockPanel.SetDock(timecode, Dock.Left);
        DockPanel.SetDock(durationLabel, Dock.Right);
        row.Children.Add(timecode);
        row.Children.Add(durationLabel);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(Icon("back", p.Text));
        controls.Children.Add(play);
        controls.Children.Add(Icon("fwd", p.Text));
        row.Children.Add(controls);
        return new Border
        {
            Height = 36,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = row,
        };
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

    static string KindHeading(string category) => category switch
    {
        "transition" => "Transition",
        "title" => "Title",
        "text-animation" => "Text animation",
        "caption-style" => "Caption style",
        "effect" => "Effect",
        "color-look" => "Look",
        "overlay" => "Overlay",
        "sticker" => "Sticker",
        "sfx" => "Sound",
        _ => "Effect",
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
        cards.ItemWidth = cat == "packs" && sub == "All" ? Math.Max(640, cards.Bounds.Width) : double.NaN;
        var items = Visible().ToList();
        if (focus == null || items.All(i => i.Id != focus.Id)) focus = items.FirstOrDefault();
        if (cat == "packs" && sub == "All")
        {
            foreach (var pack in EffectLibrary.AllPacks)
            {
                var block = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 12), Width = cards.Bounds.Width > 100 ? cards.Bounds.Width : 1100 };
                var header = PackHeader(pack, p);
                header.Width = cards.ItemWidth;
                block.Children.Add(header);
                var row = new WrapPanel();
                foreach (var it in items.Where(i => i.PackId == pack.Id).Take(3))
                    row.Children.Add(Card(it, p));
                block.Children.Add(row);
                cards.Children.Add(block);
            }
        }
        else foreach (var it in items) cards.Children.Add(Card(it, p));
        status.Text = items.Count.ToString();
        inspectorTitle.Text = cat == "packs" ? "About this pack" : focus?.Name ?? "Inspector";
        DrawInspector(p);
        RefreshViewer();
        QueuePreviews();
    }

    Control PackHero(EffectPackManifest pack, EffectsPalette p)
    {
        var art = new Image { Stretch = Stretch.UniformToFill, Height = 250 };
        var first = EffectLibrary.InPack(pack.Id).FirstOrDefault();
        if (first != null && posters.TryGetValue(first.Id, out var bmp)) art.Source = bmp;
        else if (first != null && previewClip != null)
        {
            var raw = EffectPreview.Bgra(first, previewClip, EffectPreview.SampleTime(first), 640, 250);
            if (raw != null) art.Source = BitmapOf(raw, 640, 250);
        }
        var copy = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(22, 0, 22, 20),
            VerticalAlignment = VerticalAlignment.Bottom,
            Children =
            {
                new TextBlock { Text = pack.Tier.ToUpperInvariant() + "  ·  " + pack.Creator, FontSize = 11, Foreground = Brush("#E9DFC4") },
                new TextBlock { Text = pack.Name, FontSize = 30, FontWeight = FontWeight.SemiBold, Foreground = Brush("#FFF8E7"), FontFamily = new FontFamily("V-Edit Display, Georgia") },
                new TextBlock { Text = string.IsNullOrWhiteSpace(pack.Blurb) ? pack.Items + " free items, ready to use." : pack.Blurb, FontSize = 13, Foreground = Brush("#E9DFC4"), MaxWidth = 440, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left },
                new Button { Content = "Get free pack", Background = Brush(p.Gold), Foreground = Brush(p.OnGold), Height = 30, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(8), FontWeight = FontWeight.SemiBold },
            },
        };
        var shade = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#D9000000"), 0),
                    new GradientStop(Color.Parse("#8C000000"), 0.45),
                    new GradientStop(Color.Parse("#00000000"), 0.75),
                },
            },
        };
        return new Border
        {
            Height = 250,
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 12),
            Child = new Grid { Children = { art, shade, copy } },
        };
    }

    Control PackHeader(EffectPackManifest pack, EffectsPalette p)
    {
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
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
        else if (previewClip != null)
        {
            var raw = EffectPreview.CardFrame(previewClip, 0.4, 332, 186);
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
        if (hoverId == null || previewClip == null || EffectLibrary.Find(hoverId) is not { } it) return;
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
            viewerLabel.Text = UserClip ? "Preview: " + it.Name : EffectPlaceholder.Hint;
        }
        if (sync)
        {
            var bgra = EffectPreview.Bgra(it, previewClip, t, 332, 186);
            if (bgra != null && Lit(bgra)) Apply(bgra);
            return;
        }
        _ = Task.Run(async () =>
        {
            await renderGate.WaitAsync();
            try
            {
                var bgra = EffectPreview.Bgra(it, previewClip, t, 332, 186);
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
        if (previewClip == null) return;
        string clip = previewClip;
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
        if (focus == null || previewClip == null) return;
        if (posters.TryGetValue(focus.Id, out var bmp)) viewer.Source = bmp;
        else
        {
            var bgra = EffectPreview.Bgra(focus, previewClip, EffectPreview.SampleTime(focus), 640, 360);
            if (bgra != null) viewer.Source = BitmapOf(bgra, 640, 360);
        }
        viewerLabel.Text = UserClip ? "Preview: " + focus.Name : EffectPlaceholder.Hint;
    }

    void DrawInspector(EffectsPalette p)
    {
        inspector.Children.Clear();
        inspector.Spacing = 14;
        if (cat == "packs")
        {
            DrawPackAbout(p);
            return;
        }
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
        if (focus.Category is "title" or "caption-style" or "text-animation")
        {
            inspector.Children.Add(Section(p, "Style", StyleTiles(p)));
            inspector.Children.Add(Section(p, "Verse", VerseFields(p)));
        }
        var look = new StackPanel { Spacing = 8 };
        bool anyLook = false;
        foreach (var param in focus.Params)
        {
            if (param.Key is "ypos" or "pos") continue;
            anyLook = true;
            if (param.Type is "number" or "seconds")
                look.Children.Add(GoldSlider(p, param));
            else
                look.Children.Add(Field(p, param.Label, param.DefaultText(), false));
        }
        if (focus.Params.Any(x => x.Key is "ypos" or "pos") || focus.Category is "title" or "caption-style")
        {
            anyLook = true;
            look.Children.Add(PositionGrid(p));
        }
        if (anyLook) inspector.Children.Add(Section(p, KindHeading(focus.Category), look));
        if (focus.Category is "title" or "text-animation" or "caption-style")
        {
            var anim = new WrapPanel();
            foreach (var name in new[] { "Slide up", "Fade", "Typewriter", "Pop by word" })
                anim.Children.Add(Chip(p, name, name == "Fade", () => { }));
            inspector.Children.Add(Section(p, "Animation", anim));
        }
        var apply = new Button { Content = "Apply", Background = Brush(p.Gold), Foreground = Brush(p.OnGold), Height = 30, CornerRadius = new CornerRadius(EffectsTokens.ControlRadius), FontWeight = FontWeight.SemiBold };
        apply.Click += (_, _) => Apply(focus);
        inspector.Children.Add(apply);
    }

    void DrawPackAbout(EffectsPalette p)
    {
        var pack = EffectLibrary.AllPacks.FirstOrDefault(x => sub == "All" || x.Name == sub) ?? EffectLibrary.AllPacks[0];
        void Row(string k, string v) => inspector.Children.Add(new DockPanel
        {
            Children =
            {
                new TextBlock { Text = k, Width = 70, Foreground = Brush(p.Text2), FontSize = 12 },
                new TextBlock { Text = v, Foreground = Brush(p.Text), FontSize = 12, TextWrapping = TextWrapping.Wrap },
            },
        });
        Row("Items", pack.Items + " items");
        Row("Size", "Installed");
        Row("Works in", "Windows and Mac");
        Row("Formats", "16:9, 9:16 and 1:1");
        Row("License", "Publish anywhere, including monetized channels. Don't resell the files.");
        Row("Creator", pack.Creator);
        Row("Price", pack.Tier);
        inspector.Children.Add(new TextBlock { Text = "More from " + pack.Creator, FontWeight = FontWeight.Bold, Foreground = Brush(p.Text), Margin = new Thickness(0, 8, 0, 0) });
        foreach (var other in EffectLibrary.AllPacks.Where(x => x.Id != pack.Id).Take(3))
            inspector.Children.Add(new TextBlock { Text = other.Name + " · " + other.Tier, Foreground = Brush(p.Text2), FontSize = 12 });
    }

    static Control Section(EffectsPalette p, string title, Control body) => new StackPanel
    {
        Spacing = 8,
        Children =
        {
            new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brush(p.Text) },
            body,
        },
    };

    Control StyleTiles(EffectsPalette p)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var peers = EffectLibrary.All.Where(i => i.Category == focus!.Category && i.Sub == focus.Sub).Take(4).ToList();
        if (peers.Count == 0 && focus != null) peers.Add(focus);
        foreach (var it in peers)
        {
            var img = new Image { Width = 66, Height = 37, Stretch = Stretch.UniformToFill };
            if (posters.TryGetValue(it.Id, out var bmp)) img.Source = bmp;
            bool on = focus?.Id == it.Id;
            var tile = new Border
            {
                Width = 66,
                Height = 37,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                BorderBrush = Brush(on ? p.Ring : p.Border),
                BorderThickness = new Thickness(on ? 2 : 1),
                Child = img,
            };
            string id = it.Id;
            tile.PointerPressed += (_, _) => { focus = EffectLibrary.Find(id); Rebuild(); };
            row.Children.Add(tile);
        }
        return row;
    }

    Control VerseFields(EffectsPalette p)
    {
        var box = new StackPanel { Spacing = 8 };
        string reference = focus?.SampleText?.ElementAtOrDefault(1) ?? focus?.Texts?.ElementAtOrDefault(1)?.Default ?? "Mark 4:39";
        string text = focus?.SampleText?.ElementAtOrDefault(0) ?? focus?.Texts?.ElementAtOrDefault(0)?.Default ?? "Peace, be still.";
        box.Children.Add(Field(p, "Reference", reference, false, "Found"));
        var trans = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        trans.Children.Add(new TextBlock { Text = "Translation", Width = 100, FontSize = 11.5, Foreground = Brush(p.Text2), VerticalAlignment = VerticalAlignment.Center });
        trans.Children.Add(Chip(p, "KJV", true, () => { }));
        trans.Children.Add(Chip(p, "WEB", false, () => { }));
        trans.Children.Add(Chip(p, "ASV", false, () => { }));
        box.Children.Add(trans);
        box.Children.Add(Field(p, "Text", text, true));
        return box;
    }

    Control Field(EffectsPalette p, string label, string value, bool tall, string? hint = null)
    {
        var row = new DockPanel();
        row.Children.Add(new TextBlock { Text = label, Width = 100, FontSize = 11.5, Foreground = Brush(p.Text2), VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center });
        var inner = new DockPanel();
        if (hint != null)
        {
            var h = new TextBlock { Text = hint, FontSize = 10.5, Foreground = Brush(p.Success), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(h, Dock.Right);
            inner.Children.Add(h);
        }
        inner.Children.Add(new TextBlock { Text = value, FontSize = 11.5, Foreground = Brush(p.Text), TextWrapping = tall ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new Border
        {
            MinHeight = tall ? 48 : 30,
            Background = Brush(p.Raised),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.ControlRadius),
            Padding = new Thickness(8, tall ? 6 : 0),
            Child = inner,
        });
        return row;
    }

    Control GoldSlider(EffectsPalette p, EffectParam param)
    {
        double min = Num(param.Min, 0), max = Math.Max(min + 0.01, Num(param.Max, 1));
        double val = param.DefaultNumber();
        double pct = Math.Clamp((val - min) / (max - min), 0, 1);
        string unit = param.Unit == "s" || param.Type == "seconds" || param.Label == "Duration" ? " s" : string.IsNullOrWhiteSpace(param.Unit) ? "" : " " + param.Unit;
        string shown = (param.Unit == "s" || param.Type == "seconds" || param.Label.Contains("Duration") || param.Label is "Start" or "Fade in" or "Fade out" ? val.ToString("0.0") : val.ToString("0.##")) + unit;
        var track = new Grid { Height = 12, MinWidth = 140, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Brush(p.Gold), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var thumb = new Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(6),
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Ring),
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        track.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Brush(p.Border), VerticalAlignment = VerticalAlignment.Center });
        track.Children.Add(fill);
        track.Children.Add(thumb);
        void Place()
        {
            double w = Math.Max(12, track.Bounds.Width);
            fill.Width = Math.Max(4, w * pct);
            thumb.Margin = new Thickness(Math.Max(0, w * pct - 6), 0, 0, 0);
        }
        track.SizeChanged += (_, _) => Place();
        Place();
        var row = new DockPanel { MinHeight = 30 };
        var label = new TextBlock { Text = param.Label, Width = 100, FontSize = 11.5, Foreground = Brush(p.Text2), VerticalAlignment = VerticalAlignment.Center };
        var value = new TextBlock { Text = shown, Width = 62, FontSize = 11.5, Foreground = Brush(p.Text), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(value);
        row.Children.Add(track);
        return row;
    }

    Control PositionGrid(EffectsPalette p)
    {
        var grid = new WrapPanel { Width = 54 };
        for (int i = 0; i < 9; i++)
        {
            bool on = i == 6;
            grid.Children.Add(new Border
            {
                Width = 14,
                Height = 10,
                Margin = new Thickness(0, 0, 4, 4),
                CornerRadius = new CornerRadius(3),
                Background = Brush(on ? p.Gold : p.Raised),
                BorderBrush = Brush(on ? p.Gold : p.Border),
                BorderThickness = new Thickness(1),
            });
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new TextBlock { Text = "Position", Width = 100, FontSize = 11.5, Foreground = Brush(p.Text2), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(grid);
        row.Children.Add(new TextBlock { Text = "Lower left", FontSize = 11.5, Foreground = Brush(p.Text2), VerticalAlignment = VerticalAlignment.Center });
        return row;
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
                "search" => "M8,14 A6,6 0 1 0 8,2 A6,6 0 0 0 8,14 M13,13 L17,17",
                "play" => "M6,4 L14,9 L6,14 Z",
                "back" => "M10,4 L5,9 L10,14 M15,4 L10,9 L15,14",
                "fwd" => "M4,4 L9,9 L4,14 M9,4 L14,9 L9,14",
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
