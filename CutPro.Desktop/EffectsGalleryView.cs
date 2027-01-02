using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CutPro;

namespace CutPro.Desktop;

/// <summary>Direction B Card Gallery for the Avalonia desktop app. Black and Gold is the default.</summary>
public sealed class EffectsGalleryView : UserControl
{
    readonly bool light;
    readonly string? clipPath;
    readonly HashSet<string> favs = new(StringComparer.Ordinal);
    string cat = "transition";
    string query = "";
    EffectDef? focus;
    readonly WrapPanel cards = new();
    readonly StackPanel inspector = new() { Spacing = 8 };
    readonly TextBlock status = new();

    public EffectsGalleryView(bool light, string? clipPath)
    {
        this.light = light;
        this.clipPath = clipPath;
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
        var panel = new Border
        {
            Width = EffectsTokens.InspectorWidth,
            Background = Brush(p.Surface),
            BorderBrush = Brush(p.Border),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(12),
            Child = inspector,
        };
        return panel;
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
    }

    Control Card(EffectDef it, EffectsPalette p)
    {
        var thumb = new Border
        {
            Width = EffectsTokens.CardWidth,
            Height = EffectsTokens.CardHeight,
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            ClipToBounds = true,
            Background = Brush("#1B1711"),
            Child = PreviewImage(),
        };
        var name = new TextBlock { Text = it.Name, Foreground = Brush(p.Text), FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var sub = new TextBlock { Text = it.Sub, Foreground = Brush(p.Text2), FontSize = 11 };
        var star = new Button { Content = favs.Contains(it.Id) ? "★" : "☆", Width = 28, Height = 28, Background = Brushes.Transparent, Foreground = Brush(p.Gold) };
        star.Click += (_, _) => { if (!favs.Add(it.Id)) favs.Remove(it.Id); Rebuild(); };
        var body = new StackPanel { Spacing = 4, Children = { thumb, name, sub, star } };
        var card = new Button
        {
            Content = body,
            Width = EffectsTokens.CardWidth + 8,
            Margin = new Thickness(0, 0, EffectsTokens.CardGap, EffectsTokens.CardRowGap),
            Background = Brush(p.Raised),
            BorderBrush = Brush(focus?.Id == it.Id ? p.Ring : p.Border),
            BorderThickness = new Thickness(focus?.Id == it.Id ? 2 : 1),
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            Padding = new Thickness(4),
        };
        card.Click += (_, _) => { focus = it; Rebuild(); };
        return card;
    }

    Control PreviewImage()
    {
        if (clipPath != null && File.Exists(clipPath))
        {
            try
            {
                // Poster from the real Short. Live hover preview uses the same clip.
                var frame = Path.Combine(Path.GetTempPath(), "vedit-gallery-poster.png");
                if (!File.Exists(frame))
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(FfmpegLocator.Find().Ffmpeg ?? "ffmpeg") { UseShellExecute = false };
                    foreach (var a in new[] { "-y", "-v", "error", "-ss", "1", "-i", clipPath, "-frames:v", "1", "-vf", "scale=332:186", frame })
                        psi.ArgumentList.Add(a);
                    using var proc = System.Diagnostics.Process.Start(psi);
                    proc?.WaitForExit(15000);
                }
                if (File.Exists(frame))
                    return new Image { Source = new Bitmap(frame), Stretch = Stretch.UniformToFill };
            }
            catch { /* fall through to the dark plate; never sample art */ }
        }
        return new Border { Background = Brush("#0D0B08") };
    }

    void DrawInspector(EffectsPalette p)
    {
        inspector.Children.Clear();
        inspector.Children.Add(new TextBlock { Text = focus?.Name ?? "Select an effect", Foreground = Brush(p.Text), FontSize = 15, FontWeight = FontWeight.Bold });
        inspector.Children.Add(status);
        if (focus == null) return;
        inspector.Children.Add(new TextBlock { Text = focus.PackId + " · Free", Foreground = Brush(p.Text2), FontSize = 12 });
        foreach (var param in focus.Params)
        {
            inspector.Children.Add(new TextBlock { Text = param.Label, Foreground = Brush(p.Text2), FontSize = 11.5 });
            if (param.Type is "number" or "seconds")
            {
                double min = Num(param.Min, 0), max = Num(param.Max, 1), val = param.DefaultNumber();
                var slider = new Slider { Minimum = min, Maximum = Math.Max(min + 0.01, max), Value = val };
                inspector.Children.Add(slider);
            }
            else
            {
                inspector.Children.Add(new TextBox { Text = param.DefaultText(), Background = Brush(p.Raised), Foreground = Brush(p.Text) });
            }
        }
        var apply = new Button { Content = "Apply", Background = Brush(p.Gold), Foreground = Brush(p.OnGold), Height = 32 };
        apply.Click += (_, _) => status.Text = "Applied " + focus.Name;
        inspector.Children.Add(apply);
    }

    static double Num(System.Text.Json.JsonElement? e, double fallback)
    {
        if (e is { ValueKind: System.Text.Json.JsonValueKind.Number } n) return n.GetDouble();
        return fallback;
    }

    static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
