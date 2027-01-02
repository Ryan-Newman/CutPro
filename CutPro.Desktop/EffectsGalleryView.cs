using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Direction B Card Gallery for the Avalonia desktop app. Black and Gold is the default.</summary>
public sealed class EffectsGalleryView : UserControl
{
    public const string DragPrefix = "vedit-effect:";

    readonly bool light;
    readonly string? clipPath;
    readonly HashSet<string> favs;
    readonly List<string> recents;
    readonly Dictionary<string, string> paramText = new(StringComparer.Ordinal);
    readonly Dictionary<string, WriteableBitmap> posters = new(StringComparer.Ordinal);
    readonly SemaphoreSlim renderGate = new(2);
    string cat = "transition";
    string query = "";
    EffectDef? focus;
    readonly WrapPanel cards = new();
    readonly StackPanel inspector = new() { Spacing = 8 };
    readonly TextBlock status = new();
    int previewGen;

    public event Action<EffectDef>? Applied;

    public EffectsGalleryView(bool light, string? clipPath)
    {
        this.light = light;
        this.clipPath = clipPath;
        favs = EffectsFavorites.LoadFavs();
        recents = EffectsFavorites.LoadRecents();
        var p = EffectsTokens.Palette(light);
        Background = Brush(p.Bg);
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("70,640,*") };
        root.Children.Add(Rail(p));
        var lib = Library(p);
        Grid.SetColumn(lib, 1);
        root.Children.Add(lib);
        var insp = Inspector(p);
        Grid.SetColumn(insp, 2);
        root.Children.Add(insp);
        Content = root;
        Rebuild();
    }

    public int CardCount => cards.Children.Count;
    public string StatusText => status.Text ?? "";
    public EffectDef? FocusedItem => focus;

    /// <summary>Render the first visible cards on the real clip before a screenshot.</summary>
    public void WarmPreviews(int count)
    {
        if (clipPath == null || !File.Exists(clipPath)) return;
        foreach (var child in cards.Children.Take(count))
        {
            if (child is not Button { Tag: EffectDef it }) continue;
            var bgra = EffectPreview.Bgra(it, clipPath, EffectPreview.SampleTime(it), 332, 186);
            if (bgra != null && Lit(bgra)) posters[it.Id] = BitmapOf(bgra, 332, 186);
        }
        Rebuild();
    }

    Control Rail(EffectsPalette p)
    {
        var rail = new StackPanel { Width = EffectsTokens.RailWidth, Background = Brush(p.Chrome), Spacing = 6 };
        foreach (var (id, label) in new[] { ("transition", "Trans"), ("title", "Titles"), ("effect", "Looks"), ("overlay", "Over"), ("fav", "Fav") })
        {
            var b = new Button
            {
                Content = label,
                Width = 58,
                Height = 36,
                Margin = new Thickness(6, 8, 6, 0),
                Background = Brush(cat == id ? p.Gold : p.Raised),
                Foreground = Brush(cat == id ? p.OnGold : p.Text),
                CornerRadius = new CornerRadius(EffectsTokens.ControlRadius),
            };
            string pick = id;
            b.Click += (_, _) => { cat = pick; Rebuild(); };
            rail.Children.Add(b);
        }
        return rail;
    }

    Control Library(EffectsPalette p)
    {
        var search = new TextBox
        {
            PlaceholderText = "Search effects",
            Height = EffectsTokens.SearchHeight,
            Margin = new Thickness(12),
            Background = Brush(p.Raised),
            Foreground = Brush(p.Text),
        };
        search.TextChanged += (_, _) => { query = search.Text ?? ""; Rebuild(); };
        var scroll = new ScrollViewer { Content = cards, Margin = new Thickness(12, 0, 12, 12) };
        var dock = new DockPanel { Background = Brush(p.Surface) };
        DockPanel.SetDock(search, Dock.Top);
        dock.Children.Add(search);
        dock.Children.Add(scroll);
        return dock;
    }

    Control Inspector(EffectsPalette p)
    {
        return new Border
        {
            Width = EffectsTokens.InspectorWidth,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(12),
            Child = inspector,
        };
    }

    void Rebuild()
    {
        var p = EffectsTokens.Palette(light);
        cards.Children.Clear();
        IEnumerable<EffectDef> items = EffectLibrary.All;
        if (cat == "fav") items = items.Where(i => favs.Contains(i.Id));
        else if (cat == "title") items = items.Where(i => i.Category is "title" or "text-animation" or "caption-style");
        else if (cat == "effect") items = items.Where(i => i.Category is "effect" or "color-look");
        else if (cat == "overlay") items = items.Where(i => i.Category is "overlay" or "sticker");
        else items = items.Where(i => i.Category == "transition");
        items = EffectSearch.Filter(items, query);
        foreach (var it in items)
            cards.Children.Add(Card(it, p));
        status.Text = $"{cards.Children.Count} items";
        DrawInspector(p);
        QueuePreviews();
    }

    Control Card(EffectDef it, EffectsPalette p)
    {
        var image = new Image { Stretch = Stretch.UniformToFill };
        if (posters.TryGetValue(it.Id, out var bmp)) image.Source = bmp;
        else image.Source = PosterFallback();
        var thumb = new Border
        {
            Width = EffectsTokens.CardWidth,
            Height = EffectsTokens.CardHeight,
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            ClipToBounds = true,
            Background = Brush("#1B1711"),
            Child = image,
        };
        var name = new TextBlock { Text = it.Name, Foreground = Brush(p.Text), FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var sub = new TextBlock { Text = Badge(it), Foreground = Brush(p.Text2), FontSize = 11 };
        var star = new Button { Content = favs.Contains(it.Id) ? "★" : "☆", Width = 28, Height = 28, Background = Brushes.Transparent, Foreground = Brush(p.Gold) };
        star.Click += (_, e) =>
        {
            e.Handled = true;
            if (!favs.Add(it.Id)) favs.Remove(it.Id);
            EffectsFavorites.Save(favs, recents);
            Rebuild();
        };
        var body = new StackPanel { Spacing = 4, Children = { thumb, name, sub, star } };
        var card = new Button
        {
            Content = body,
            Tag = it,
            Width = EffectsTokens.CardWidth + 8,
            Margin = new Thickness(0, 0, EffectsTokens.CardGap, EffectsTokens.CardRowGap),
            Background = Brush(p.Raised),
            BorderBrush = Brush(focus?.Id == it.Id ? p.Ring : p.Border),
            BorderThickness = new Thickness(focus?.Id == it.Id ? 2 : 1),
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            Padding = new Thickness(4),
        };
        card.Click += (_, _) => { focus = it; Rebuild(); };
        card.DoubleTapped += (_, _) => Apply(it);
        card.PointerMoved += (_, e) => Scrub(it, image, e);
        card.PointerPressed += async (_, e) =>
        {
            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(DragPrefix + it.Id));
            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Copy);
        };
        return card;
    }

    static string Badge(EffectDef it)
    {
        if (it.Inputs == 2) return it.Sub + " · 2 clips";
        if (it.MobileTier == "M2") return it.Sub + " · Mobile later";
        return it.Sub;
    }

    void Scrub(EffectDef it, Image image, PointerEventArgs e)
    {
        if (clipPath == null || !File.Exists(clipPath)) return;
        var pt = e.GetPosition(image);
        if (image.Bounds.Width < 8) return;
        double u = Math.Clamp(pt.X / image.Bounds.Width, 0, 1);
        double t = 0.3 + u * 2.0;
        int gen = ++previewGen;
        _ = Task.Run(async () =>
        {
            await renderGate.WaitAsync();
            try
            {
                var bgra = EffectPreview.Bgra(it, clipPath, t, 332, 186);
                if (bgra == null || gen != previewGen) return;
                var bmp = BitmapOf(bgra, 332, 186);
                Dispatcher.UIThread.Post(() => { if (gen == previewGen) image.Source = bmp; });
            }
            finally { renderGate.Release(); }
        });
    }

    void QueuePreviews()
    {
        if (clipPath == null || !File.Exists(clipPath)) return;
        string clip = clipPath;
        foreach (var child in cards.Children.OfType<Button>())
        {
            if (child.Tag is not EffectDef it || posters.ContainsKey(it.Id)) continue;
            if (child.Content is not StackPanel body || body.Children[0] is not Border { Child: Image image }) continue;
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

    IImage? PosterFallback()
    {
        if (clipPath == null || !File.Exists(clipPath)) return null;
        try
        {
            var frame = Path.Combine(Path.GetTempPath(), "vedit-gallery-poster.png");
            if (!File.Exists(frame))
            {
                var bgra = FrameGrab.Bgra(clipPath, 1, 332, 186);
                if (bgra == null) return null;
                return BitmapOf(bgra, 332, 186);
            }
            return new Bitmap(frame);
        }
        catch { return null; }
    }

    void DrawInspector(EffectsPalette p)
    {
        inspector.Children.Clear();
        inspector.Children.Add(new TextBlock { Text = focus?.Name ?? "Select an effect", Foreground = Brush(p.Text), FontSize = 15, FontWeight = FontWeight.Bold });
        inspector.Children.Add(status);
        if (focus == null) return;
        inspector.Children.Add(new TextBlock { Text = focus.PackId + " · Free", Foreground = Brush(p.Text2), FontSize = 12 });
        if (focus.Tags.Any(t => t.Contains("strobe", StringComparison.OrdinalIgnoreCase) || t.Contains("flash", StringComparison.OrdinalIgnoreCase))
            || focus.Id.Contains("strobe") || focus.Id.Contains("flash"))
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
            inspector.Children.Add(new TextBlock { Text = param.Label + (param.Unit != null ? " (" + param.Unit + ")" : ""), Foreground = Brush(p.Text2), FontSize = 11.5 });
            string key = focus.Id + ":" + param.Key;
            if (param.Type is "number" or "seconds")
            {
                double min = Num(param.Min, 0), max = Num(param.Max, 1), val = param.DefaultNumber();
                if (paramText.TryGetValue(key, out var stored) && double.TryParse(stored, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                    val = parsed;
                var slider = new Slider { Minimum = min, Maximum = Math.Max(min + 0.01, max), Value = val };
                slider.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Slider.ValueProperty)
                        paramText[key] = slider.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                };
                inspector.Children.Add(slider);
            }
            else if (param.Type == "color")
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                foreach (var hex in new[] { param.DefaultText("#F0D05A"), "#F0D05A", "#F5EBD7", "#0B0B0B", "#FFFFFF" }.Distinct())
                {
                    var swatch = new Button { Width = 22, Height = 22, Background = Brush(hex.StartsWith('#') ? hex : "#" + hex), CornerRadius = new CornerRadius(4) };
                    string pick = hex;
                    swatch.Click += (_, _) => paramText[key] = pick;
                    row.Children.Add(swatch);
                }
                inspector.Children.Add(row);
            }
            else
            {
                var box = new TextBox { Text = paramText.GetValueOrDefault(key, param.DefaultText()), Background = Brush(p.Raised), Foreground = Brush(p.Text) };
                box.TextChanged += (_, _) => paramText[key] = box.Text ?? "";
                inspector.Children.Add(box);
            }
        }
        if (focus.Texts != null)
        {
            foreach (var slot in focus.Texts)
            {
                inspector.Children.Add(new TextBlock { Text = slot.Label, Foreground = Brush(p.Text2), FontSize = 11.5 });
                string key = focus.Id + ":" + slot.Slot;
                var box = new TextBox { Text = paramText.GetValueOrDefault(key, slot.Default), Background = Brush(p.Raised), Foreground = Brush(p.Text) };
                box.TextChanged += (_, _) => paramText[key] = box.Text ?? "";
                inspector.Children.Add(box);
            }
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
        status.Text = "Applied " + it.Name;
        Applied?.Invoke(it);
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
